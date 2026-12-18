using IAR.MVC10.Services.CAR;
using Dapper;
using IAR.MVC10.Models.CAR;
using IAR.MVC10.Repositories.CAR;
using IAR.MVC10.Services.Engineering;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using System.Data;
using System.Globalization;
using System.Security.Cryptography;

namespace IAR.MVC10.Repositories.CAR;

public sealed class CARAboveRiskRepository : ICARAboveRiskRepository
{
    private readonly IConfiguration _cfg;
    public CARAboveRiskRepository(IConfiguration cfg) => _cfg = cfg;

    private SqlConnection Conn => new(
        _cfg.GetConnectionString("InsuranceDb")
        ?? _cfg.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("InsuranceDb connection string required."));

    // Table / schema constants
    private const string Schema = "C358413_imguru";
    private const string HeaderTable = "[C358413_imguru].[CAR_Above_Risk_Desc_Header_Master]";
    private const string MasterTable = "[C358413_imguru].[CAR_Above_Risk_Desc_Master]";
    private const string LocationTable = "[C358413_imguru].[CAR_Engineering_Insured_Details_Location_Wise]";
    // NOTE: CAR_QuoteId and CAR_QuotationId are the correct column names in this table.
    //       They must never be renamed to Ear_QuoteId / Ear_QuotationId.
    private const string DetailTable = "[C358413_imguru].[CAR_Engineering_Details_for_CAR_Policy]";

    // =========================================================================
    //  Form Lookups
    // =========================================================================
    public async Task<CARAboveRiskViewModel> LoadFormLookupsAsync(CancellationToken ct)
    {
        var model = new CARAboveRiskViewModel();

        try { model.Entities = (await GetEntitiesAsync(ct)).Select(x => new SelectListItem { Value = x.Value, Text = x.Text }).ToList(); }
        catch { model.Entities = new(); }

        try { model.States = (await GetStatesAsync(ct)).Select(x => new SelectListItem { Value = x.Value, Text = x.Text }).ToList(); }
        catch { model.States = new(); }

        try { model.InsuranceCompanies = (await GetInsuranceCompaniesAsync(ct)).Select(x => new SelectListItem { Value = x.Value, Text = x.Text }).ToList(); }
        catch { model.InsuranceCompanies = new(); }

        await using var db = Conn;
        await db.OpenAsync(ct);

        // Add-ons
        var addonRows = new List<IDictionary<string, object>>();
        var addonSps = new[]
        {
            "[C358413_imguru].[SP_Get_CAR_Risk_Desc_Above_Addon_Master]",
            "[C358413_imguru].[SP_Get_CAR_Above_Addon_Master]",
        };
        foreach (var sp in addonSps)
        {
            try
            {
                addonRows = (await db.QueryAsync<dynamic>(new CommandDefinition(
                    sp, commandType: CommandType.StoredProcedure, cancellationToken: ct)))
                    .Select(x => (IDictionary<string, object>)x).ToList();
                if (addonRows.Count > 0) break;
            }
            catch { }
        }
        if (addonRows.Count == 0)
        {
            var addonTables = new[]
            {
                "SELECT * FROM [C358413_imguru].[CAR_Risk_Desc_Above_Addon_Master] ORDER BY CAR_AboveAddonId",
                "SELECT * FROM [C358413_imguru].[CAR_Above_Addon_Master] ORDER BY 1",
            };
            foreach (var sql in addonTables)
            {
                try
                {
                    addonRows = (await db.QueryAsync<dynamic>(new CommandDefinition(sql, cancellationToken: ct)))
                        .Select(x => (IDictionary<string, object>)x).ToList();
                    if (addonRows.Count > 0) break;
                }
                catch { }
            }
        }
        model.Addons = addonRows.Select(x => new CARAddonViewModel
        {
            AddonId = FirstLong(x, "CAR_AboveAddonId", "CAR_AddonId", "PK_AddonId", "AddonId", "Id"),
            AddonName = FirstStr(x, "CAR_AddonName", "AddonName", "Name")
        }).Where(x => x.AddonId > 0).ToList();

        // Clauses
        var clauseRows = new List<IDictionary<string, object>>();
        var clauseSps = new[]
        {
            "[C358413_imguru].[SP_Get_CAR_Above_Clauses_master]",
            "[C358413_imguru].[SP_Get_Ear_Engineering_Above_Clauses_master]",
            "[dbo].[SP_Get_Ear_Engineering_Above_Clauses_master]",
        };
        foreach (var sp in clauseSps)
        {
            try
            {
                clauseRows = (await db.QueryAsync<dynamic>(new CommandDefinition(
                    sp, commandType: CommandType.StoredProcedure, cancellationToken: ct)))
                    .Select(x => (IDictionary<string, object>)x).ToList();
                if (clauseRows.Count > 0) break;
            }
            catch { }
        }
        if (clauseRows.Count == 0)
        {
            var clauseTables = new[]
            {
                "SELECT * FROM [C358413_imguru].[CAR_Above_Clauses_master] ORDER BY CAR_ClauseId",
                "SELECT * FROM [C358413_imguru].[Ear_Engineering_Above_Clauses_master] ORDER BY Ear_ClauseId",
            };
            foreach (var sql in clauseTables)
            {
                try
                {
                    clauseRows = (await db.QueryAsync<dynamic>(new CommandDefinition(sql, cancellationToken: ct)))
                        .Select(x => (IDictionary<string, object>)x).ToList();
                    if (clauseRows.Count > 0) break;
                }
                catch { }
            }
        }
        model.Clauses = clauseRows.Select(x => new CARClauseViewModel
        {
            ClauseId = FirstLong(x, "CAR_ClauseId", "Ear_ClauseId", "PK_ClauseId", "ClauseId", "Id"),
            ClauseName = FirstStr(x, "CAR_ClauseName", "Ear_ClauseName", "ClauseName", "Name")
        }).Where(x => x.ClauseId > 0).ToList();

        // Deductibles
        try
        {
            var ded = await db.QueryAsync<dynamic>(new CommandDefinition(
                "SELECT Deductibles FROM [dbo].[EAR_Above_Deductibles] ORDER BY ID",
                cancellationToken: ct));
            model.Deductibles = ded
                .Select(x => GetString((IDictionary<string, object>)x, "Deductibles"))
                .Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        }
        catch { model.Deductibles = new(); }

        model.SpecialConditions = new();
        model.Exclusions = new();
        return model;
    }

    private async Task<IReadOnlyList<LookupItem>> GetInsuranceCompaniesAsync(CancellationToken ct)
    {
        try
        {
            await using var db = Conn;
            await db.OpenAsync(ct);
            var rows = await db.QueryAsync<dynamic>(new CommandDefinition(
                "[C358413_imguru].[SP_Get_Insurance_Company_New]",
                commandType: CommandType.StoredProcedure, cancellationToken: ct));
            return rows
                .Select(x => new LookupItem(
                    Convert.ToString(x.PK_CompanyID) ?? "",
                    Convert.ToString(x.CompanyName) ?? ""))
                .OrderBy(x => x.Text)
                .ToList();
        }
        catch { return new List<LookupItem>(); }
    }

    // =========================================================================
    //  Load saved quotation  (edit mode)
    // =========================================================================
    public async Task<CARAboveRiskViewModel?> LoadAsync(
        long quoteId, long quotationId, int productId, CancellationToken ct)
    {
        await using var db = Conn;
        await db.OpenAsync(ct);

        IDictionary<string, object>? d = null;
        if (quoteId > 0 && quotationId > 0)
        {
            try
            {
                var row = await db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
                    "EXEC [C358413_imguru].[SP_Get_CAR_Above_Risk_Desc_Detail_ByQouteID_QuotationID] @QuoteId,@QuotationId",
                    new { QuoteId = quoteId, QuotationId = quotationId },
                    commandType: CommandType.Text, cancellationToken: ct));
                if (row != null) d = (IDictionary<string, object>)row;
            }
            catch { }
        }

        IDictionary<string, object>? h = null;
        if (quoteId > 0)
        {
            try
            {
                var pk = await HeaderPkColumnAsync(db, null, ct);
                var hr = await db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
                    $"SELECT * FROM {HeaderTable} WHERE [{pk}] = @quoteId",
                    new { quoteId }, cancellationToken: ct));
                if (hr != null) h = (IDictionary<string, object>)hr;
            }
            catch { }
        }

        string Hs(string name, string fb = "")
        {
            if (h != null) { var v = GetString(h, name); if (!string.IsNullOrEmpty(v)) return v; }
            return d == null ? fb : GetString(d, name, fb);
        }

        var coCode = Hs("CAR_Co_Code");
        var entityName = Hs("CAR_Listed_Entity");

        var model = new CARAboveRiskViewModel
        {
            QuoteId = quoteId,
            QuotationId = quotationId,
            UniqueNumber = Hs("UniqueNumber"),
            ProductId = productId,
            EntityName = entityName,
            SelectedCompanyCodes = coCode
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim()).Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            ClientType = Hs("CAR_ClientType", "Corporate"),
            InsuredName = Hs("CAR_NameofInsured"),
            Address = Hs("CAR_Address"),
            MobileNo = Hs("CAR_Mobile"),
            EmailId = Hs("CAR_EmailID"),
            Intermediate = Hs("CAR_IntermediateName"),
            OtherDetail = Hs("OtherDetail"),
            Notes = Hs("CAR_Notes"),
            InsuranceCompanyId = d == null ? 0 : GetInt(d, "FK_InsuranceCompID"),
            PolicyPeriod = d == null ? 12 : GetInt(d, "CAR_PolicyPeriod", 12),
            PolicyStartDate = GetDate(d, "PolicyStartDate"),
            PolicyEndDate = GetDate(d, "PolicyEndDate"),
            ProjectStartDate = GetDate(d, "CAR_Policy_SDate"),
            ProjectEndDate = GetDate(d, "CAR_Policy_EDate"),
            ProjectDescription = d == null ? string.Empty : FirstStr(d, "ProjectDiscription_CAR", "CAR_Project_Description"),
            ProjectName = d == null ? string.Empty : GetString(d, "CAR_Erection_Site"),
            InstallmentType = d == null ? "no-installment" : GetString(d, "Installment_Type", "no-installment"),
            Hypothecation = d == null ? string.Empty : GetString(d, "CAR_Hypothecation"),
        };

        if (!string.IsNullOrWhiteSpace(entityName))
        {
            try
            {
                model.EntityId = await db.ExecuteScalarAsync<int?>(new CommandDefinition(
                    "SELECT TOP 1 ID FROM [C358413_imguru].[ListedEntityMaster] WHERE ListedEntity=@name",
                    new { name = entityName }, cancellationToken: ct)) ?? 0;
            }
            catch { }
        }

        // ── Locations ──────────────────────────────────────────────────────────
        if (d != null)
        {
            List<IDictionary<string, object>> locRows = new();
            try
            {
                locRows = (await db.QueryAsync<dynamic>(new CommandDefinition(
                    $"SELECT * FROM {LocationTable} WHERE CAR_QuoteID=@quoteId AND CAR_QuotationID=@quotationId ORDER BY CAR_LocationNo, CAR_Location_Wise_ID",
                    new { quoteId, quotationId }, cancellationToken: ct)))
                    .Select(x => (IDictionary<string, object>)x).ToList();
            }
            catch { }

            if (locRows.Count > 0)
            {
                // CAR_Engineering_Details_for_CAR_Policy stores the SI breakdown but has
                // no location number. Rows are inserted location by location with SR_No
                // restarting at 1, so they are split back on that boundary.
                var allDetails = new List<IDictionary<string, object>>();
                try
                {
                    allDetails = (await db.QueryAsync<dynamic>(new CommandDefinition(
                        @"SELECT SR_No, Heading, Inputs_In_Cr, Remarks
                          FROM [C358413_imguru].[CAR_Engineering_Details_for_CAR_Policy]
                          WHERE CAR_QuoteId     = @quoteId
                            AND CAR_QuotationId = @quotationId
                          ORDER BY CAR_Details_Policy_ID",
                        new { quoteId, quotationId }, cancellationToken: ct)))
                        .Select(x => (IDictionary<string, object>)x).ToList();
                }
                catch { }

                var groups = new List<List<CARDetailRowViewModel>>();
                var previousSr = int.MaxValue;
                foreach (var x in allDetails)
                {
                    var sr = GetInt(x, "SR_No");
                    if (sr <= previousSr) groups.Add(new List<CARDetailRowViewModel>());
                    previousSr = sr;
                    groups[^1].Add(new CARDetailRowViewModel
                    {
                        Sr = sr,
                        Heading = GetString(x, "Heading"),
                        Amount = GetDecimal(x, "Inputs_In_Cr"),
                        Remarks = GetString(x, "Remarks")
                    });
                }

                for (var index = 0; index < locRows.Count; index++)
                {
                    var loc = MapLocationRow(locRows[index]);

                    // The saved project cost is the value the premium was calculated on,
                    // so it is never overwritten from the breakdown rows.
                    if (groups.Count == locRows.Count
                        && Math.Abs(groups[index].Sum(x => x.Amount) - loc.TotalSI) <= 0.05m)
                    {
                        loc.DetailRows = groups[index];
                        foreach (var det in loc.DetailRows)
                        {
                            var heading = det.Heading.Trim();
                            if (heading.Equals("Contract Price", StringComparison.OrdinalIgnoreCase))
                                loc.ContractPrice = det.Amount;
                            else if (heading.StartsWith("Issure", StringComparison.OrdinalIgnoreCase)
                                  || heading.StartsWith("Issue", StringComparison.OrdinalIgnoreCase))
                                loc.IssueMaterial = det.Amount;
                        }
                    }
                    else if (Math.Abs(loc.ContractPrice + loc.IssueMaterial - loc.TotalSI) > 0.05m)
                    {
                        loc.ContractPrice = loc.TotalSI - loc.IssueMaterial;
                        loc.DetailRows = DefaultDetailRows(loc);
                    }

                    model.Locations.Add(loc);
                }
            }
            else
            {
                // Legacy fallback: single location from the quotation row
                var loc = new CARLocationViewModel
                {
                    LocationNo = 1,
                    CompanyName = coCode.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                                            .FirstOrDefault()?.Trim() ?? "",
                    Occupancy = GetString(d, "CAR_Project_Description"),
                    RiskCode = GetString(d, "CAR_Risk_Code"),
                    ProjectName = GetString(d, "CAR_Erection_Site"),
                    ContractPrice = GetDecimal(d, "CAR_Contract_Price"),
                    IssueMaterial = GetDecimal(d, "CAR_Issure_Material"),
                    TotalSI = GetDecimal(d, "CAR_Project_Cost"),
                    RateFMonth = GetDecimal(d, "CAR_Min3Month_Rate"),
                    RateTenMonth = GetDecimal(d, "CAR_Add3Month_Rate"),
                    Pc10Months = Math.Max(0, GetInt(d, "CAR_PolicyPeriod", 12) - 3),
                    Pc24Months = 0m,
                    Discount = GetDecimal(d, "CAR_Discount"),
                    StfiChecked = GetDecimal(d, "CAR_STFI_Premium") != 0,
                    StfiRate = GetDecimal(d, "CAR_STFI_Rate"),
                    StfiAmt = GetDecimal(d, "CAR_STFI_Premium"),
                    EqChecked = GetDecimal(d, "CAR_EQ_Amt") != 0,
                    EqRate = GetDecimal(d, "CAR_EQ_Rate"),
                    EqAmt = GetDecimal(d, "CAR_EQ_Amt"),
                    Terrorism500 = GetDecimal(d, "CAR_Terrorism_Premium") != 0,
                    TerrorismAmt = GetDecimal(d, "CAR_Terrorism_Premium"),
                    BasicPremium = GetDecimal(d, "CAR_CAR_Premium_Amt"),
                    TotalPremium = GetDecimal(d, "CAR_Total_Premium"),
                    GstAmt = GetDecimal(d, "CAR_STax_Amt"),
                    FinalPremium = GetDecimal(d, "CAR_Final_Premium"),
                    NatcatDiscount = GetDecimal(d, "CAR_NatCatDiscount"),
                    NatcatDiscountAmt = GetDecimal(d, "CAR_NatCatDiscountAmount"),
                    AfterNatcat = GetDecimal(d, "CAR_Premium_After_NatCatTotal"),
                    Escalation = GetDecimal(d, "Escalation_Percentage"),
                    EscalationAmt = GetDecimal(d, "Escalation_Amount"),
                    LongTermDiscount = GetDecimal(d, "Long_term_discount"),
                    LongTermAmt = GetDecimal(d, "Long_term_amount"),
                    NoOfInstallment = GetInt(d, "CAR_NoofInst", 1),
                    FirstInstallment = GetDecimal(d, "CAR_FirstInst"),
                    OtherInstallment = GetDecimal(d, "CAR_OtherInst"),
                    InstallOption = GetString(d, "Installment_Type", "no-installment"),
                };

                // Zone
                try
                {
                    var zones = (await db.QueryAsync<dynamic>(new CommandDefinition(
                        "EXEC [C358413_imguru].[SP_Get_CAR_Above_Risk_Desc_Zone_Detail_ByQouteID_QuotationID] @QuoteId,@QuotationId",
                        new { QuoteId = quoteId, QuotationId = quotationId },
                        commandType: CommandType.Text, cancellationToken: ct)))
                        .Select(x => (IDictionary<string, object>)x).ToList();

                    if (zones.Count > 0)
                    {
                        loc.StateId = GetInt(zones[0], "FK_StateID");
                        loc.StateName = GetString(zones[0], "Statename");
                        loc.DistrictId = GetInt(zones[0], "FK_DistrictID");
                        loc.DistrictName = GetString(zones[0], "DistrictName");
                        loc.EQZone = FirstStr(zones[0], "CAR_Zone", "Ear_Zone").Trim();
                        loc.LocationRate = zones.Max(z => GetDecimal(z, "CAR_Rate") is var cr && cr > 0 ? cr : GetDecimal(z, "Ear_Rate"));
                    }
                }
                catch { }

                // ── Load saved detail rows from CAR_Engineering_Details_for_CAR_Policy ──
                // Uses CAR_QuoteId / CAR_QuotationId (the correct column names – never Ear_*).
                loc.DetailRows = new List<CARDetailRowViewModel>();
                try
                {
                    var detRows = (await db.QueryAsync<dynamic>(new CommandDefinition(
                        @"SELECT SR_No, Heading, Inputs_In_Cr, Remarks, Rate, Premium, Net_Premium
                          FROM [C358413_imguru].[CAR_Engineering_Details_for_CAR_Policy]
                          WHERE CAR_QuoteId = @QuoteId AND CAR_QuotationId = @QuotationId
                          ORDER BY CAST(SR_No AS INT)",
                        new { QuoteId = quoteId, QuotationId = quotationId },
                        cancellationToken: ct)))
                        .Select(x => (IDictionary<string, object>)x).ToList();

                    loc.DetailRows = detRows.Count > 0
                        ? detRows.Select(r => new CARDetailRowViewModel
                        {
                            Sr = int.TryParse(GetString(r, "SR_No"), out var sn) ? sn : 0,
                            Heading = GetString(r, "Heading"),
                            Amount = GetDecimal(r, "Inputs_In_Cr"),
                            Remarks = GetString(r, "Remarks")
                        }).ToList()
                        : DefaultDetailRows(loc);
                }
                catch
                {
                    loc.DetailRows = DefaultDetailRows(loc);
                }

                model.Locations.Add(loc);
            }
        }

        // ── Form lookups for dropdowns (edit mode) ─────────────────────────────
        var lk = await LoadFormLookupsAsync(ct);
        model.Entities = lk.Entities;
        model.States = lk.States;
        model.InsuranceCompanies = lk.InsuranceCompanies;
        model.Addons = lk.Addons;
        model.Clauses = lk.Clauses;
        model.Deductibles = lk.Deductibles;

        // Deductibles: load the saved names for this quotation so the JS can restore
        // only the previously-ticked checkboxes (not all of them).
        var savedDedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (quoteId > 0 && quotationId > 0)
        {
            try
            {
                var savedDedsRaw = await db.QueryAsync<(string Name, string? Value)>(new CommandDefinition(
                    @"SELECT Deductible, DeductibleValue FROM [dbo].[EAR_Deductible_Data]
              WHERE Above_QuoteID=@qid AND Above_QuotationID=@qqid AND ModuleName='CAR'
                AND Deductible IS NOT NULL AND LTRIM(RTRIM(Deductible))<>''",
                    new { qid = quoteId, qqid = quotationId }, cancellationToken: ct));

                // ✅ renamed from 'd' to 'dedName' to avoid CS0136
                //    (outer scope already declares IDictionary<string,object>? d)
                foreach (var (dedName, dedValue) in savedDedsRaw)
                    if (!string.IsNullOrWhiteSpace(dedName))
                    {
                        savedDedNames.Add(dedName.Trim());
                        if (!string.IsNullOrWhiteSpace(dedValue))
                            model.DeductibleValues[dedName.Trim()] = dedValue.Trim();
                    }
            }
            catch { }
        }
        // null = fresh form (all checked); a list = edit mode (only those names checked)
        bool allChecked = savedDedNames.Count == 0;
        model.SavedDeductibleNames = allChecked ? null : savedDedNames.ToList();

        if (quoteId > 0 && quotationId > 0)
        {
            // Restore add-on selections
            try
            {
                var saved = (await db.QueryAsync<dynamic>(new CommandDefinition(
                    "EXEC [C358413_imguru].[SP_Get_CAR_Above_Risk_Desc_Addon_Detail_ByQouteID_QuotationID] @QuoteId,@QuotationId",
                    new { QuoteId = quoteId, QuotationId = quotationId },
                    commandType: CommandType.Text, cancellationToken: ct)))
                    .Select(x => (IDictionary<string, object>)x).ToList();

                foreach (var a in model.Addons)
                {
                    var s = saved.FirstOrDefault(x =>
                        FirstLong(x, "FK_AddonID", "CAR_AddonId", "Addon_ID", "AddonID") == a.AddonId);
                    if (s != null)
                    {
                        a.Checked = true;
                        a.AddonValue = FirstStr(s, "Car_Addon_Value", "CAR_AddonValue", "AddonValue", "Addon_Value", "Value");
                    }
                }
            }
            catch { }

            // Restore clause selections
            try
            {
                var savedC = (await db.QueryAsync<dynamic>(new CommandDefinition(
                    "EXEC [C358413_imguru].[SP_Get_CAR_Above_Risk_Clause_Detail_ByQouteID_QuotationID] @QuoteId,@QuotationId",
                    new { QuoteId = quoteId, QuotationId = quotationId },
                    commandType: CommandType.Text, cancellationToken: ct)))
                    .Select(x => (IDictionary<string, object>)x).ToList();

                foreach (var c in model.Clauses)
                {
                    var s = savedC.FirstOrDefault(x =>
                        FirstLong(x, "FK_CAR_ClauseId", "FK_ClauseId", "CAR_ClauseId", "ClauseId") == c.ClauseId);
                    if (s != null)
                    {
                        c.Checked = true;
                        c.ClauseValue = FirstStr(s, "CAR_Clause_Value", "Ear_Clause_Value", "ClauseValue", "Clause_Value");
                    }
                }
            }
            catch { }

            // Special conditions
            try
            {
                model.SpecialConditions = (await db.QueryAsync<string>(new CommandDefinition(
                    @"SELECT Special_Conditions FROM [dbo].[EAR_Special_Conditions_Data]
                      WHERE Above_QuoteID=@QuoteId AND Above_QuotationID=@QuotationId AND ModuleName='CAR'
                        AND Special_Conditions IS NOT NULL AND LTRIM(RTRIM(Special_Conditions))<>''",
                    new { QuoteId = quoteId, QuotationId = quotationId }, cancellationToken: ct))).ToList();
            }
            catch { model.SpecialConditions = new(); }

            // Exclusions
            try
            {
                model.Exclusions = (await db.QueryAsync<string>(new CommandDefinition(
                    @"SELECT Exclusions FROM [dbo].[Common_Exclusions_Data]
                      WHERE QuoteID=@QuoteId AND QuotationID=@QuotationId AND ModuleName='CAR'
                        AND Exclusions IS NOT NULL AND LTRIM(RTRIM(Exclusions))<>''",
                    new { QuoteId = quoteId, QuotationId = quotationId }, cancellationToken: ct))).ToList();
            }
            catch { model.Exclusions = new(); }
        }

        return model;
    }

    // =========================================================================
    //  Cascading lookups
    // =========================================================================
    public async Task<IReadOnlyList<LookupItem>> GetEntitiesAsync(CancellationToken ct)
    {
        await using var db = Conn; await db.OpenAsync(ct);
        return (await db.QueryAsync<dynamic>(new CommandDefinition(
            "SELECT ID, ListedEntity FROM [C358413_imguru].[ListedEntityMaster] ORDER BY ListedEntity",
            cancellationToken: ct)))
            .Select(x => new LookupItem(Convert.ToString(x.ID) ?? "", Convert.ToString(x.ListedEntity) ?? ""))
            .ToList();
    }

    public async Task<IReadOnlyList<LookupItem>> GetCompanyCodesAsync(int entityId, CancellationToken ct)
    {
        await using var db = Conn; await db.OpenAsync(ct);
        return (await db.QueryAsync<dynamic>(new CommandDefinition(
            "SELECT CoCode, CompanyName FROM [C358413_imguru].[EntityMigrationMaster] WHERE ListedEntityId=@entityId ORDER BY CompanyName",
            new { entityId }, cancellationToken: ct)))
            .Select(x => new LookupItem(Convert.ToString(x.CoCode) ?? "", Convert.ToString(x.CompanyName) ?? ""))
            .ToList();
    }

    public async Task<IReadOnlyList<LookupItem>> GetStatesAsync(CancellationToken ct)
    {
        await using var db = Conn; await db.OpenAsync(ct);
        IEnumerable<dynamic> rows;
        try
        {
            rows = await db.QueryAsync<dynamic>(new CommandDefinition("[dbo].[SelectState]",
                commandType: CommandType.StoredProcedure, cancellationToken: ct));
        }
        catch
        {
            rows = await db.QueryAsync<dynamic>(new CommandDefinition("[C358413_imguru].[sp_get_State_New]",
                commandType: CommandType.StoredProcedure, cancellationToken: ct));
        }
        return rows
            .Select(x => (IDictionary<string, object>)x)
            .Select(x => new LookupItem(
                GetString(x, "PK_StateID", GetString(x, "PK_Stateid", GetString(x, "StateID"))),
                GetString(x, "Statename", GetString(x, "State_Name", GetString(x, "StateName")))))
            .Where(x => !string.IsNullOrWhiteSpace(x.Value))
            .ToList();
    }

    public async Task<IReadOnlyList<LookupItem>> GetDistrictsAsync(int stateId, CancellationToken ct)
    {
        if (stateId <= 0) return Array.Empty<LookupItem>();
        await using var db = Conn; await db.OpenAsync(ct);

        IEnumerable<IDictionary<string, object>> rows = Enumerable.Empty<IDictionary<string, object>>();

        try
        {
            var r = await db.QueryAsync<dynamic>(new CommandDefinition(
                "[C358413_imguru].[sp_get_District_byStateId]",
                new { FK_StateId = stateId },
                commandType: CommandType.StoredProcedure, cancellationToken: ct));
            rows = r.Select(x => (IDictionary<string, object>)x).ToList();
        }
        catch { }

        if (!rows.Any())
        {
            try
            {
                var r = await db.QueryAsync<dynamic>(new CommandDefinition(
                    "EXEC [C358413_imguru].[sp_get_District_byStateId] @FK_StateId",
                    new { FK_StateId = stateId },
                    commandType: CommandType.Text, cancellationToken: ct));
                rows = r.Select(x => (IDictionary<string, object>)x).ToList();
            }
            catch { }
        }

        if (!rows.Any())
        {
            var tableAttempts = new[]
            {
                "SELECT PK_DistrictId, DistrictName FROM [C358413_imguru].[District_Master] WHERE FK_StateId=@stateId ORDER BY DistrictName",
                "SELECT PK_DistrictID AS PK_DistrictId, District_Name AS DistrictName FROM [C358413_imguru].[District_Master] WHERE FK_StateID=@stateId ORDER BY District_Name",
                "SELECT PK_DistrictId, DistrictName FROM [dbo].[District_Master] WHERE FK_StateId=@stateId ORDER BY DistrictName",
            };
            foreach (var sql in tableAttempts)
            {
                try
                {
                    var r = await db.QueryAsync<dynamic>(new CommandDefinition(sql, new { stateId }, cancellationToken: ct));
                    rows = r.Select(x => (IDictionary<string, object>)x).ToList();
                    if (rows.Any()) break;
                }
                catch { }
            }
        }

        return rows
            .Select(x => new LookupItem(
                GetString(x, "PK_DistrictId",
                    GetString(x, "PK_DistrictID",
                        GetString(x, "DistrictId",
                            GetString(x, "DistrictID",
                                GetString(x, "Id", GetString(x, "id")))))),
                GetString(x, "DistrictName",
                    GetString(x, "District_Name",
                        GetString(x, "Name",
                            GetString(x, "name", ""))))))
            .Where(x => !string.IsNullOrWhiteSpace(x.Value))
            .ToList();
    }

    public Task<IReadOnlyList<LookupItem>> GetDescriptionHeadersAsync(CancellationToken ct)
    {
        IReadOnlyList<LookupItem> headers = new List<LookupItem>
        {
            new("1",  "Residential and commercial buildings, Office buildings, Schools, Universities, Hotels, Motels, Restaurants, Hospitals, Airport buildings of"),
            new("2",  "Theaters, Auditorium and Cinema Halls"),
            new("3",  "Factory sheds, Warehouses, Cold storages, Hangars"),
            new("4",  "Chimneys, Silos and Cooling Towers (other than hyperbolic or natural draught type) TV Towers"),
            new("5",  "Roads"),
            new("6",  "Interior decoration works"),
            new("7",  "Runways, Aprons and Air Taxiways at Airports"),
            new("8",  "Flyovers on Land"),
            new("9",  "Subways on Land"),
            new("10", "Road bridges on land made of"),
            new("11", "Bridges on rivers/creeks, dams/coffer dams, aqua ducts, via-ducts, barrages, structure works in water"),
            new("12", "(I) Reservoirs/Tanks of materials (Other than steel)"),
            new("13", "(I) Reservoirs/Tanks of steel"),
            new("14", "Tunnels"),
            new("15", "Laying of oil/gas pipelines"),
            new("16", "Water supply"),
            new("17", "Sewage disposal"),
        };
        return Task.FromResult(headers);
    }

    public async Task<IReadOnlyList<LookupItem>> GetDescriptionsByHeaderAsync(long headerId, CancellationToken ct)
    {
        await using var db = Conn; await db.OpenAsync(ct);
        return (await db.QueryAsync<dynamic>(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Get_CAR_Risk_Desc_Master_ByHeaderID] @CAR_HeaderID",
            new { CAR_HeaderID = headerId }, commandType: CommandType.Text, cancellationToken: ct)))
            .Select(x => (IDictionary<string, object>)x)
            .Select(x => new LookupItem(GetString(x, "CAR_Description"), GetString(x, "CAR_Description")))
            .ToList();
    }

    // =========================================================================
    //  Location rates
    // =========================================================================
    public async Task<CARLocationRateResult> GetLocationRatesAsync(
        string occupancy, int stateId, int districtId,
        string? inceptionDate, int policyMonths, CancellationToken ct)
    {
        await using var db = Conn;
        await db.OpenAsync(ct);

        var result = new CARLocationRateResult();
        DateTime dtDate = DateTime.TryParse(inceptionDate, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var pd) ? pd : DateTime.Today;

        if (!string.IsNullOrWhiteSpace(occupancy))
        {
            try
            {
                var desc = (await db.QueryAsync<dynamic>(new CommandDefinition(
                    "EXEC [C358413_imguru].[SP_Get_CAR_Risk_Desc_Master_AutoComplete] @Description",
                    new { Description = occupancy }, commandType: CommandType.Text, cancellationToken: ct)))
                    .Select(x => (IDictionary<string, object>)x).FirstOrDefault();

                if (desc != null)
                {
                    long descId = GetLong(desc, "PK_CAR_DescID");
                    if (descId > 0)
                    {
                        var byId = (await db.QueryAsync<dynamic>(new CommandDefinition(
                            "EXEC [C358413_imguru].[SP_Get_CAR_Risk_Desc_Master_ByID] @PK_CAR_DescID",
                            new { PK_CAR_DescID = descId }, commandType: CommandType.Text, cancellationToken: ct)))
                            .Select(x => (IDictionary<string, object>)x).FirstOrDefault();

                        if (byId != null)
                        {
                            result.RiskCode = GetString(byId, "CAR_RiskCode");
                            result.RateFMonth = GetDecimal(byId, "CAR_MinThreeM_Rate");
                            result.RateTenMonth = GetDecimal(byId, "CAR_AddThreeM_Rate");
                            result.Rate24Month = 0m;
                            result.Pc10Months = policyMonths > 3 ? policyMonths - 3 : 0;
                            result.Pc24Months = 0;
                            result.TerrorismRate = GetDecimal(byId, "CAR_Terrorism_Rate");
                        }
                    }
                }
            }
            catch { }
        }

        if (stateId > 0 && districtId > 0)
        {
            try
            {
                var fz = (await db.QueryAsync<dynamic>(new CommandDefinition(
                    "EXEC [C358413_imguru].[sp_get_fireZone] @fk_countryId, @fk_statesId, @fk_districtid",
                    new { fk_countryId = 1, fk_statesId = stateId, fk_districtid = districtId },
                    commandType: CommandType.Text, cancellationToken: ct)))
                    .Select(x => (IDictionary<string, object>)x).FirstOrDefault();

                if (fz != null)
                {
                    result.Zone = GetString(fz, "fire_zoneName").Trim();

                    var eqRates = (await db.QueryAsync<dynamic>(new CommandDefinition(
                        "[C358413_imguru].[SP_Get_Ear_Engineering_EarthQuakeRate_Master]",
                        commandType: CommandType.StoredProcedure, cancellationToken: ct)))
                        .Select(x => (IDictionary<string, object>)x)
                        .Where(x => DateTime.TryParse(GetString(x, "Ear_ApplicableDate"),
                            CultureInfo.InvariantCulture, DateTimeStyles.None, out var d2) && d2 <= dtDate)
                        .OrderByDescending(x => GetString(x, "Ear_ApplicableDate"))
                        .FirstOrDefault();

                    if (eqRates != null)
                        result.EqAnnualRate = result.Zone switch
                        {
                            "I" => GetDecimal(eqRates, "Ear_Zone1Rate"),
                            "II" => GetDecimal(eqRates, "Ear_Zone2Rate"),
                            "III" => GetDecimal(eqRates, "Ear_Zone3Rate"),
                            "IV" => GetDecimal(eqRates, "Ear_Zone4Rate"),
                            _ => 0m
                        };
                }
            }
            catch { }
        }

        try
        {
            var stfiRows = (await db.QueryAsync<dynamic>(new CommandDefinition(
                "[C358413_imguru].[SP_Get_STFI_master]",
                commandType: CommandType.StoredProcedure, cancellationToken: ct)))
                .Select(x => (IDictionary<string, object>)x)
                .Where(x =>
                    string.Equals(GetString(x, "STFI_Product"), "CAR", StringComparison.OrdinalIgnoreCase) &&
                    DateTime.TryParse(GetString(x, "STFI_AppliFromDate"), CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var appDate) && appDate <= dtDate)
                .OrderByDescending(x => GetString(x, "STFI_AppliFromDate"))
                .FirstOrDefault();

            if (stfiRows != null)
                result.StfiAnnualRate = GetDecimal(stfiRows, "STFI_BasicRate");
        }
        catch { }

        return result;
    }

    // =========================================================================
    //  Calculate location
    // =========================================================================
    public CARLocationViewModel CalculateLocation(CARLocationViewModel loc, int policyPeriod = 12)
    {
        int addMonths = policyPeriod > 3 ? policyPeriod - 3 : 0;
        decimal periodRate = loc.RateFMonth + (loc.RateTenMonth * addMonths);
        decimal discountAmt = periodRate * loc.Discount / 100m;
        decimal rateAD = periodRate - discountAmt;
        loc.BasicPremium = loc.TotalSI * rateAD / 1000m;
        loc.StfiAmt = loc.StfiChecked ? loc.TotalSI * loc.StfiRate / 1000m : 0m;
        loc.EqAmt = loc.EqChecked ? loc.TotalSI * loc.EqRate / 1000m : 0m;
        loc.NatcatDiscountAmt = (loc.BasicPremium + loc.StfiAmt + loc.EqAmt) * loc.NatcatDiscount / 100m;
        loc.NatcatTotal = loc.BasicPremium + loc.StfiAmt + loc.EqAmt - loc.NatcatDiscountAmt;
        loc.EscalationAmt = loc.TotalSI * loc.Escalation / 100m;
        loc.EscalationTotal = loc.TotalSI + loc.EscalationAmt;
        loc.TerrorismAmt = loc.Terrorism500
            ? Math.Round(loc.EscalationTotal * 0.21m / 12m * policyPeriod / 1000m, 2) : 0m;
        loc.LongTermAmt = loc.NatcatTotal * loc.LongTermDiscount / 100m;
        loc.TotalPremium = loc.NatcatTotal + loc.TerrorismAmt - loc.LongTermAmt;
        loc.GstAmt = Math.Round(loc.TotalPremium * 18m / 100m, 2);
        loc.FinalPremium = loc.TotalPremium + loc.GstAmt;
        return loc;
    }

    // =========================================================================
    //  Save  (INSERT path)
    // =========================================================================
    public async Task<CARSaveResult> SaveAsync(
        CARAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct)
    {
        await using var db = Conn;
        await db.OpenAsync(ct);
        using var tx = (SqlTransaction)await db.BeginTransactionAsync(ct);
        try
        {
            if (model.QuoteId <= 0)
            {
                var compCode = model.SelectedCompanyCodes?.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
                              ?? model.EntityId.ToString(CultureInfo.InvariantCulture);
                model.UniqueNumber = await GenerateUniqueQuoteNumberAsync(
                    db, tx, compCode, model.EntityName ?? string.Empty, ct);
            }

            if (model.QuoteId <= 0)
            {
                var qid = await ExecuteAndGetIdAsync(db, tx, @"
EXEC [C358413_imguru].[SP_Insert_CAR_Above_Risk_Desc_Header_Master]
@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12,@p13,@p14,@p15,@p16,@p17,@p18,@p19,@p20",
                    HeaderInsertParams(model, loginId, locationId),
                    new[] { "PK_Above_QuoteID", "PK_QuoteID", "QuoteID" }, ct);

                if (qid > 0) model.QuoteId = qid;
                await TryWriteNewHeaderColumnsAsync(db, tx, model, ct);
            }
            else
            {
                await db.ExecuteAsync(@"
EXEC [C358413_imguru].[SP_Update_CAR_Above_Risk_Desc_Header_Master]
@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12,@p13,@p14,@p15,@p16,@p17,@p18,@p19",
                    HeaderUpdateParams(model, loginId), tx);

                await TryWriteNewHeaderColumnsAsync(db, tx, model, ct);
            }

            var qqid = await ExecuteAndGetIdAsync(db, tx,
                MainInsertSql(), BuildMainParams(model, loginId, locationId, isInsert: true),
                new[] { "PK_Above_QuotationID", "PK_QuotationID", "QuotationID" }, ct);

            if (qqid > 0) model.QuotationId = qqid;

            if (model.QuoteId <= 0 || model.QuotationId <= 0)
                throw new InvalidOperationException(
                    $"SPs did not return ids (QuoteId={model.QuoteId}, QuotationId={model.QuotationId}).");

            await SaveChildrenAsync(db, tx, model, loginId, locationId, ct);

            tx.Commit();
            return new CARSaveResult
            {
                Success = true,
                QuoteId = model.QuoteId,
                QuotationId = model.QuotationId,
                UniqueNumber = model.UniqueNumber,
                Message = "CAR quotation saved successfully."
            };
        }
        catch (Exception ex)
        {
            try { tx.Rollback(); } catch { }
            return new CARSaveResult { Success = false, Message = ex.Message };
        }
    }

    // =========================================================================
    //  Update
    // =========================================================================
    public async Task<CARSaveResult> UpdateAsync(
        CARAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct)
    {
        if (model.QuoteId > 0)
        {
            try
            {
                await using var db2 = Conn;
                await db2.OpenAsync(ct);
                var pk = await HeaderPkColumnAsync(db2, null, ct);

                // Read whatever is currently stored in the DB.
                var dbUniqueNumber = await db2.ExecuteScalarAsync<string?>(new CommandDefinition(
                    $"SELECT TOP 1 UniqueNumber FROM {HeaderTable} WHERE [{pk}]=@quoteId",
                    new { quoteId = model.QuoteId }, cancellationToken: ct));

                if (!string.IsNullOrWhiteSpace(dbUniqueNumber))
                {
                    // DB already has a number — always honour it (preserves the original quote ref).
                    model.UniqueNumber = dbUniqueNumber;
                }
                else
                {
                    // DB row has no UniqueNumber yet (older record saved before this logic existed).
                    // Generate a fresh one and write it back immediately so it is persisted
                    // even if the main SaveAsync call fails partway through.
                    using var tx2 = (SqlTransaction)await db2.BeginTransactionAsync(ct);
                    try
                    {
                        var compCode = model.SelectedCompanyCodes?.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
                                      ?? model.EntityId.ToString(CultureInfo.InvariantCulture);

                        model.UniqueNumber = await GenerateUniqueQuoteNumberAsync(
                            db2, tx2, compCode, model.EntityName ?? string.Empty, ct);

                        // Persist immediately to the header row so the number is never lost.
                        await db2.ExecuteAsync(
                            $"UPDATE {HeaderTable} SET UniqueNumber = @un WHERE [{pk}] = @quoteId",
                            new { un = model.UniqueNumber, quoteId = model.QuoteId }, tx2);

                        tx2.Commit();
                    }
                    catch
                    {
                        try { tx2.Rollback(); } catch { }
                        // Generation failed — leave UniqueNumber empty; SaveAsync will still proceed.
                        model.UniqueNumber = string.Empty;
                    }
                }
            }
            catch { }
        }

        var result = await SaveAsync(model, loginId, locationId, ct);
        if (result != null && string.IsNullOrWhiteSpace(result.UniqueNumber))
            result.UniqueNumber = model.UniqueNumber;
        return result!;
    }

    // =========================================================================
    //  Private – header helpers
    // =========================================================================
    private static string? _headerPkColumn;
    private static async Task<string> HeaderPkColumnAsync(
        SqlConnection db, SqlTransaction? tx, CancellationToken ct)
    {
        if (_headerPkColumn != null) return _headerPkColumn;
        var name = await db.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT TOP 1 name FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND is_identity = 1",
            new { t = HeaderTable }, transaction: tx, cancellationToken: ct));
        return _headerPkColumn = string.IsNullOrWhiteSpace(name) ? "PK_Above_QuoteID" : name;
    }

    private static object HeaderInsertParams(CARAboveRiskViewModel m, int loginId, int locationId) => new
    {
        p1 = DateTime.UtcNow,
        p2 = (long)loginId,
        p3 = m.ClientType ?? "Corporate",
        p4 = m.InsuredName ?? string.Empty,
        p5 = m.InsuredName ?? string.Empty,
        p6 = m.Address ?? string.Empty,
        p7 = m.ProjectStartDate ?? (DateTime?)null,
        p8 = m.Intermediate ?? string.Empty,
        p9 = string.Empty,
        p10 = true,
        p11 = string.Empty,
        p12 = true,
        p13 = m.MobileNo ?? string.Empty,
        p14 = m.EmailId ?? string.Empty,
        p15 = 0L,
        p16 = 0L,
        p17 = 0L,
        p18 = m.ProductId,
        p19 = m.OtherDetail ?? string.Empty,
        p20 = locationId
    };

    private static object HeaderUpdateParams(CARAboveRiskViewModel m, int loginId) => new
    {
        p1 = m.QuoteId,
        p2 = (long)loginId,
        p3 = m.ClientType ?? "Corporate",
        p4 = m.InsuredName ?? string.Empty,
        p5 = m.InsuredName ?? string.Empty,
        p6 = m.Address ?? string.Empty,
        p7 = m.ProjectStartDate ?? (DateTime?)null,
        p8 = m.Intermediate ?? string.Empty,
        p9 = string.Empty,
        p10 = true,
        p11 = string.Empty,
        p12 = true,
        p13 = m.MobileNo ?? string.Empty,
        p14 = m.EmailId ?? string.Empty,
        p15 = 0L,
        p16 = 0L,
        p17 = 0L,
        p18 = m.ProductId,
        p19 = m.OtherDetail ?? string.Empty
    };

    private static async Task TryWriteNewHeaderColumnsAsync(
        SqlConnection db, SqlTransaction tx,
        CARAboveRiskViewModel model, CancellationToken ct)
    {
        try
        {
            var pk = await HeaderPkColumnAsync(db, tx, ct);
            var coCode = string.Join(",",
                model.SelectedCompanyCodes?.Where(x => !string.IsNullOrWhiteSpace(x)) ?? Enumerable.Empty<string>());

            await db.ExecuteAsync($@"
UPDATE {HeaderTable}
SET    CAR_Listed_Entity = @entity,
       CAR_Co_Code       = @coCode,
       UniqueNumber      = @un,
       CAR_Notes         = @notes
WHERE  [{pk}] = @quoteId",
                new
                {
                    entity = model.EntityName ?? string.Empty,
                    coCode,
                    un = model.UniqueNumber ?? string.Empty,
                    notes = model.Notes ?? string.Empty,
                    quoteId = model.QuoteId
                }, tx);
        }
        catch { }
    }

    // =========================================================================
    //  Private – main quotation row helpers
    // =========================================================================
    private static string MainInsertSql() => @"
EXEC [C358413_imguru].[SP_Insert_CAR_Above_Risk_Desc_Master]
@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,
@p11,@p12,@p13,@p14,@p15,@p16,@p17,@p18,@p19,@p20,
@p21,@p22,@p23,@p24,@p25,@p26,@p27,@p28,@p29,@p30,
@p31,@p32,@p33,@p34,@p35,@p36,@p37,@p38,@p39,@p40,
@p41,@p42,@p43,@p44,@p45,@p46,@p47,@p48,@p49,@p50,
@p51,@p52,@p53,@p54,@p55,@p56,@p57,@p58,@p59,@p60,
@p61,@p62,@p63,@p64,@p65";

    private static string MainUpdateSql() => @"
EXEC [C358413_imguru].[SP_Update_CAR_Above_Risk_Desc_Master]
@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,
@p11,@p12,@p13,@p14,@p15,@p16,@p17,@p18,@p19,@p20,
@p21,@p22,@p23,@p24,@p25,@p26,@p27,@p28,@p29,@p30,
@p31,@p32,@p33,@p34,@p35,@p36,@p37,@p38,@p39,@p40,
@p41,@p42,@p43,@p44,@p45,@p46,@p47,@p48,@p49,@p50,
@p51,@p52,@p53,@p54,@p55,@p56,@p57,@p58,@p59,@p60,
@p61,@p62,@p63,@p64";

    private static object BuildMainParams(
        CARAboveRiskViewModel model, int loginId, int locationId, bool isInsert)
    {
        decimal totalSI = model.Locations.Sum(x => x.TotalSI);
        decimal contractPrice = model.Locations.Sum(x => x.ContractPrice);
        decimal issueMat = model.Locations.Sum(x => x.IssueMaterial);
        decimal basicPremium = model.Locations.Sum(x => x.BasicPremium);
        decimal stfiPremium = model.Locations.Sum(x => x.StfiAmt);
        decimal eqPremium = model.Locations.Sum(x => x.EqAmt);
        decimal terrorPremium = model.Locations.Sum(x => x.TerrorismAmt);
        decimal totalPremium = model.Locations.Sum(x => x.TotalPremium);
        decimal gstAmt = model.Locations.Sum(x => x.GstAmt);
        decimal finalPremium = model.Locations.Sum(x => x.FinalPremium);
        decimal natcatDis = model.Locations.Sum(x => x.NatcatDiscount);
        decimal natcatDisAmt = model.Locations.Sum(x => x.NatcatDiscountAmt);
        decimal afterNatcat = model.Locations.Sum(x => x.AfterNatcat);
        decimal escalPct = model.Locations.Sum(x => x.Escalation);
        decimal escalAmt = model.Locations.Sum(x => x.EscalationAmt);
        decimal ltDiscount = model.Locations.Sum(x => x.LongTermDiscount);
        decimal ltAmt = model.Locations.Sum(x => x.LongTermAmt);

        var loc = model.Locations.FirstOrDefault() ?? new CARLocationViewModel();
        var installmentType = string.IsNullOrWhiteSpace(model.InstallmentType) ? "no-installment" : model.InstallmentType;
        int installments = installmentType == "quarterly" ? 4 : installmentType == "half-yearly" ? 2 : 1;
        decimal installmentAmount = finalPremium / installments;

        decimal addMonths = model.PolicyPeriod > 3 ? model.PolicyPeriod - 3 : 0;
        decimal periodRate = loc.RateFMonth + (loc.RateTenMonth * addMonths);
        decimal discountAmt = periodRate * loc.Discount / 100m;
        decimal rateAfterDis = periodRate - discountAmt;

        return new
        {
            p1 = isInsert ? (object)DateTime.UtcNow : (object)model.QuotationId,
            p2 = isInsert ? (object)model.QuoteId : (object)(model.ProjectStartDate ?? (DateTime?)null),
            p3 = isInsert ? (object?)(model.ProjectStartDate ?? (DateTime?)null) : model.PolicyPeriod.ToString(),
            p4 = model.PolicyPeriod.ToString(),
            p5 = model.PolicyPeriod.ToString(),
            p6 = model.ProjectEndDate ?? (DateTime?)null,
            p7 = model.Hypothecation ?? string.Empty,
            p8 = (long)model.InsuranceCompanyId,
            p9 = loc.Occupancy ?? string.Empty,
            p10 = !string.IsNullOrWhiteSpace(model.ProjectName) ? model.ProjectName : loc.ProjectName ?? string.Empty,
            p11 = D(contractPrice),
            p12 = D(issueMat),
            p13 = D(totalSI),
            p14 = loc.RiskCode ?? string.Empty,
            p15 = D(loc.RateFMonth),
            p16 = I(loc.Pc10Months),
            p17 = D(loc.RateTenMonth),
            p18 = I(addMonths),
            p19 = D(loc.Discount),
            p20 = D(discountAmt),
            p21 = D(rateAfterDis),
            p22 = D(basicPremium),
            p23 = 0m,
            p24 = D(loc.StfiRate),
            p25 = D(stfiPremium),
            p26 = loc.EQZone ?? string.Empty,
            p27 = D(loc.EqRate),
            p28 = D(eqPremium),
            p29 = D(eqPremium),
            p30 = string.Empty,
            p31 = 0m,
            p32 = 0m,
            p33 = 0m,
            p34 = string.Empty,
            p35 = 0m,
            p36 = 0m,
            p37 = 0m,
            p38 = string.Empty,
            p39 = 0m,
            p40 = 0m,
            p41 = 0m,
            p42 = D(terrorPremium > 0 ? 0.21m / 12m * model.PolicyPeriod : 0m),
            p43 = D(terrorPremium),
            p44 = D(totalPremium),
            p45 = 18m,
            p46 = D(gstAmt),
            p47 = D(finalPremium),
            p48 = installments,
            p49 = D(installmentAmount),
            p50 = D(installments > 1 ? installmentAmount : 0m),
            p51 = true,
            p52 = false,
            p53 = (DateTime?)null,
            p54 = locationId,
            p55 = isInsert ? (object?)installmentType : null,
            p56 = model.ProjectDescription ?? string.Empty,
            p57 = D(natcatDis),
            p58 = D(natcatDisAmt),
            p59 = D(afterNatcat),
            p60 = model.PolicyStartDate ?? (DateTime?)null,
            p61 = model.PolicyEndDate ?? (DateTime?)null,
            p62 = D(escalPct),
            p63 = D(escalAmt),
            p64 = D(ltDiscount),
            p65 = isInsert ? (object?)D(ltAmt) : null
        };
    }

    // =========================================================================
    //  Private – children (locations, zones, add-ons, clauses, deductibles)
    // =========================================================================
    private static async Task SaveChildrenAsync(
        SqlConnection db, SqlTransaction tx,
        CARAboveRiskViewModel model,
        int loginId, int locationId,
        CancellationToken ct)
    {
        long qid = model.QuoteId;
        long qqid = model.QuotationId;

        // ── Location-wise rows ────────────────────────────────────────────────
        try
        {
            await db.ExecuteAsync(
                $"DELETE FROM {LocationTable} WHERE CAR_QuoteID=@qid AND CAR_QuotationID=@qqid",
                new { qid, qqid }, tx);
        }
        catch { }

        foreach (var loc in model.Locations)
        {
            try
            {
                await db.ExecuteAsync($@"
INSERT INTO {LocationTable}
(CAR_QuoteID, CAR_QuotationID, CAR_LocationNo,
 CAR_CompanyName, CAR_Occupancy, CAR_RiskCode,
 CAR_StateID, CAR_StateName, CAR_DistrictID, CAR_DistrictName,
 CAR_EQZone, CAR_EQRate,
 CAR_ProjectName, CAR_ContractPrice, CAR_IssueMaterial, CAR_ProjectCost,
 CAR_BasicPremium, CAR_STFIPremium, CAR_EQPremium,
 CAR_TerrorismPremium, CAR_TotalPremium, CAR_GSTAmount, CAR_FinalPremium,
 CAR_RateFMonth, CAR_Pc10Months, CAR_RateTenMonth, CAR_Pc24Months,
 CAR_Discount, CAR_StfiRate,
 CAR_NatCatDiscount, CAR_NatCatDiscountAmt, CAR_NatCatTotal, CAR_AfterNatCat,
 CAR_Escalation, CAR_EscalationAmt, CAR_EscalationTotal,
 CAR_LongTermDiscount, CAR_LongTermAmt,
 CAR_StfiChecked, CAR_EqChecked, CAR_Terrorism500,
 CAR_InstallOption, CAR_NoOfInst, CAR_FirstInst, CAR_OtherInst,
 CAR_LocationRate, CreatedOn)
VALUES
(@QuoteId, @QuotationId, @LocationNo,
 @CompanyName, @Occupancy, @RiskCode,
 @StateId, @StateName, @DistrictId, @DistrictName,
 @EQZone, @EqRate,
 @ProjectName, @ContractPrice, @IssueMaterial, @TotalSI,
 @BasicPremium, @StfiAmt, @EqAmt,
 @TerrorismAmt, @TotalPremium, @GstAmt, @FinalPremium,
 @RateFMonth, @Pc10Months, @RateTenMonth, @Pc24Months,
 @Discount, @StfiRate,
 @NatcatDiscount, @NatcatDiscountAmt, @NatcatTotal, @AfterNatcat,
 @Escalation, @EscalationAmt, @EscalationTotal,
 @LongTermDiscount, @LongTermAmt,
 @StfiChecked, @EqChecked, @Terrorism500,
 @InstallOption, @NoOfInstallment, @FirstInstallment, @OtherInstallment,
 @LocationRate, GETDATE())",
                    new
                    {
                        QuoteId = qid,
                        QuotationId = qqid,
                        LocationNo = I(loc.LocationNo),
                        loc.CompanyName,
                        loc.Occupancy,
                        loc.RiskCode,
                        StateId = I(loc.StateId),
                        loc.StateName,
                        DistrictId = I(loc.DistrictId),
                        loc.DistrictName,
                        loc.EQZone,
                        EqRate = D(loc.EqRate),
                        loc.ProjectName,
                        ContractPrice = D(loc.ContractPrice),
                        IssueMaterial = D(loc.IssueMaterial),
                        TotalSI = D(loc.TotalSI),
                        BasicPremium = D(loc.BasicPremium),
                        StfiAmt = D(loc.StfiAmt),
                        EqAmt = D(loc.EqAmt),
                        TerrorismAmt = D(loc.TerrorismAmt),
                        TotalPremium = D(loc.TotalPremium),
                        GstAmt = D(loc.GstAmt),
                        FinalPremium = D(loc.FinalPremium),
                        RateFMonth = D(loc.RateFMonth),
                        Pc10Months = I(loc.Pc10Months),
                        RateTenMonth = D(loc.RateTenMonth),
                        Pc24Months = I(loc.Pc24Months),
                        Discount = D(loc.Discount),
                        StfiRate = D(loc.StfiRate),
                        NatcatDiscount = D(loc.NatcatDiscount),
                        NatcatDiscountAmt = D(loc.NatcatDiscountAmt),
                        NatcatTotal = D(loc.NatcatTotal),
                        AfterNatcat = D(loc.AfterNatcat),
                        Escalation = D(loc.Escalation),
                        EscalationAmt = D(loc.EscalationAmt),
                        EscalationTotal = D(loc.EscalationTotal),
                        LongTermDiscount = D(loc.LongTermDiscount),
                        LongTermAmt = D(loc.LongTermAmt),
                        loc.StfiChecked,
                        loc.EqChecked,
                        loc.Terrorism500,
                        loc.InstallOption,
                        NoOfInstallment = I(loc.NoOfInstallment),
                        FirstInstallment = D(loc.FirstInstallment),
                        OtherInstallment = D(loc.OtherInstallment),
                        LocationRate = D(loc.LocationRate)
                    }, tx);
            }
            catch { }
        }

        // ── CAR_Engineering_Details_for_CAR_Policy ────────────────────────────
        // DELETE uses CAR_QuoteId / CAR_QuotationId — the real column names, never Ear_*.
        try
        {
            await db.ExecuteAsync(
                $"DELETE FROM {DetailTable} WHERE CAR_QuoteId=@qid AND CAR_QuotationId=@qqid",
                new { qid, qqid }, tx);
        }
        catch { }

        foreach (var loc in model.Locations)
        {
            var detailRows = (loc.DetailRows != null && loc.DetailRows.Count > 0)
                ? loc.DetailRows
                : DefaultDetailRows(loc);

            var totalInputsInCr = detailRows.Sum(r => r.Amount);

            foreach (var det in detailRows)
            {
                try
                {
                    // INSERT uses CAR_QuoteId / CAR_QuotationId (correct column names).
                    await db.ExecuteAsync(@"
INSERT INTO [C358413_imguru].[CAR_Engineering_Details_for_CAR_Policy]
(
    CAR_QuotationId,
    CAR_QuoteId,
    Project,
    SR_No,
    Heading,
    Inputs_In_Cr,
    Remarks,
    Total_Inputs_In_Cr,
    Rate,
    Premium,
    Net_Premium,
    Is_Active,
    Created_By,
    Created_Date,
    Modified_By,
    Modified_Date
)
VALUES
(
    @QuotationId,
    @QuoteId,
    @Project,
    @SR_No,
    @Heading,
    @Inputs_In_Cr,
    @Remarks,
    @Total_Inputs_In_Cr,
    @Rate,
    @Premium,
    @Net_Premium,
    @Is_Active,
    @Created_By,
    @Created_Date,
    @Modified_By,
    @Modified_Date
);",
                        new
                        {
                            QuotationId = qqid,
                            QuoteId = qid,
                            Project = loc.ProjectName ?? string.Empty,
                            SR_No = det.Sr.ToString(),
                            Heading = det.Heading ?? string.Empty,
                            Inputs_In_Cr = D(det.Amount),
                            Remarks = det.Remarks ?? string.Empty,
                            Total_Inputs_In_Cr = D(totalInputsInCr),
                            Rate = D(loc.BasicPremium > 0 && loc.TotalSI > 0
                                                    ? loc.BasicPremium / loc.TotalSI * 1000m
                                                    : 0m),
                            Premium = D(loc.BasicPremium),
                            Net_Premium = D(loc.TotalPremium),
                            Is_Active = true,
                            Created_By = loginId,
                            Created_Date = DateTime.UtcNow,
                            Modified_By = (int?)null,
                            Modified_Date = (DateTime?)null
                        }, tx);
                }
                catch { }
            }
        }

        // ── Zones ─────────────────────────────────────────────────────────────
        await db.ExecuteAsync(
            "EXEC [C358413_imguru].[SP_Delete_CAR_Above_Risk_Desc_Zone_Master] @p1,@p2",
            new { p1 = qid, p2 = qqid }, tx);

        foreach (var loc in model.Locations.Where(x => x.StateId > 0 && x.DistrictId > 0))
            await db.ExecuteAsync(
                "EXEC [C358413_imguru].[SP_Insert_CAR_Above_Risk_Desc_Zone_Master] @p1,@p2,@p3,@p4,@p5,@p6",
                new { p1 = qid, p2 = qqid, p3 = loc.StateId, p4 = loc.DistrictId, p5 = loc.EQZone ?? "", p6 = loc.LocationRate }, tx);

        // ── Add-ons ───────────────────────────────────────────────────────────
        await db.ExecuteAsync(
            "EXEC [C358413_imguru].[SP_Delete_CAR_Above_Risk_Desc_Addon_Master] @p1,@p2",
            new { p1 = qid, p2 = qqid }, tx);

        foreach (var a in model.Addons.Where(x => x.Checked))
            await db.ExecuteAsync(
                "EXEC [C358413_imguru].[SP_Insert_CAR_Above_Risk_Desc_Addon_Master] @p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9",
                new { p1 = qid, p2 = qqid, p3 = a.AddonId, p4 = false, p5 = false, p6 = 0m, p7 = 0m, p8 = 0m, p9 = a.AddonValue ?? "" }, tx);

        // ── Clauses ───────────────────────────────────────────────────────────
        await db.ExecuteAsync(
            "EXEC [C358413_imguru].[SP_Delete_CAR_Above_Risk_Clause_Master] @p1,@p2",
            new { p1 = qid, p2 = qqid }, tx);

        foreach (var c in model.Clauses.Where(x => x.Checked))
            await db.ExecuteAsync(
                "EXEC [C358413_imguru].[SP_Insert_CAR_Above_Risk_Clause_Master] @p1,@p2,@p3,@p4",
                new { p1 = qid, p2 = qqid, p3 = c.ClauseId, p4 = c.ClauseValue ?? "" }, tx);

        // ── Deductibles ───────────────────────────────────────────────────────
        try
        {
            await db.ExecuteAsync(
                "DELETE FROM [dbo].[EAR_Deductible_Data] WHERE Above_QuoteID=@qid AND Above_QuotationID=@qqid AND ModuleName='CAR'",
                new { qid, qqid }, tx);

            foreach (var ded in model.Deductibles.Where(x => !string.IsNullOrWhiteSpace(x)))
                await db.ExecuteAsync(@"
INSERT INTO [dbo].[EAR_Deductible_Data]
(Above_QuoteID, Above_QuotationID, Above_DeductibleID, Deductible, ModuleName, DeductibleValue)
VALUES (@qid, @qqid, 0, @ded, 'CAR', @value)",
                    new { qid, qqid, ded, value = model.DeductibleValues.GetValueOrDefault(ded) }, tx);
        }
        catch { }

        // ── Special Conditions ────────────────────────────────────────────────
        await db.ExecuteAsync(
            "DELETE FROM [dbo].[EAR_Special_Conditions_Data] WHERE Above_QuoteID=@qid AND Above_QuotationID=@qqid AND ModuleName='CAR'",
            new { qid, qqid }, tx);
        foreach (var sc in model.SpecialConditions.Where(x => !string.IsNullOrWhiteSpace(x)))
            await db.ExecuteAsync(
                "INSERT INTO [dbo].[EAR_Special_Conditions_Data](Above_QuoteID,Above_QuotationID,ModuleName,Special_Conditions) VALUES(@qid,@qqid,'CAR',@sc)",
                new { qid, qqid, sc }, tx);

        // ── Exclusions ────────────────────────────────────────────────────────
        await db.ExecuteAsync(
            "DELETE FROM [dbo].[Common_Exclusions_Data] WHERE QuoteID=@qid AND QuotationID=@qqid AND ModuleName='CAR'",
            new { qid, qqid }, tx);
        foreach (var ex in model.Exclusions.Where(x => !string.IsNullOrWhiteSpace(x)))
            await db.ExecuteAsync(
                "INSERT INTO [dbo].[Common_Exclusions_Data](QuoteID,QuotationID,ModuleName,Exclusions) VALUES(@qid,@qqid,'CAR',@ex)",
                new { qid, qqid, ex }, tx);
    }

    // =========================================================================
    //  Private – ExecuteAndGetIdAsync
    // =========================================================================
    private static async Task<long> ExecuteAndGetIdAsync(
        SqlConnection db, SqlTransaction tx, string execSql, object parameters,
        IEnumerable<string> idCols, CancellationToken ct)
    {
        var sql =
            "DECLARE @__rv BIGINT;" + Environment.NewLine +
            execSql.Trim().TrimEnd(';').Replace("EXEC [", "EXEC @__rv = [") + ";" + Environment.NewLine +
            "SELECT CAST(@__rv AS BIGINT) AS __ReturnValue;";

        long fromNamed = 0, fromFirstColumn = 0, fromReturn = 0;
        using var grid = await db.QueryMultipleAsync(
            new CommandDefinition(sql, parameters, transaction: tx, cancellationToken: ct));

        while (!grid.IsConsumed)
        {
            foreach (var row in await grid.ReadAsync<dynamic>())
            {
                var d = (IDictionary<string, object>)row;
                if (d.TryGetValue("__ReturnValue", out var rv))
                { fromReturn = ToLong(rv); continue; }

                foreach (var col in idCols)
                {
                    var key = d.Keys.FirstOrDefault(k => string.Equals(k, col, StringComparison.OrdinalIgnoreCase));
                    if (key != null && fromNamed <= 0) fromNamed = ToLong(d[key]);
                }
                if (fromFirstColumn <= 0 && d.Count > 0)
                    fromFirstColumn = ToLong(d.Values.First());
            }
        }

        return fromNamed > 0 ? fromNamed : fromReturn > 0 ? fromReturn : fromFirstColumn;
    }

    private static long ToLong(object? v)
        => v == null || v == DBNull.Value ? 0
         : long.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out var n) ? n : 0;

    private static decimal D(decimal? v)
    {
        if (v == null) return 0m;
        const decimal max = 999_999_999_999.999999m;
        if (v > max) return max;
        if (v < -max) return -max;
        return Math.Round(v.Value, 6, MidpointRounding.AwayFromZero);
    }
    private static decimal D(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0m : D((decimal)v);
    private static decimal D(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0m : D((decimal)v);
    private static decimal D(object? v)
    {
        if (v == null || v == DBNull.Value) return 0m;
        if (v is decimal dv) return D(dv);
        if (v is double dbl) return D(dbl);
        if (v is float flt) return D(flt);
        return decimal.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture),
            NumberStyles.Any, CultureInfo.InvariantCulture, out var p) ? D(p) : 0m;
    }
    private static int I(object? v)
    {
        if (v == null || v == DBNull.Value) return 0;
        if (v is int i) return i;
        if (v is decimal d) return (int)Math.Round(d, MidpointRounding.AwayFromZero);
        return int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out var n) ? n : 0;
    }

    // =========================================================================
    //  Private – UniqueNumber generator
    // =========================================================================
    private static async Task<string> GenerateUniqueQuoteNumberAsync(
        SqlConnection db, SqlTransaction tx, string companyCode, string entityName, CancellationToken ct)
    {
        companyCode = (companyCode ?? string.Empty).Trim();
        if (companyCode.Length > 35) companyCode = companyCode[..35];

        // Use entity name in place of the old hard-coded "RE" separator.
        // Strip spaces and special characters so the number stays URL/filename safe,
        // then cap at 20 chars to keep the full unique number at a reasonable length.
        var entityPart = new string(
            (entityName ?? string.Empty)
                .Trim()
                .Where(c => char.IsLetterOrDigit(c))
                .ToArray());
        if (entityPart.Length > 20) entityPart = entityPart[..20];
        // Final fallback: if the entity name was blank, keep the old "RE" token
        // so the format never produces an empty segment.
        if (string.IsNullOrEmpty(entityPart)) entityPart = "RE";

        for (var attempt = 0; attempt < 10000; attempt++)
        {
            var suffix = RandomNumberGenerator.GetInt32(0, 10000).ToString("D4", CultureInfo.InvariantCulture);
            var uniqueNumber = string.Concat(
                DateTime.Now.Year.ToString(CultureInfo.InvariantCulture), entityPart, companyCode, "CAR", suffix);

            var exists = await db.ExecuteScalarAsync<int?>(
                new CommandDefinition(
                    $"SELECT TOP 1 1 FROM {HeaderTable} WITH (UPDLOCK, HOLDLOCK) WHERE UniqueNumber = @un;",
                    new { un = uniqueNumber }, transaction: tx, cancellationToken: ct));

            if (!exists.HasValue) return uniqueNumber;
        }
        throw new InvalidOperationException("Unable to generate a unique CAR quote number after repeated attempts.");
    }

    // =========================================================================
    //  Private – location mapper helpers
    // =========================================================================
    private static List<CARDetailRowViewModel> DefaultDetailRows(CARLocationViewModel loc) => new()
    {
        new() { Sr = 1, Heading = "Contract Price",  Amount = loc.ContractPrice, Remarks = "" },
        new() { Sr = 2, Heading = "Issure Material", Amount = loc.IssueMaterial, Remarks = "" }
    };

    private static CARLocationViewModel MapLocationRow(IDictionary<string, object> r)
    {
        var loc = new CARLocationViewModel
        {
            LocationNo = GetInt(r, "CAR_LocationNo", 1),
            CompanyName = GetString(r, "CAR_CompanyName"),
            Occupancy = GetString(r, "CAR_Occupancy"),
            RiskCode = GetString(r, "CAR_RiskCode"),
            StateId = GetInt(r, "CAR_StateID"),
            StateName = GetString(r, "CAR_StateName"),
            DistrictId = GetInt(r, "CAR_DistrictID"),
            DistrictName = GetString(r, "CAR_DistrictName"),
            EQZone = GetString(r, "CAR_EQZone").Trim(),
            EqRate = GetDecimal(r, "CAR_EQRate"),
            LocationRate = GetDecimal(r, "CAR_LocationRate"),
            ProjectName = GetString(r, "CAR_ProjectName"),
            ContractPrice = GetDecimal(r, "CAR_ContractPrice"),
            IssueMaterial = GetDecimal(r, "CAR_IssueMaterial"),
            TotalSI = GetDecimal(r, "CAR_ProjectCost"),
            BasicPremium = GetDecimal(r, "CAR_BasicPremium"),
            StfiAmt = GetDecimal(r, "CAR_STFIPremium"),
            EqAmt = GetDecimal(r, "CAR_EQPremium"),
            TerrorismAmt = GetDecimal(r, "CAR_TerrorismPremium"),
            TotalPremium = GetDecimal(r, "CAR_TotalPremium"),
            GstAmt = GetDecimal(r, "CAR_GSTAmount"),
            FinalPremium = GetDecimal(r, "CAR_FinalPremium"),
            RateFMonth = GetDecimal(r, "CAR_RateFMonth"),
            Pc10Months = GetDecimal(r, "CAR_Pc10Months"),
            RateTenMonth = GetDecimal(r, "CAR_RateTenMonth"),
            Pc24Months = GetDecimal(r, "CAR_Pc24Months"),
            Discount = GetDecimal(r, "CAR_Discount"),
            StfiRate = GetDecimal(r, "CAR_StfiRate"),
            NatcatDiscount = GetDecimal(r, "CAR_NatCatDiscount"),
            NatcatDiscountAmt = GetDecimal(r, "CAR_NatCatDiscountAmt"),
            NatcatTotal = GetDecimal(r, "CAR_NatCatTotal"),
            AfterNatcat = GetDecimal(r, "CAR_AfterNatCat"),
            Escalation = GetDecimal(r, "CAR_Escalation"),
            EscalationAmt = GetDecimal(r, "CAR_EscalationAmt"),
            EscalationTotal = GetDecimal(r, "CAR_EscalationTotal"),
            LongTermDiscount = GetDecimal(r, "CAR_LongTermDiscount"),
            LongTermAmt = GetDecimal(r, "CAR_LongTermAmt"),
            InstallOption = GetString(r, "CAR_InstallOption", "no-installment"),
            NoOfInstallment = GetInt(r, "CAR_NoOfInst", 1),
            FirstInstallment = GetDecimal(r, "CAR_FirstInst"),
            OtherInstallment = GetDecimal(r, "CAR_OtherInst"),
        };
        loc.StfiChecked = GetBool(r, "CAR_StfiChecked", loc.StfiAmt != 0);
        loc.EqChecked = GetBool(r, "CAR_EqChecked", loc.EqAmt != 0);
        loc.Terrorism500 = GetBool(r, "CAR_Terrorism500", loc.TerrorismAmt != 0);
        loc.DetailRows = DefaultDetailRows(loc);
        return loc;
    }

    // =========================================================================
    //  Typed accessor helpers
    // =========================================================================
    private static object? GetValue(IDictionary<string, object> r, string name)
    {
        if (r.TryGetValue(name, out var x)) return x;
        var m = r.FirstOrDefault(kv => string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrEmpty(m.Key) ? null : m.Value;
    }

    private static string GetString(IDictionary<string, object> r, string name, string fb = "")
    { var v = GetValue(r, name); return v != null && v != DBNull.Value ? Convert.ToString(v) ?? fb : fb; }

    private static string FirstStr(IDictionary<string, object> r, params string[] names)
    { foreach (var n in names) { var v = GetString(r, n); if (!string.IsNullOrEmpty(v)) return v; } return ""; }

    private static long GetLong(IDictionary<string, object> r, string name, long fb = 0)
    { var v = GetValue(r, name); return v != null && v != DBNull.Value && long.TryParse(Convert.ToString(v), out var n) ? n : fb; }

    private static long FirstLong(IDictionary<string, object> r, params string[] names)
    { foreach (var n in names) { var v = GetLong(r, n); if (v > 0) return v; } return 0; }

    private static int GetInt(IDictionary<string, object> r, string name, int fb = 0)
        => int.TryParse(GetString(r, name), out var v) ? v : fb;

    private static decimal GetDecimal(IDictionary<string, object> r, string name, decimal fb = 0m)
        => decimal.TryParse(GetString(r, name), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : fb;

    private static bool GetBool(IDictionary<string, object> r, string name, bool fb)
    {
        var v = GetValue(r, name);
        if (v == null || v == DBNull.Value) return fb;
        return v is bool b ? b : Convert.ToString(v) is "1" or "True" or "true";
    }

    private static DateTime? GetDate(IDictionary<string, object>? r, string name)
    {
        if (r == null) return null;
        var v = GetValue(r, name);
        if (v == null || v == DBNull.Value) return null;
        if (v is DateTime dt) return dt;
        return DateTime.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var p) ? p : null;
    }
}