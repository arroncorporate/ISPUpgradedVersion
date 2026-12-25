using Dapper;
using IAR.MVC10.Models.Engineering;
using IAR.MVC10.Services.Engineering;
using IAR.MVC10.Repositories.Engineering;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using System.Data;
using System.Globalization;
using System.Security.Cryptography;

namespace IAR.MVC10.Repositories.Engineering;

public sealed class EngineeringAboveRiskRepository : IEngineeringAboveRiskRepository
{
    private readonly IConfiguration _configuration;

    public EngineeringAboveRiskRepository(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private SqlConnection Connection => new(
        _configuration.GetConnectionString("InsuranceDb")
        ?? _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("InsuranceDb/DefaultConnection is required."));

    public async Task<EngineeringAboveRiskViewModel?> LoadAsync(
        long quoteId, long quotationId, int productId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        IDictionary<string, object>? d = null;
        if (quoteId > 0 && quotationId > 0)
        {
            var row = await db.QueryFirstOrDefaultAsync<dynamic>(
     new CommandDefinition(
         "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Above_Risk_Desc_Detail_ByQouteID_QuotationID] @QuoteId,@QuotationId",
         new { QuoteId = quoteId, QuotationId = quotationId },
         commandType: CommandType.Text,
         cancellationToken: ct));
            if (row != null)
                d = (IDictionary<string, object>)row;
        }

        var selectedCompanyCodes = d == null ? string.Empty : GetString(d, "Ear_Co_Code");
        var listedEntityName = d == null ? string.Empty : GetString(d, "Ear_Listed_Entity");
        var model = new EngineeringAboveRiskViewModel
        {
            QuoteId = quoteId,
            QuotationId = quotationId,
            UniqueNumber = d == null ? string.Empty : GetString(d, "UniqueNumber"),
            ProductId = productId,
            EntityName = listedEntityName,
            SelectedCompanyCodes = selectedCompanyCodes
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
            InsuredName = d == null ? string.Empty : GetString(d, "Ear_NameofInsured"),
            Address = d == null ? string.Empty : GetString(d, "Ear_Address"),
            MobileNo = d == null ? string.Empty : GetString(d, "Ear_Mobile"),
            EmailId = d == null ? string.Empty : GetString(d, "Ear_EmailID"),
            ClientType = d == null ? "Corporate" : GetString(d, "Ear_ClientType", "Corporate"),
            ProjectDescription = d == null ? string.Empty : GetString(d, "ProjectDiscription_EAR"),
            OtherDetail = d == null ? string.Empty : GetString(d, "OtherDetail"),
            PolicyPeriod = d == null ? 12 : GetInt(d, "Ear_PolicyPeriod", 12),
            InsuranceCompanyId = d == null ? 0 : GetInt(d, "FK_InsuranceCompID"),
            PolicyStartDate = GetDate(d, "PolicyStartDate"),
            PolicyEndDate = GetDate(d, "PolicyEndDate"),
            ProjectStartDate = GetDate(d, "Ear_Policy_SDate"),
            ProjectEndDate = GetDate(d, "Ear_Policy_EDate")
        };

        if (string.IsNullOrWhiteSpace(model.UniqueNumber) && quoteId > 0)
        {
            model.UniqueNumber = await GetExistingUniqueNumberAsync(db, null, quoteId, ct);
        }

        if (!string.IsNullOrWhiteSpace(listedEntityName))
        {
            model.EntityId = await db.ExecuteScalarAsync<int?>(
                new CommandDefinition(
                    "SELECT TOP 1 ID FROM [C358413_imguru].[ListedEntityMaster] WHERE ListedEntity=@name",
                    new { name = listedEntityName },
                    cancellationToken: ct)) ?? 0;
        }

        // Populate Occupancies (risk descriptions) so the Razor view can render the select list.
        var occupancies = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Risk_Desc_Master] @p0",
                new { p0 = true },
                cancellationToken: ct));

        model.Occupancies = occupancies
            .Select(x => (IDictionary<string, object>)x)
            .Select(x => new SelectListItem
            {
                Value = GetString(x, "Ear_Descrition"),
                Text = GetString(x, "Ear_Descrition")
            })
            .Where(x => !string.IsNullOrWhiteSpace(x.Text))
            .OrderBy(x => x.Text)
            .ToList();

        // Also populate InsuranceCompanies (keeps parity with legacy ASPX FillInsuraceComapny)
        var companies = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[SP_Get_Insurance_Company_New]",
                cancellationToken: ct));

        model.InsuranceCompanies = companies
            .Select(x => new SelectListItem
            {
                Value = Convert.ToString(x.PK_CompanyID),
                Text = Convert.ToString(x.CompanyName)
            }).OrderBy(x => x.Text).ToList();

        // Master-driven controls retained from the legacy ASPX page.
        var addonRows = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[SP_Get_Ear_Engineering_Above_Addon_Master]",
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));
        model.Addons = addonRows.Select(x => new EarAddonViewModel
        {
            AddonId = GetLong((IDictionary<string, object>)x, "Ear_AboveAddonId"),
            AddonName = GetString((IDictionary<string, object>)x, "Ear_AddonName"),
            Checked = false,
            AddonValue = string.Empty
        }).ToList();

        // Load the saved add-on selections for this exact quote revision, not only the master list.
        if (quoteId > 0 && quotationId > 0)
        {
            var savedAddons = await db.QueryAsync<dynamic>(new CommandDefinition(
                "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Above_Risk_Addon_Detail_ByQouteID_QuotationID] @QuoteId,@QuotationId",
                new { QuoteId = quoteId, QuotationId = quotationId }, commandType: CommandType.Text, cancellationToken: ct));
            var addonById = savedAddons.Select(x => (IDictionary<string, object>)x).ToList();
            foreach (var addon in model.Addons)
            {
                var saved = addonById.FirstOrDefault(x => GetLong(x, "Ear_AboveAddonId", GetLong(x, "FK_Ear_AboveAddonId", GetLong(x, "FK_AboveAddonId", GetLong(x, "Ear_AddonID", GetLong(x, "FK_AddonID"))))) == addon.AddonId);
                if (saved != null)
                {
                    addon.Checked = true;
                    addon.AddonValue = GetString(saved, "Ear_Addon_Value", GetString(saved, "Ear_AddonValue", GetString(saved, "AddonValue")));
                }
            }
        }

        var clauseRows = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[SP_Get_Ear_Engineering_Above_Clauses_master]",
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));
        model.Clauses = clauseRows.Select(x => new EarClauseViewModel
        {
            ClauseId = GetLong((IDictionary<string, object>)x, "Ear_ClauseId"),
            ClauseName = GetString((IDictionary<string, object>)x, "Ear_ClauseName"),
            Checked = false,
            ClauseValue = string.Empty
        }).ToList();

        // Restore selected clauses and their saved values.
        if (quoteId > 0 && quotationId > 0)
        {
            var savedClauses = await db.QueryAsync<dynamic>(new CommandDefinition(
                "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Above_Risk_Clause_Detail_ByQouteID_QuotationID] @QuoteId,@QuotationId",
                new { QuoteId = quoteId, QuotationId = quotationId }, commandType: CommandType.Text, cancellationToken: ct));
            var clauseById = savedClauses.Select(x => (IDictionary<string, object>)x).ToList();
            foreach (var clause in model.Clauses)
            {
                var saved = clauseById.FirstOrDefault(x =>
                    GetLong(x, "Ear_ClauseId",
                    GetLong(x, "FK_ClauseId",
                    GetLong(x, "Ear_AboveClauseId",
                    GetLong(x, "FK_Ear_ClauseId",
                    GetLong(x, "ClauseId",
                    GetLong(x, "ClauseID",
                    GetLong(x, "Ear_ClauseID",
                    GetLong(x, "Ear_Above_ClauseID",
                    GetLong(x, "FK_Ear_Above_ClauseID"))))))))) == clause.ClauseId);
                if (saved != null)
                {
                    clause.Checked = true;
                    clause.ClauseValue = GetString(saved, "Ear_Clause_Value", GetString(saved, "Ear_ClauseValue", GetString(saved, "ClauseValue")));
                }
            }
        }

        if (quoteId > 0 && quotationId > 0)
        {
            model.SpecialConditions = (await db.QueryAsync<string>(new CommandDefinition(@"
SELECT Special_Conditions FROM [dbo].[EAR_Special_Conditions_Data]
WHERE Above_QuoteID=@QuoteId AND Above_QuotationID=@QuotationId AND ModuleName='EAR'
  AND Special_Conditions IS NOT NULL AND LTRIM(RTRIM(Special_Conditions))<>''", new { QuoteId = quoteId, QuotationId = quotationId }, cancellationToken: ct))).ToList();
            model.Exclusions = (await db.QueryAsync<string>(new CommandDefinition(@"
SELECT Exclusions FROM [dbo].[Common_Exclusions_Data]
WHERE QuoteID=@QuoteId AND QuotationID=@QuotationId AND ModuleName='EAR'
  AND Exclusions IS NOT NULL AND LTRIM(RTRIM(Exclusions))<>''", new { QuoteId = quoteId, QuotationId = quotationId }, cancellationToken: ct))).ToList();
        }
        model.Notes = GetString(d ?? new Dictionary<string, object>(), "Ear_Notes", GetString(d ?? new Dictionary<string, object>(), "Notes"));

        // Load the independent Coverage value for this exact quotation revision.
        // This does not change or interfere with the existing Add-on Covers logic.
        if (quoteId > 0 && quotationId > 0)
        {
            model.Coverage = await db.QueryFirstOrDefaultAsync<string>(
                new CommandDefinition(
                    @"SELECT EAR_Coverage
                      FROM [C358413_imguru].[Engineering_Above_Risk_Desc_Master]
                      WHERE FK_Above_QuoteID = @QuoteId
                        AND PK_Above_QuotationID = @QuotationId",
                    new { QuoteId = quoteId, QuotationId = quotationId },
                    cancellationToken: ct)) ?? string.Empty;
        }

        var deductibleRows = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                                //"SELECT ID, Deductibles, Deductibles_Values FROM [C358413_imguru].[dbo].[EAR_Above_Deductibles] ORDER BY ID",
                                "SELECT ID, Deductibles, Deductibles_Values FROM [dbo].[EAR_Above_Deductibles] ORDER BY ID",
                cancellationToken: ct));
        model.Deductibles = deductibleRows
            .Select(x => GetString((IDictionary<string, object>)x, "Deductibles"))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToList();

        // Edit mode: return only the deductibles that were selected when the quotation was saved.
        if (quoteId > 0 && quotationId > 0)
        {
            model.Deductibles = (await db.QueryAsync<string>(new CommandDefinition(@"
SELECT Deductible FROM [dbo].EAR_Deductible_Data
WHERE Above_QuoteID=@QuoteId AND Above_QuotationID=@QuotationId AND ModuleName='EAR'
  AND Deductible IS NOT NULL AND LTRIM(RTRIM(Deductible))<>''
ORDER BY Above_DeductibleID",
                new { QuoteId = quoteId, QuotationId = quotationId }, cancellationToken: ct))).ToList();
        }

        var locations = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                @"SELECT Ear_Location_Wise_ID, Ear_Location, Ear_Listed_Entity, Ear_Co_Code, Ear_Insured_Name, Ear_Occupancy,
                         Ear_State, Ear_City, Ear_Zone, Ear_EQ_Zone, Ear_EQ_Rate, Ear_Risk_Code,
                         Ear_Project_Description, Ear_Project_Cost,
                         Ear_1Month_Rate, Ear_10Month_Period, Ear_10Month_Rate,
                         Ear_12Month_Period, Ear_12Month_Rate, Ear_Discount,
                         Ear_STFI_Rate, Ear_STFI_Premium, Ear_EQ_Amt,
                         Ear_EAR_Premium_Amt, Ear_Total_Premium, Ear_STax_Amt,
                         Ear_Final_Premium, EAR_NatCatDiscount, EAR_NatCatDiscountAmount,
                         EAR_Premium_After_NatCatTotal, Escalation_Percentage,
                         Escalation_Amount, Ear_Terrorism_Premium, Long_term_discount,
                         Long_term_amount, Ear_NoofInst, Ear_FirstInst, Ear_OtherInst,
                         Installment_Type, Hypothecation
                  FROM [C358413_imguru].[Engineering_Insured_Details_Location_Wise]
                  WHERE Ear_QuoteId=@quoteId AND Ear_QuotationId=@quotationId
                  ORDER BY Ear_Location_Wise_ID",
                new { quoteId, quotationId },
                cancellationToken: ct));

        foreach (var item in locations)
        {
            var r = (IDictionary<string, object>)item;
            model.Locations.Add(new EARLocationViewModel
            {
                LocationNo = GetInt(r, "Ear_Location", GetInt(r, "Ear_Location_Wise_ID")),
                CompanyName = GetString(r, "Ear_Insured_Name"),
                Occupancy = GetString(r, "Ear_Occupancy"),
                RiskCode = GetString(r, "Ear_Risk_Code"),
                StateId = GetInt(r, "Ear_State"),
                DistrictId = GetInt(r, "Ear_City"),
                EQZone = GetString(r, "Ear_EQ_Zone", GetString(r, "Ear_Zone")),
                LocationRate = GetDecimal(r, "Ear_EQ_Rate"),
                ProjectName = GetString(r, "Ear_Project_Description"),
                TotalSI = GetDecimal(r, "Ear_Project_Cost"),
                RateFMonth = GetDecimal(r, "Ear_1Month_Rate"),
                Pc10Months = GetDecimal(r, "Ear_10Month_Period"),
                RateTenMonth = GetDecimal(r, "Ear_10Month_Rate"),
                Pc24Months = GetDecimal(r, "Ear_12Month_Period"),
                Rate24Month = GetDecimal(r, "Ear_12Month_Rate"),
                Discount = GetDecimal(r, "Ear_Discount"),
                StfiRate = GetDecimal(r, "Ear_STFI_Rate"),
                EqRate = GetDecimal(r, "Ear_EQ_Rate"),
                StfiChecked = GetDecimal(r, "Ear_STFI_Premium") != 0,
                EqChecked = GetDecimal(r, "Ear_EQ_Amt") != 0,
                StfiAmt = GetDecimal(r, "Ear_STFI_Premium"),
                EqAmt = GetDecimal(r, "Ear_EQ_Amt"),
                BasicPremium = GetDecimal(r, "Ear_EAR_Premium_Amt"),
                TotalPremium = GetDecimal(r, "Ear_Total_Premium"),
                GstAmt = GetDecimal(r, "Ear_STax_Amt"),
                FinalPremium = GetDecimal(r, "Ear_Final_Premium"),
                NatcatDiscount = GetDecimal(r, "EAR_NatCatDiscount"),
                NatcatDiscountAmt = GetDecimal(r, "EAR_NatCatDiscountAmount"),
                AfterNatcat = GetDecimal(r, "EAR_Premium_After_NatCatTotal"),
                Escalation = GetDecimal(r, "Escalation_Percentage"),
                EscalationAmt = GetDecimal(r, "Escalation_Amount"),
                TerrorismAmt = GetDecimal(r, "Ear_Terrorism_Premium"),
                LongTermDiscount = GetDecimal(r, "Long_term_discount"),
                LongTermAmt = GetDecimal(r, "Long_term_amount"),
                NoOfInstallment = GetInt(r, "Ear_NoofInst"),
                FirstInstallment = GetDecimal(r, "Ear_FirstInst"),
                OtherInstallment = GetDecimal(r, "Ear_OtherInst"),
                InstallOption = GetString(r, "Installment_Type", "no-installment")
            });
        }

        // Header "Project Name" and "Hypothecation" are stored on the location rows.
        foreach (var item in locations)
        {
            var r = (IDictionary<string, object>)item;
            if (string.IsNullOrWhiteSpace(model.Hypothecation))
                model.Hypothecation = GetString(r, "Hypothecation");
            if (string.IsNullOrWhiteSpace(model.ProjectName))
                model.ProjectName = GetString(r, "Ear_Project_Description");
        }

        // Older versions saved entity/company-code values on location rows rather than
        // consistently returning them from the header stored procedure. Use that data as a fallback.
        var firstLocationRow = locations.FirstOrDefault();
        if (firstLocationRow != null)
        {
            var first = (IDictionary<string, object>)firstLocationRow;
            if (string.IsNullOrWhiteSpace(model.EntityName))
                model.EntityName = GetString(first, "Ear_Listed_Entity");
            if (model.SelectedCompanyCodes.Count == 0)
                model.SelectedCompanyCodes = GetString(first, "Ear_Co_Code")
                    .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim()).Where(x => x.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        if (model.EntityId <= 0 && !string.IsNullOrWhiteSpace(model.EntityName))
        {
            model.EntityId = await db.ExecuteScalarAsync<int?>(new CommandDefinition(
                "SELECT TOP 1 ID FROM [C358413_imguru].[ListedEntityMaster] WHERE ListedEntity=@name",
                new { name = model.EntityName }, cancellationToken: ct)) ?? 0;
        }
        if (model.EntityId <= 0 && model.SelectedCompanyCodes.Count > 0)
        {
            model.EntityId = await db.ExecuteScalarAsync<int?>(new CommandDefinition(
                "SELECT TOP 1 ListedEntityId FROM [C358413_imguru].[EntityMigrationMaster] WHERE CoCode=@code",
                new { code = model.SelectedCompanyCodes[0] }, cancellationToken: ct)) ?? 0;
            if (model.EntityId > 0 && string.IsNullOrWhiteSpace(model.EntityName))
                model.EntityName = await db.ExecuteScalarAsync<string>(new CommandDefinition(
                    "SELECT TOP 1 ListedEntity FROM [C358413_imguru].[ListedEntityMaster] WHERE ID=@id",
                    new { id = model.EntityId }, cancellationToken: ct)) ?? string.Empty;
        }

        // Older EAR rows may not have Ear_Risk_Code populated. Resolve the display value
        // from the same risk-description master used by the location rate calculator.
        foreach (var location in model.Locations.Where(x => string.IsNullOrWhiteSpace(x.RiskCode) && !string.IsNullOrWhiteSpace(x.Occupancy)))
        {
            try
            {
                var risk = await db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
                    "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Risk_Desc_Master_AutoComplete] @p0",
                    new { p0 = location.Occupancy }, cancellationToken: ct));
                if (risk != null)
                {
                    var rd = (IDictionary<string, object>)risk;
                    var riskId = GetInt(rd, "PK_Risk_DescID");
                    if (riskId > 0)
                    {
                        var detail = await db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
                            "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Risk_Desc_Master_ByID] @p0, @p1",
                            new { p0 = riskId, p1 = true }, cancellationToken: ct));
                        if (detail != null) location.RiskCode = GetString((IDictionary<string, object>)detail, "Ear_RiskCode");
                    }
                }
            }
            catch { /* Risk code is display-only; keep loading the rest of the quotation. */ }
        }

        return model;
    }

    public async Task<IReadOnlyList<LookupItem>> GetEntitiesAsync(CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);
        var rows = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                @"SELECT ID, ListedEntity FROM [C358413_imguru].[ListedEntityMaster]
                  ORDER BY ListedEntity",
                cancellationToken: ct));
        return rows.Select(x => new LookupItem(
            Convert.ToString(x.ID) ?? "0",
            Convert.ToString(x.ListedEntity) ?? "")).ToList();
    }

    public async Task<IReadOnlyList<LookupItem>> GetCompanyCodesAsync(int entityId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);
        var rows = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                @"SELECT CoCode, EntityName
                  FROM [C358413_imguru].[EntityMigrationMaster]
                  WHERE ListedEntityId=@entityId
                  ORDER BY EntityName",
                new { entityId },
                cancellationToken: ct));
        return rows.Select(x => new LookupItem(
            Convert.ToString(x.CoCode) ?? "",
            $"{Convert.ToString(x.EntityName)} ({Convert.ToString(x.CoCode)})")).ToList();
    }

    public async Task<IReadOnlyList<LookupItem>> GetStatesAsync(
      CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        var rows = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[dbo].[SelectState]",
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        return rows
            .Select(x => new LookupItem(
                Convert.ToString(x.PK_StateID) ?? "0",
                Convert.ToString(x.Statename) ?? ""))
            .ToList();
    }

    public async Task<IReadOnlyList<LookupItem>> GetDistrictsAsync(
     int stateId,
     CancellationToken ct)
    {
        if (stateId <= 0)
            return Array.Empty<LookupItem>();

        await using var db = Connection;
        await db.OpenAsync(ct);

        var rows = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[sp_get_District_byStateId]",
                new
                {
                    FK_StateId = stateId
                },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        return rows
            .Select(x => new LookupItem(
                Convert.ToString(x.PK_DistrictId) ?? "0",
                Convert.ToString(x.DistrictName) ?? ""))
            .ToList();
    }
    public async Task<EARLocationRateResult> GetLocationRatesAsync(
        string occupancy, int stateId, int districtId, string? inceptionDate, int policyMonths, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        occupancy ??= string.Empty;
        policyMonths = Math.Clamp(policyMonths <= 0 ? 12 : policyMonths, 1, 200);

        decimal rateFMonth = 0m;
        decimal rateTenMonth = 0m;
        decimal rate24Month = 0m;
        string riskCode = string.Empty;
        IDictionary<string, object>? riskDetail = null;

        if (!string.IsNullOrWhiteSpace(occupancy))
        {
            var risk = await db.QueryFirstOrDefaultAsync<dynamic>(
                new CommandDefinition(
                    "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Risk_Desc_Master_AutoComplete] @p0",
                    new { p0 = occupancy },
                    cancellationToken: ct));

            if (risk != null)
            {
                var rd = (IDictionary<string, object>)risk;
                var riskId = GetInt(rd, "PK_Risk_DescID");
                if (riskId > 0)
                {
                    var detail = await db.QueryFirstOrDefaultAsync<dynamic>(
                        new CommandDefinition(
                            "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Risk_Desc_Master_ByID] @p0, @p1",
                            new { p0 = riskId, p1 = true },
                            cancellationToken: ct));

                    if (detail != null)
                    {
                        var dd = (IDictionary<string, object>)detail;
                        riskDetail = dd;
                        riskCode = GetString(dd, "Ear_RiskCode");
                        rateFMonth = GetDecimal(dd, "Ear_FirstM_Rate");
                        rateTenMonth = GetDecimal(dd, "Ear_TenM_Rate");
                        rate24Month = GetDecimal(dd, "Ear_TwelveM_Rate");
                    }
                }
            }
        }

        var pc10 = policyMonths > 12 ? 10m : policyMonths > 2 ? policyMonths - 2 : 0m;
        var pc24 = policyMonths > 12 ? policyMonths - 12 : 0m;
        if (policyMonths <= 12) rate24Month = 0m;

        string zone = string.Empty;
        decimal annualEqRate = 0m;
        if (stateId > 0 && districtId > 0)
        {
            var zoneRow = await db.QueryFirstOrDefaultAsync<dynamic>(
                new CommandDefinition(
                    "EXEC [C358413_imguru].[sp_get_fireZone] @p0, @p1, @p2",
                    new { p0 = 1, p1 = stateId, p2 = districtId },
                    cancellationToken: ct));

            if (zoneRow != null)
                zone = Convert.ToString(((IDictionary<string, object>)zoneRow)["fire_zoneName"]) ?? string.Empty;
        }

        DateTime inception;
        if (!DateTime.TryParse(inceptionDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out inception))
            inception = DateTime.Today;

        var earthquakeRows = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[SP_Get_Ear_Engineering_EarthQuakeRate_Master]",
                cancellationToken: ct));

        var applicable = earthquakeRows
            .Where(x =>
            {
                var d = ((IDictionary<string, object>)x);
                DateTime dt;
                return DateTime.TryParse(Convert.ToString(d["Ear_ApplicableDate"]), out dt) && dt <= inception;
            })
            .OrderByDescending(x => Convert.ToDateTime(((IDictionary<string, object>)x)["Ear_ApplicableDate"]))
            .FirstOrDefault();

        if (applicable != null)
        {
            var er = (IDictionary<string, object>)applicable;
            annualEqRate = zone.Trim().ToUpperInvariant() switch
            {
                "I" => GetDecimal(er, "Ear_Zone1Rate"),
                "II" => GetDecimal(er, "Ear_Zone2Rate"),
                "III" => GetDecimal(er, "Ear_Zone3Rate"),
                "IV" => GetDecimal(er, "Ear_Zone4Rate"),
                _ => 0m
            };
        }

        var periodEqRate = policyMonths > 0 ? (annualEqRate / 12m) * policyMonths : annualEqRate;

        // STFI (aspx GetServiceTax + PolicyPeriodEvent): annual rate by start date, then annual / 12 x Project Period, n3
        var annualStfiRate = await GetStfiAnnualRateAsync(db, riskDetail, inception, ct);
        var periodStfiRate = policyMonths > 0 ? (annualStfiRate / 12m) * policyMonths : annualStfiRate;

        return new EARLocationRateResult
        {
            Occupancy = occupancy,
            RiskCode = riskCode,
            Zone = zone,
            EqAnnualRate = Math.Round(annualEqRate, 2),
            EqRate = Math.Round(periodEqRate, 3),
            RateFMonth = Math.Round(rateFMonth, 3),
            Pc10Months = pc10,
            RateTenMonth = Math.Round(rateTenMonth, 3),
            Pc24Months = pc24,
            Rate24Month = Math.Round(rate24Month, 3),
            StfiAnnualRate = Math.Round(annualStfiRate, 6),
            StfiRate = Math.Round(periodStfiRate, 3)
        };
    }

    // The legacy page reads the STFI rate through cs.GetSTFIRate("EAR", startDate). The common class is not part of this
    // project, so the same master value is resolved here: (1) an STFI rate column on the risk row, (2) the STFI rate
    // master table (newest row applicable on/before the start date), (3) appsettings "Engineering:StfiAnnualRate".
    private async Task<decimal> GetStfiAnnualRateAsync(
        SqlConnection db, IDictionary<string, object>? riskDetail, DateTime inception, CancellationToken ct)
    {
        try
        {
            if (riskDetail != null)
            {
                foreach (var kv in riskDetail)
                {
                    var k = kv.Key.ToLowerInvariant();
                    if (k.Contains("stfi") && k.Contains("rate") && kv.Value != null && kv.Value != DBNull.Value
                        && decimal.TryParse(Convert.ToString(kv.Value, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out var v)
                        && v > 0m)
                        return v;
                }
            }

            var cols = (await db.QueryAsync<dynamic>(new CommandDefinition(
                @"SELECT TABLE_SCHEMA AS S, TABLE_NAME AS T, COLUMN_NAME AS C
                  FROM INFORMATION_SCHEMA.COLUMNS
                  WHERE COLUMN_NAME LIKE '%stfi%rate%'
                    AND TABLE_NAME NOT LIKE '%Quotation%' AND TABLE_NAME NOT LIKE '%Location%'
                    AND TABLE_NAME NOT LIKE 'IAR%' AND TABLE_NAME NOT LIKE 'PEEI%' AND TABLE_NAME NOT LIKE 'EEI%'
                  ORDER BY CASE WHEN TABLE_NAME LIKE '%Ear%' OR TABLE_NAME LIKE '%Engineering%' THEN 0
                                WHEN TABLE_NAME LIKE '%Stfi%' THEN 1 ELSE 2 END, TABLE_NAME",
                cancellationToken: ct))).ToList();

            foreach (var c in cols)
            {
                string schema = Convert.ToString(c.S) ?? "dbo", table = Convert.ToString(c.T) ?? "", col = Convert.ToString(c.C) ?? "";
                if (table.Length == 0 || col.Length == 0) continue;

                var dateCol = await db.QueryFirstOrDefaultAsync<string>(new CommandDefinition(
                    @"SELECT TOP 1 COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS
                      WHERE TABLE_SCHEMA = @s AND TABLE_NAME = @t AND DATA_TYPE LIKE '%date%'
                      ORDER BY CASE WHEN COLUMN_NAME LIKE '%Applicable%' THEN 0 ELSE 1 END",
                    new { s = schema, t = table }, cancellationToken: ct));

                var sql = dateCol == null
                    ? $"SELECT TOP 1 [{col}] FROM [{schema}].[{table}] WHERE ISNULL([{col}],0) <> 0 ORDER BY 1 DESC"
                    : $"SELECT TOP 1 [{col}] FROM [{schema}].[{table}] WHERE ISNULL([{col}],0) <> 0 AND [{dateCol}] <= @d ORDER BY [{dateCol}] DESC";
                var rate = await db.QueryFirstOrDefaultAsync<decimal?>(new CommandDefinition(sql, new { d = inception }, cancellationToken: ct));
                if (rate.HasValue && rate.Value > 0m) return rate.Value;
            }
        }
        catch { /* fall through to configuration */ }

        return decimal.TryParse(_configuration["Engineering:StfiAnnualRate"], NumberStyles.Any, CultureInfo.InvariantCulture, out var cfg) ? cfg : 0m;
    }

    // Legacy stored procedures hand back the new id either as a result-set column or as the
    // procedure RETURN value (IARRepository reads the RETURN value). Support both so the
    // generated QuoteId / QuotationId are always captured.
    private static async Task<long> ExecuteAndGetIdAsync(
        SqlConnection db, System.Data.Common.DbTransaction tx, string execSql, object parameters,
        string[] idColumns, CancellationToken ct)
    {
        var sql = "DECLARE @__rv BIGINT;" + Environment.NewLine +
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
                {
                    fromReturn = ToLong(rv);
                    continue;
                }

                foreach (var col in idColumns)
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

    // Every EAR/Engineering table that has a UniqueNumber column plus a quote-id column.
    // The first metadata match is not always the table that holds the generated Quote No,
    // so all candidates are checked (same approach as the list page and Generate Slip).
    private static async Task<List<(string Table, string QuoteColumn, string Value)>> GetUniqueNumberSourcesAsync(
        SqlConnection db,
        System.Data.Common.DbTransaction? tx,
        long quoteId,
        CancellationToken ct,
        bool includeBlank = false)
    {
        var found = new List<(string Table, string QuoteColumn, string Value)>();
        if (quoteId <= 0) return found;

        const string metadataSql = @"
SELECT QUOTENAME(s.name) + '.' + QUOTENAME(t.name) AS TableName,
       QUOTENAME(qc.name) AS QuoteColumn
FROM sys.tables t
INNER JOIN sys.schemas s ON s.schema_id = t.schema_id
INNER JOIN sys.columns uc ON uc.object_id = t.object_id AND LOWER(uc.name) = 'uniquenumber'
INNER JOIN sys.columns qc ON qc.object_id = t.object_id
WHERE (t.name LIKE '%Ear%' OR t.name LIKE '%Engineering%')
  AND qc.name IN ('PK_Above_QuoteID','PK_Above_QuoteId','PK_QuoteID','PK_QuoteId','QuoteID','QuoteId')
ORDER BY CASE
    WHEN t.name LIKE '%Above%Risk%' THEN 0
    WHEN t.name LIKE '%Header%' THEN 1
    ELSE 2
END, t.name;";

        var candidates = (await db.QueryAsync<dynamic>(
            new CommandDefinition(metadataSql, transaction: tx, cancellationToken: ct))).ToList();

        foreach (var candidate in candidates)
        {
            var md = (IDictionary<string, object>)candidate;
            var tableName = md.TryGetValue("TableName", out var t) ? Convert.ToString(t) ?? string.Empty : string.Empty;
            var quoteColumn = md.TryGetValue("QuoteColumn", out var c) ? Convert.ToString(c) ?? string.Empty : string.Empty;
            if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(quoteColumn)) continue;

            if (includeBlank)
            {
                // Tables that have a row for this quote but a blank UniqueNumber (used to back-fill a new number)
                var blankCount = await db.ExecuteScalarAsync<int>(new CommandDefinition(
                    $"SELECT COUNT(1) FROM {tableName} WHERE {quoteColumn} = @QuoteId AND NULLIF(LTRIM(RTRIM(CAST(UniqueNumber AS nvarchar(100)))), '') IS NULL;",
                    new { QuoteId = quoteId }, transaction: tx, cancellationToken: ct));
                if (blankCount > 0) found.Add((tableName, quoteColumn, string.Empty));
                continue;
            }

            var sql = $"SELECT TOP (1) CAST(UniqueNumber AS nvarchar(100)) FROM {tableName} WHERE {quoteColumn} = @QuoteId AND NULLIF(LTRIM(RTRIM(CAST(UniqueNumber AS nvarchar(100)))), '') IS NOT NULL;";
            var value = await db.ExecuteScalarAsync<string?>(
                new CommandDefinition(sql, new { QuoteId = quoteId }, transaction: tx, cancellationToken: ct));

            // Only accept a generated EAR Quote No (e.g. 2026REIN31EAR4761), never a date/other value.
            if (!string.IsNullOrWhiteSpace(value)
                && value.Contains("RE", StringComparison.OrdinalIgnoreCase)
                && value.Contains("EAR", StringComparison.OrdinalIgnoreCase)
                && value.Trim().Length >= 10)
            {
                found.Add((tableName, quoteColumn, value.Trim()));
            }
        }

        return found;
    }

    private static async Task<string> GetExistingUniqueNumberAsync(
        SqlConnection db,
        System.Data.Common.DbTransaction? tx,
        long quoteId,
        CancellationToken ct)
    {
        var sources = await GetUniqueNumberSourcesAsync(db, tx, quoteId, ct);
        return sources.Count > 0 ? sources[0].Value : string.Empty;
    }

    private static async Task<string> GenerateUniqueQuoteNumberAsync(
        SqlConnection db,
        System.Data.Common.DbTransaction tx,
        string companyCode,
        CancellationToken ct)
    {
        companyCode = (companyCode ?? string.Empty).Trim();
        if (companyCode.Length > 35)
            companyCode = companyCode.Substring(0, 35);

        // Keep the same CGL-style pattern: Year + RE + CompanyCode + EAR + 4 digits.
        // The number is generated only for a new EAR quotation.
        for (var attempt = 0; attempt < 10000; attempt++)
        {
            var suffix = RandomNumberGenerator.GetInt32(0, 10000)
                .ToString("D4", CultureInfo.InvariantCulture);

            var uniqueNumber = string.Concat(
                DateTime.Now.Year.ToString(CultureInfo.InvariantCulture),
                "RE",
                companyCode,
                "EAR",
                suffix);

            // Resolve the EAR header table from the column that was added for this feature.
            // This avoids hard-coding a possibly different header-table name between databases.
            const string tableSql = @"
SELECT TOP (1)
       QUOTENAME(s.name) + '.' + QUOTENAME(t.name)
FROM sys.tables t
INNER JOIN sys.schemas s ON s.schema_id = t.schema_id
INNER JOIN sys.columns c ON c.object_id = t.object_id
WHERE c.name = 'UniqueNumber'
  AND (t.name LIKE '%Ear%' OR t.name LIKE '%Engineering%')
ORDER BY CASE
    WHEN t.name LIKE '%Above%Risk%' THEN 0
    WHEN t.name LIKE '%Header%' THEN 1
    ELSE 2
END, t.name;";

            var tableName = await db.ExecuteScalarAsync<string?>(
                new CommandDefinition(tableSql, transaction: tx, cancellationToken: ct));

            if (string.IsNullOrWhiteSpace(tableName))
                throw new InvalidOperationException(
                    "No EAR header table containing the UniqueNumber column was found.");

            var sql = $"SELECT TOP (1) 1 FROM {tableName} WITH (UPDLOCK, HOLDLOCK) WHERE UniqueNumber = @UniqueNumber;";

            var exists = await db.ExecuteScalarAsync<int?>(
                new CommandDefinition(
                    sql,
                    new { UniqueNumber = uniqueNumber },
                    transaction: tx,
                    cancellationToken: ct));

            if (!exists.HasValue)
                return uniqueNumber;
        }

        throw new InvalidOperationException(
            "Unable to generate an unused EAR UniqueNumber after repeated attempts.");
    }

    public async Task<SaveResult> SaveAsync(EngineeringAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);
        using var tx = db.BeginTransaction();
        try
        {
            // 1) Header insert / update
            if (model.QuoteId <= 0)
            {
                var companyCode = model.SelectedCompanyCodes?.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
                    ?? model.EntityId.ToString(CultureInfo.InvariantCulture);

                model.UniqueNumber = await GenerateUniqueQuoteNumberAsync(
                    db,
                    tx,
                    companyCode,
                    ct);

                // call header insert SP. UniqueNumber is the new final parameter added to the SP.
                var headerSql = @"EXEC [C358413_imguru].[SP_Insert_Ear_Engineering_Above_Risk_Desc_Header_Master] 
@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12,@p13,@p14,@p15,@p16,@p17,@p18,@p19,@p20,@p21,@p22";

                var headerParams = new
                {
                    p1 = DateTime.UtcNow,
                    p2 = loginId,
                    p3 = model.ProjectDescription ?? string.Empty,
                    p4 = model.EntityName ?? string.Empty,
                    p5 = model.InsuredName ?? string.Empty,
                    p6 = model.Address ?? string.Empty,
                    p7 = (DateTime?)model.ProjectStartDate ?? (DateTime?)null,
                    p8 = model.Intermediate ?? string.Empty,
                    p9 = string.Empty,
                    p10 = true,
                    p11 = "tEST",
                    p12 = true,
                    p13 = model.ClientType ?? "Corporate",
                    p14 = model.MobileNo ?? string.Empty,
                    p15 = model.EmailId ?? string.Empty,
                    p16 = 0L,
                    p17 = 0L,
                    p18 = 1,
                    p19 = model.ProductId,
                    p20 = model.OtherDetail ?? string.Empty,
                    p21 = locationId,
                    p22 = model.UniqueNumber
                };

                var newQuoteId = await ExecuteAndGetIdAsync(
                    db, tx, headerSql, headerParams, new[] { "PK_QuoteID", "PK_QuoteId", "QuoteID", "QuoteId" }, ct);
                if (newQuoteId > 0)
                    model.QuoteId = newQuoteId;
            }
            else
            {
                // UPDATE: keep the Quote No already stored for this quote. A new one is generated
                // only when the stored Quote No is blank.
                var uniqueSources = await GetUniqueNumberSourcesAsync(db, tx, model.QuoteId, ct);
                var storedUniqueNumber = uniqueSources.Count > 0 ? uniqueSources[0].Value : string.Empty;

                var generatedOnUpdate = false;
                if (!string.IsNullOrWhiteSpace(storedUniqueNumber))
                    model.UniqueNumber = storedUniqueNumber;      // DB value always wins
                else if (!string.IsNullOrWhiteSpace(model.UniqueNumber))
                    model.UniqueNumber = model.UniqueNumber.Trim(); // value loaded by the page
                else
                {
                    // Quote No is blank (older quotation): generate it now, once.
                    var updCompanyCode = model.SelectedCompanyCodes?.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
                        ?? model.EntityId.ToString(CultureInfo.InvariantCulture);
                    model.UniqueNumber = await GenerateUniqueQuoteNumberAsync(db, tx, updCompanyCode, ct);
                    generatedOnUpdate = true;
                }

                // update header, keeping the Quote No generated at first save
                var updSql = @"EXEC [C358413_imguru].[SP_Update_Ear_Engineering_Above_Risk_Desc_Header_Master] 
@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12,@p13,@p14,@p15,@p16,@p17,@p18,@p19,@p20,@p21";

                var updParams = new
                {
                    p1 = model.QuoteId,
                    p2 = loginId,
                    p3 = model.ProjectDescription ?? string.Empty,
                    p4 = model.EntityName ?? string.Empty,
                    p5 = model.InsuredName ?? string.Empty,
                    p6 = model.Address ?? string.Empty,
                    p7 = (DateTime?)model.ProjectStartDate ?? (DateTime?)null,
                    p8 = model.Intermediate ?? string.Empty,
                    p9 = string.Empty,
                    p10 = true,
                    p11 = "",
                    p12 = true,
                    p13 = model.ClientType ?? "Corporate",
                    p14 = model.MobileNo ?? string.Empty,
                    p15 = model.EmailId ?? string.Empty,
                    p16 = 0L,
                    p17 = 0L,
                    p18 = 0L,
                    p19 = model.ProductId,
                    p20 = model.OtherDetail ?? string.Empty,
                    p21 = model.UniqueNumber ?? string.Empty
                };

                await db.ExecuteAsync(updSql, updParams, tx);

                // The legacy update SP may blank UniqueNumber. Put the original Quote No back
                // in every table that held it before the update (never generates a new one).
                foreach (var src in uniqueSources)
                {
                    await db.ExecuteAsync(
                        $"UPDATE {src.Table} SET UniqueNumber = @UniqueNumber WHERE {src.QuoteColumn} = @QuoteId AND (UniqueNumber IS NULL OR LTRIM(RTRIM(CAST(UniqueNumber AS nvarchar(100)))) = '');",
                        new { UniqueNumber = storedUniqueNumber, QuoteId = model.QuoteId }, tx);
                }

                // Newly generated Quote No: save it wherever this quote still has a blank UniqueNumber.
                if (generatedOnUpdate)
                {
                    var blankSources = await GetUniqueNumberSourcesAsync(db, tx, model.QuoteId, ct, includeBlank: true);
                    foreach (var src in blankSources)
                    {
                        await db.ExecuteAsync(
                            $"UPDATE {src.Table} SET UniqueNumber = @UniqueNumber WHERE {src.QuoteColumn} = @QuoteId AND (UniqueNumber IS NULL OR LTRIM(RTRIM(CAST(UniqueNumber AS nvarchar(100)))) = '');",
                            new { UniqueNumber = model.UniqueNumber, QuoteId = model.QuoteId }, tx);
                    }
                }
            }

            //            // 2) Insert main quotation using SP_Insert_Ear_Engineering_Above_Risk_Desc_Master
            //            var mainSql = @"EXEC [C358413_imguru].[SP_Insert_Ear_Engineering_Above_Risk_Desc_Master] 
            //@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12,@p13,@p14,@p15,@p16,@p17,@p18,@p19,@p20,@p21,@p22,@p23,@p24,@p25,@p26,@p27,@p28,@p29,@p30,@p31,@p32,@p33,@p34,@p35,@p36,@p37,@p38,@p39,@p40,@p41,@p42,@p43,@p44,@p45,@p46,@p47,@p48,@p49,@p50,@p51,@p52,@p53,@p54,@p55";

            //            var mainParams = new Dictionary<string, object>
            //            {
            //                ["p1"] = DateTime.UtcNow,
            //                ["p2"] = model.QuoteId,
            //                ["p3"] = (object?)model.PolicyStartDate ?? DBNull.Value,
            //                ["p4"] = model.PolicyPeriod.ToString(),
            //                ["p5"] = model.PolicyPeriod.ToString(),
            //                ["p6"] = (object?)model.PolicyEndDate ?? DBNull.Value,
            //                ["p7"] = model.InsuranceCompanyId,
            //                ["p8"] = null,
            //                ["p9"] = model.ProjectDescription ?? string.Empty,
            //                ["p10"] = model.ProjectDescription ?? string.Empty,
            //                ["p11"] = model.TotalSumInsured,
            //                ["p12"] = 0m,
            //                ["p13"] = model.TotalSumInsured,
            //                ["p14"] = model.OtherDetail ?? string.Empty,
            //                ["p15"] = 0m,
            //                ["p16"] = 0m,
            //                ["p17"] = 0m,
            //                ["p18"] = 0m,
            //                ["p19"] = 0m,
            //                ["p20"] = 0m,
            //                ["p21"] = model.Locations.Sum(x => x.Discount),
            //                ["p22"] = 0m,
            //                ["p23"] = 0m,
            //                ["p24"] = model.BasicPremium,
            //                ["p25"] = 0m,
            //                ["p26"] = model.STFIPremium,
            //                ["p27"] = 0m,
            //                ["p28"] = model.EQPremium,
            //                ["p29"] = model.TerrorismPremium,
            //                ["p30"] = model.PremiumBeforeGST,
            //                ["p31"] = model.GstAmount,
            //                ["p32"] = model.FinalPremium,
            //                ["p33"] = 0m,
            //                ["p34"] = 0m,
            //                ["p35"] = 0m,
            //                ["p36"] = true,
            //                ["p37"] = false,
            //                ["p38"] = null,
            //                ["p39"] = locationId,
            //                ["p40"] = string.Empty,
            //                ["p41"] = model.ProjectDescription ?? string.Empty,
            //                ["p42"] = string.Empty,
            //                ["p43"] = model.Locations.Sum(x => x.NatcatDiscount),
            //                ["p44"] = model.Locations.Sum(x => x.NatcatDiscountAmt),
            //                ["p45"] = model.Locations.Sum(x => x.AfterNatcat),
            //                ["p46"] = (object?)model.PolicyStartDate ?? null,
            //                ["p47"] = (object?)model.PolicyEndDate ?? null,
            //                ["p48"] = model.Locations.Sum(x => x.Escalation),
            //                ["p49"] = model.Locations.Sum(x => x.EscalationAmt),
            //                ["p50"] = model.Locations.Sum(x => x.LongTermDiscount),
            //                ["p51"] = model.Locations.Sum(x => x.LongTermAmt),
            //                ["p52"] = model.Notes ?? string.Empty,
            //                // fill remaining placeholders with defaults
            //                ["p53"] = 0m,
            //                ["p54"] = 0m,
            //                ["p55"] = 0m
            //            };



            var mainSql = @"
EXEC [C358413_imguru].[SP_Insert_Ear_Engineering_Above_Risk_Desc_Master]
@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,
@p11,@p12,@p13,@p14,@p15,@p16,@p17,@p18,@p19,@p20,
@p21,@p22,@p23,@p24,@p25,@p26,@p27,@p28,@p29,@p30,
@p31,@p32,@p33,@p34,@p35,@p36,@p37,@p38,@p39,@p40,
@p41,@p42,@p43,@p44,@p45,@p46,@p47,@p48,@p49,@p50,
@p51,@p52,@p53,@p54,@p55,@p56,@p57,@p58,@p59,@p60,
@p61,@p62,@p63,@p64,@p65,@p66,@p67,@p68,@p69,@p70";

            var mainParams = new
            {
                p1 = DateTime.UtcNow,
                p2 = model.QuoteId,
                //p3 = model.PolicyStartDate,
                //p4 = model.PolicyPeriod.ToString(),
                //p5 = model.PolicyPeriod.ToString(),
                //p6 = model.PolicyEndDate, hz

                p3 = model.ProjectStartDate,
                p4 = model.PolicyPeriod.ToString(),
                p5 = model.PolicyPeriod.ToString(),
                p6 = model.ProjectEndDate,

                p7 = model.InsuranceCompanyId,

                // 8
                p8 = model.ProjectDescription ?? string.Empty,

                // 9
                p9 = model.ProjectDescription ?? string.Empty,

                // 10
                p10 = string.Empty,

                // 11-14
                p11 = model.TotalSumInsured,
                p12 = 0m,
                p13 = model.TotalSumInsured,
                p14 = string.Empty,

                // 15-20
                p15 = 0m,
                p16 = 0m,
                p17 = 0m,
                p18 = 0m,
                p19 = 0m,
                p20 = 0m,

                // 21-27
                p21 = model.Locations?.Sum(x => x.Discount) ?? 0m,
                p22 = 0m,
                p23 = 0m,
                p24 = model.BasicPremium,
                p25 = 0m,
                p26 = 0m,
                p27 = model.STFIPremium,

                // 28-31 EQ Zone 1
                p28 = model.Locations?.FirstOrDefault()?.EQZone ?? string.Empty,
                p29 = model.Locations?.FirstOrDefault()?.EqRate ?? 0m,
                p30 = model.Locations?.FirstOrDefault()?.EqRate ?? 0m,
                p31 = model.Locations?.FirstOrDefault()?.EqAmt ?? 0m,

                // 32-35 EQ Zone 2
                p32 = string.Empty,
                p33 = 0m,
                p34 = 0m,
                p35 = 0m,

                // 36-39 EQ Zone 3
                p36 = string.Empty,
                p37 = 0m,
                p38 = 0m,
                p39 = 0m,

                // 40-43 EQ Zone 4
                p40 = string.Empty,
                p41 = 0m,
                p42 = 0m,
                p43 = 0m,

                // 44-49
                p44 = 0m,
                p45 = model.TerrorismPremium,
                p46 = model.PremiumBeforeGST,
                p47 = 18m,
                p48 = model.GstAmount,
                p49 = model.FinalPremium,

                // 50-52
                p50 = 0m,
                p51 = 0m,
                p52 = 0m,

                // 53-55
                p53 = true,
                p54 = false,
                p55 = (DateTime?)null,

                // 56-59
                p56 = locationId,
                p57 = string.Empty,
                p58 = model.ProjectDescription ?? string.Empty,
                p59 = string.Empty,

                // 60-62
                p60 = model.Locations?.Sum(x => x.NatcatDiscount) ?? 0m,
                p61 = model.Locations?.Sum(x => x.NatcatDiscountAmt) ?? 0m,
                p62 = model.Locations?.Sum(x => x.AfterNatcat) ?? 0m,

                // 63-64
                p63 = model.PolicyStartDate,
                p64 = model.PolicyEndDate,

                // 65-68
                p65 = model.Locations?.Sum(x => x.Escalation) ?? 0m,
                p66 = model.Locations?.Sum(x => x.EscalationAmt) ?? 0m,
                p67 = model.Locations?.Sum(x => x.LongTermDiscount) ?? 0m,
                p68 = model.Locations?.Sum(x => x.LongTermAmt) ?? 0m,

                // 69
                p69 = model.Notes ?? string.Empty,

                // 70 - Separate Coverage
                p70 = model.Coverage ?? string.Empty
            };

            var newQuotationId = await ExecuteAndGetIdAsync(
                db, tx, mainSql, mainParams,
                new[] { "PK_Above_QuotationID", "PK_QuotationID", "QuotationID", "QuotationId", "Ear_QuotationId" }, ct);
            if (newQuotationId > 0)
                model.QuotationId = newQuotationId;

            // Never report success without ids - Generate Slip (and the page reload) depend on them.
            if (model.QuoteId <= 0 || model.QuotationId <= 0)
                throw new InvalidOperationException(
                    $"Stored procedures did not return ids (QuoteId={model.QuoteId}, QuotationId={model.QuotationId}).");

            //var mainResult = await db.QueryFirstOrDefaultAsync<dynamic>(mainSql, mainParams, tx);
            //if (mainResult != null)
            //{
            //    try
            //    {
            //        model.QuotationId = (long?)(mainResult.PK_Above_QuotationID ?? mainResult.PK_QuotationID) ?? model.QuotationId;
            //    }
            //    catch { }
            //}

            // 3) Delete existing location/detail/deductible entries for this quote/quotation
            if (model.QuoteId > 0 && model.QuotationId > 0)
            {
                await db.ExecuteAsync(
                    "DELETE FROM [C358413_imguru].Engineering_Insured_Details_Location_Wise WHERE Ear_QuoteId=@QuoteId AND Ear_QuotationId=@QuotationId",
                    new { QuoteId = model.QuoteId, QuotationId = model.QuotationId }, tx);

                await db.ExecuteAsync(
                    "DELETE FROM [C358413_imguru].Engineering_Details_for_EAR_Policy WHERE Ear_QuoteId=@QuoteId AND Ear_QuotationId=@QuotationId",
                    new { QuoteId = model.QuoteId, QuotationId = model.QuotationId }, tx);

                await db.ExecuteAsync(
                    "DELETE FROM [dbo].EAR_Deductible_Data WHERE Above_QuoteID=@QuoteId AND Above_QuotationID=@QuotationId AND ModuleName='EAR'",
                    new { QuoteId = model.QuoteId, QuotationId = model.QuotationId }, tx);
            }

            // 3b) Delete existing zone/addon/clause masters (legacy ASPX deletes before inserting)
            if (model.QuoteId > 0 && model.QuotationId > 0)
            {
                // Delete zones
                await db.ExecuteAsync($"EXEC [C358413_imguru].[SP_Delete_Ear_Engineering_Above_Risk_Zone_Master] @p1,@p2", new { p1 = model.QuoteId, p2 = model.QuotationId }, tx);

                // Delete addons
                await db.ExecuteAsync($"EXEC [C358413_imguru].[SP_Delete_Ear_Engineering_Above_Risk_Addon_Master] @p1,@p2", new { p1 = model.QuoteId, p2 = model.QuotationId }, tx);

                // Delete clauses
                await db.ExecuteAsync($"EXEC [C358413_imguru].[SP_Delete_Ear_Engineering_Above_Risk_Clause_Master] @p1,@p2", new { p1 = model.QuoteId, p2 = model.QuotationId }, tx);
            }

            // =============================================================
            // 4) Insert locations and their detail rows
            // =============================================================

            if (model.Locations != null)
            {
                foreach (var loc in model.Locations)
                {
                    var insertLocSql = @"
INSERT INTO [C358413_imguru].Engineering_Insured_Details_Location_Wise
(
    Ear_QuotationId,
    Ear_QuoteId,
    Ear_Location,
    Ear_Listed_Entity,
    Ear_Co_Code,
    Ear_Insured_Name,
    Ear_InsuranceCompany,

    Ear_Occupancy,
    Ear_OccupancyId,
    Ear_Country,
    Ear_State,
    Ear_City,
    Ear_Zone,
    Ear_Project_Description,
    Ear_Erection_Site,

    Ear_Contract_Price,
    Ear_Issure_Material,
    Ear_Project_Cost,
    Ear_Risk_Code,

    Ear_1Month_Rate,
    Ear_1Month_Period,
    Ear_10Month_Rate,
    Ear_10Month_Period,
    Ear_12Month_Rate,
    Ear_12Month_Period,

    Ear_Discount,
    Ear_Discount_Rate,
    Ear_After_Dis_Rate,
    Ear_EAR_Premium_Amt,
    Ear_Total_Addon_Premium,

    Ear_STFI_Rate,
    Ear_STFI_Premium,

    Ear_EQ_Zone,
    Ear_EQ_Zone2,
    Ear_EQ_Zone3,
    Ear_EQ_Zone4,

    Ear_EQ_Rate,
    Ear_EQ_Rate2,
    Ear_EQ_Rate3,
    Ear_EQ_Rate4,

    Ear_EQ_Premium,
    Ear_EQ_Premium2,
    Ear_EQ_Premium3,
    Ear_EQ_Premium4,

    Ear_EQ_Amt,
    Ear_EQ_Amt2,
    Ear_EQ_Amt3,
    Ear_EQ_Amt4,

    Ear_Terrorism_Rate,
    Ear_Terrorism_Premium,
    Ear_Total_Premium,
    Ear_STax,
    Ear_STax_Amt,
    Ear_Final_Premium,

    Ear_NoofInst,
    Ear_FirstInst,
    Ear_OtherInst,
    Ear_Status,
    Renew_Status,
    Renew_Date,
    FK_LocationID,
    Generate_Slip_Status,

    Installment_Type,
    ProjectDiscription_EAR,
    Hypothecation,

    EAR_NatCatDiscount,
    EAR_NatCatDiscountAmount,
    EAR_Premium_After_NatCatTotal,

    PolicyStartDate,
    PolicyEndDate,

    Escalation_Percentage,
    Escalation_Amount,

    Long_term_discount,
    Long_term_amount
)
VALUES
(
    @QuotationId,
    @QuoteId,
    @Ear_Location,
    @Ear_Listed_Entity,
    @Ear_Co_Code,
    @Ear_Insured_Name,
    @Ear_InsuranceCompany,

    @Ear_Occupancy,
    @Ear_OccupancyId,
    @Ear_Country,
    @Ear_State,
    @Ear_City,
    @Ear_Zone,
    @Ear_Project_Description,
    @Ear_Erection_Site,

    @Ear_Contract_Price,
    @Ear_Issure_Material,
    @Ear_Project_Cost,
    @Ear_Risk_Code,

    @Ear_1Month_Rate,
    @Ear_1Month_Period,
    @Ear_10Month_Rate,
    @Ear_10Month_Period,
    @Ear_12Month_Rate,
    @Ear_12Month_Period,

    @Ear_Discount,
    @Ear_Discount_Rate,
    @Ear_After_Dis_Rate,
    @Ear_EAR_Premium_Amt,
    @Ear_Total_Addon_Premium,

    @Ear_STFI_Rate,
    @Ear_STFI_Premium,

    @Ear_EQ_Zone,
    @Ear_EQ_Zone2,
    @Ear_EQ_Zone3,
    @Ear_EQ_Zone4,

    @Ear_EQ_Rate,
    @Ear_EQ_Rate2,
    @Ear_EQ_Rate3,
    @Ear_EQ_Rate4,

    @Ear_EQ_Premium,
    @Ear_EQ_Premium2,
    @Ear_EQ_Premium3,
    @Ear_EQ_Premium4,

    @Ear_EQ_Amt,
    @Ear_EQ_Amt2,
    @Ear_EQ_Amt3,
    @Ear_EQ_Amt4,

    @Ear_Terrorism_Rate,
    @Ear_Terrorism_Premium,
    @Ear_Total_Premium,
    @Ear_STax,
    @Ear_STax_Amt,
    @Ear_Final_Premium,

    @Ear_NoofInst,
    @Ear_FirstInst,
    @Ear_OtherInst,
    @Ear_Status,
    @Renew_Status,
    @Renew_Date,
    @FK_LocationID,
    @Generate_Slip_Status,

    @Installment_Type,
    @ProjectDiscription_EAR,
    @Hypothecation,

    @EAR_NatCatDiscount,
    @EAR_NatCatDiscountAmount,
    @EAR_Premium_After_NatCatTotal,

    @PolicyStartDate,
    @PolicyEndDate,

    @Escalation_Percentage,
    @Escalation_Amount,

    @Long_term_discount,
    @Long_term_amount
);";

                    // =====================================================
                    // EARTHQUAKE VALUES
                    // =====================================================

                    var eqRate = loc.LocationRate > 0
                        ? loc.LocationRate
                        : loc.EqRate;

                    var locParams = new
                    {
                        QuotationId = model.QuotationId,
                        QuoteId = model.QuoteId,

                        Ear_Location = loc.LocationNo.ToString(),
                        Ear_Listed_Entity = model.EntityName ?? string.Empty,
                        Ear_Co_Code = string.Join(", ", model.SelectedCompanyCodes ?? new List<string>()),
                        Ear_Insured_Name = loc.CompanyName ?? string.Empty,
                        Ear_InsuranceCompany = (int?)null,

                        Ear_Occupancy = loc.Occupancy ?? string.Empty,
                        Ear_OccupancyId = 0,

                        Ear_Country = 0,
                        Ear_State = loc.StateId,
                        Ear_City = loc.DistrictId,

                        Ear_Zone = loc.EQZone ?? string.Empty,

                        Ear_Project_Description =
                            loc.ProjectName ?? string.Empty,

                        Ear_Erection_Site =
                            loc.DistrictName ?? string.Empty,

                        Ear_Contract_Price = loc.TotalSI,
                        Ear_Issure_Material = 0,
                        Ear_Project_Cost = loc.TotalSI,
                        Ear_Risk_Code = loc.RiskCode ?? string.Empty,

                        Ear_1Month_Rate = loc.RateFMonth,
                        Ear_1Month_Period = loc.RateFMonth,

                        Ear_10Month_Rate = loc.RateTenMonth,
                        Ear_10Month_Period = loc.Pc10Months,

                        Ear_12Month_Rate = loc.Rate24Month,
                        Ear_12Month_Period = loc.Pc24Months,

                        Ear_Discount = loc.Discount,

                        Ear_Discount_Rate =
                            loc.BasicRate * loc.Discount / 100m,

                        Ear_After_Dis_Rate =
                            loc.RateAfterDiscount,

                        Ear_EAR_Premium_Amt =
                            loc.BasicPremium,

                        Ear_Total_Addon_Premium = 0,

                        // =================================================
                        // STFI
                        // =================================================

                        Ear_STFI_Rate =
                            loc.StfiRate,

                        Ear_STFI_Premium =
                            loc.StfiAmt,

                        // =================================================
                        // EQ 1
                        // =================================================

                        Ear_EQ_Zone =
                            loc.EQZone ?? string.Empty,

                        Ear_EQ_Rate =
                            eqRate,

                        Ear_EQ_Premium =
                            loc.EqRate,

                        Ear_EQ_Amt =
                            loc.EqAmt,

                        // =================================================
                        // EQ 2
                        // Reference code uses empty/zero values
                        // =================================================

                        Ear_EQ_Zone2 = string.Empty,
                        Ear_EQ_Rate2 = 0,
                        Ear_EQ_Premium2 = 0,
                        Ear_EQ_Amt2 = 0,

                        // =================================================
                        // EQ 3
                        // =================================================

                        Ear_EQ_Zone3 = string.Empty,
                        Ear_EQ_Rate3 = 0,
                        Ear_EQ_Premium3 = 0,
                        Ear_EQ_Amt3 = 0,

                        // =================================================
                        // EQ 4
                        // =================================================

                        Ear_EQ_Zone4 = string.Empty,
                        Ear_EQ_Rate4 = 0,
                        Ear_EQ_Premium4 = 0,
                        Ear_EQ_Amt4 = 0,

                        // =================================================
                        // TERRORISM
                        // =================================================

                        Ear_Terrorism_Rate = 0,

                        Ear_Terrorism_Premium =
                            loc.TerrorismAmt,

                        Ear_Total_Premium =
                            loc.TotalPremium,

                        Ear_STax = 18,

                        Ear_STax_Amt =
                            loc.GstAmt,

                        Ear_Final_Premium =
                            loc.FinalPremium,

                        // =================================================
                        // INSTALLMENT
                        // =================================================

                        Ear_NoofInst =
                            loc.NoOfInstallment,

                        Ear_FirstInst =
                            loc.FirstInstallment,

                        Ear_OtherInst =
                            loc.OtherInstallment,

                        // =================================================
                        // STATUS
                        // =================================================

                        Ear_Status = true,
                        Renew_Status = false,

                        Renew_Date = (DateTime?)null,
                        FK_LocationID = (int?)null,
                        Generate_Slip_Status = (bool?)null,

                        // =================================================
                        // OTHER
                        // =================================================

                        Installment_Type =
                            loc.InstallOption ?? "no-installment",

                        ProjectDiscription_EAR =
                            loc.ProjectName ?? string.Empty,

                        Hypothecation =
                            string.IsNullOrWhiteSpace(model.Hypothecation) ? (string?)null : model.Hypothecation,

                        // =================================================
                        // NATCAT
                        // =================================================

                        EAR_NatCatDiscount =
                            loc.NatcatDiscount,

                        EAR_NatCatDiscountAmount =
                            loc.NatcatDiscountAmt,

                        EAR_Premium_After_NatCatTotal =
                            loc.AfterNatcat,

                        // =================================================
                        // POLICY DATE
                        // =================================================

                        PolicyStartDate = (DateTime?)null,
                        PolicyEndDate = (DateTime?)null,

                        // =================================================
                        // ESCALATION
                        // =================================================

                        Escalation_Percentage =
                            loc.Escalation,

                        Escalation_Amount =
                            loc.EscalationAmt,

                        // =================================================
                        // LONG TERM
                        // =================================================

                        Long_term_discount =
                            loc.LongTermDiscount,

                        Long_term_amount =
                            loc.LongTermAmt
                    };

                    await db.ExecuteAsync(
                        insertLocSql,
                        locParams,
                        tx);


                    // =====================================================
                    // INSERT DETAIL ROWS
                    // =====================================================

                    if (loc.DetailRows != null &&
                        loc.DetailRows.Count > 0)
                    {
                        var totalInputsInCr =
                            loc.DetailRows.Sum(r => r.Amount);

                        foreach (var d in loc.DetailRows)
                        {
                            var insertDetSql = @"
INSERT INTO [C358413_imguru].Engineering_Details_for_EAR_Policy
(
    Ear_QuotationId,
    Ear_QuoteId,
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
);";

                            var detParams = new
                            {
                                QuotationId = model.QuotationId,
                                QuoteId = model.QuoteId,

                                Project =
                                    loc.ProjectName ?? string.Empty,

                                SR_No =
                                    d.Sr.ToString(),

                                Heading =
                                    d.Heading ?? string.Empty,

                                Inputs_In_Cr =
                                    d.Amount,

                                Remarks =
                                    d.Remarks ?? string.Empty,

                                Total_Inputs_In_Cr =
                                    totalInputsInCr,

                                Rate =
                                    loc.RateAfterDiscount,

                                Premium =
                                    loc.BasicPremium,

                                Net_Premium =
                                    loc.TotalPremium,

                                Is_Active = true,

                                Created_By =
                                    loginId,

                                Created_Date =
                                    DateTime.UtcNow,

                                Modified_By =
                                    (int?)null,

                                Modified_Date =
                                    (DateTime?)null
                            };

                            await db.ExecuteAsync(
                                insertDetSql,
                                detParams,
                                tx);
                        }
                    }
                }
            }
            // Insert deductibles if provided (simple mapping)
            if (model.Deductibles != null && model.Deductibles.Count > 0)
            {
                foreach (var ded in model.Deductibles)
                {
                    var insertDedSql = @"
                    INSERT INTO [dbo].EAR_Deductible_Data
                    (Above_QuoteID, Above_QuotationID, Above_DeductibleID, Deductible, ModuleName, DeductibleValue)
                    VALUES
                    (@QuoteId, @QuotationId, @Above_DeductibleID, @Deductible, 'EAR', @DeductibleValue);";

                    await db.ExecuteAsync(insertDedSql, new { QuoteId = model.QuoteId, QuotationId = model.QuotationId, Above_DeductibleID = 0, Deductible = ded, DeductibleValue = (string?)null }, tx);
                }
            }

            // 5) Zones / Addons / Clauses insertion per legacy ASPX rules
            // Collect messages about missing structured data instead of inventing IDs.
            var missingParts = new List<string>();

            // Zones: expect model to contain structured zone rows (e.g., model.Zones or similar)
            var zonesProp = model.GetType().GetProperty("Zones");
            if (zonesProp != null)
            {
                var zonesObj = zonesProp.GetValue(model) as System.Collections.IEnumerable;
                if (zonesObj != null)
                {
                    foreach (var z in zonesObj)
                    {
                        if (z == null) continue;
                        var t = z.GetType();
                        var stateIdProp = t.GetProperty("StateId") ?? t.GetProperty("stateId") ?? t.GetProperty("FK_StateID");
                        var districtIdProp = t.GetProperty("DistrictId") ?? t.GetProperty("districtId") ?? t.GetProperty("FK_DistrictID");
                        var zoneProp = t.GetProperty("Zone") ?? t.GetProperty("zone") ?? t.GetProperty("Ear_Zone") ?? t.GetProperty("EQZone");
                        var rateProp = t.GetProperty("Rate") ?? t.GetProperty("rate") ?? t.GetProperty("Rate") ?? t.GetProperty("Ear_Rate");
                        if (stateIdProp == null || districtIdProp == null || zoneProp == null || rateProp == null)
                        {
                            missingParts.Add("Zone row is missing required State/District/Zone/Rate fields");
                            continue;
                        }

                        var stateId = Convert.ToInt32(stateIdProp.GetValue(z) ?? 0);
                        var districtId = Convert.ToInt32(districtIdProp.GetValue(z) ?? 0);
                        var zone = Convert.ToString(zoneProp.GetValue(z) ?? string.Empty) ?? string.Empty;
                        var rate = Convert.ToDecimal(rateProp.GetValue(z) ?? 0m);

                        // Insert zone row using SP_Insert_Ear_Engineering_Above_Risk_Zone_Master
                        await db.ExecuteAsync($"EXEC [C358413_imguru].[SP_Insert_Ear_Engineering_Above_Risk_Zone_Master] @p1,@p2,@p3,@p4,@p5,@p6",
                            new { p1 = model.QuoteId, p2 = model.QuotationId, p3 = stateId, p4 = districtId, p5 = zone, p6 = rate }, tx);
                    }
                }
            }
            else
            {
                // MVC model lacks structured zone rows — do not invent; report missing
                missingParts.Add("Zone rows not present in MVC model");
            }

            // Addons: try to detect structured addon objects with AddonId / Checked / Value
            if (model.Addons != null && model.Addons.Count > 0)
            {
                bool anyStructured = false;
                foreach (var a in model.Addons)
                {
                    if (a == null) continue;
                    if (a is string)
                    {
                        // plain string only — cannot recover AddonId
                        continue;
                    }
                    anyStructured = true;
                    var t = a.GetType();
                    var idProp = t.GetProperty("AddonId") ?? t.GetProperty("Id") ?? t.GetProperty("addonId");
                    var checkedProp = t.GetProperty("Checked") ?? t.GetProperty("IsChecked") ?? t.GetProperty("chkAddons");
                    var valueProp = t.GetProperty("AddonValue") ?? t.GetProperty("Value") ?? t.GetProperty("AddonName") ?? t.GetProperty("lblAddOnValue");

                    if (idProp == null)
                    {
                        missingParts.Add("Addon structure missing AddonId");
                        continue;
                    }

                    var addonId = Convert.ToInt64(idProp.GetValue(a) ?? 0L);
                    var isChecked = checkedProp != null ? Convert.ToBoolean(checkedProp.GetValue(a) ?? true) : true;
                    var addonValue = valueProp != null ? Convert.ToString(valueProp.GetValue(a) ?? string.Empty) ?? string.Empty : string.Empty;

                    if (addonId <= 0)
                    {
                        missingParts.Add("Addon item missing AddonId; cannot insert without ID");
                        continue;
                    }

                    if (isChecked)
                    {
                        await db.ExecuteAsync($"EXEC [C358413_imguru].[SP_Insert_Ear_Engineering_Above_Risk_Addon_Master] @p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9",
                            new { p1 = model.QuoteId, p2 = model.QuotationId, p3 = addonId, p4 = false, p5 = false, p6 = 0, p7 = 0, p8 = 0, p9 = addonValue }, tx);
                    }
                }

                if (!anyStructured)
                {
                    missingParts.Add("Addons present as plain strings only; Addon IDs not available in MVC model");
                }
            }
            else
            {
                // no addons
            }

            // Clauses: detect structured items
            if (model.Clauses != null && model.Clauses.Count > 0)
            {
                bool anyStructured = false;
                foreach (var c in model.Clauses)
                {
                    if (c == null) continue;
                    if (c is string)
                    {
                        continue;
                    }
                    anyStructured = true;
                    var t = c.GetType();
                    var idProp = t.GetProperty("ClauseId") ?? t.GetProperty("Id") ?? t.GetProperty("HFClauseId") ?? t.GetProperty("hfClauseId");
                    var checkedProp = t.GetProperty("Checked") ?? t.GetProperty("IsChecked") ?? t.GetProperty("CBClause");
                    var valueProp = t.GetProperty("ClauseValue") ?? t.GetProperty("Value") ?? t.GetProperty("lblAddClause");

                    if (idProp == null)
                    {
                        missingParts.Add("Clause structure missing ClauseId");
                        continue;
                    }

                    var clauseId = Convert.ToInt64(idProp.GetValue(c) ?? 0L);
                    var isChecked = checkedProp != null ? Convert.ToBoolean(checkedProp.GetValue(c) ?? true) : true;
                    var clauseValue = valueProp != null ? Convert.ToString(valueProp.GetValue(c) ?? string.Empty) ?? string.Empty : string.Empty;

                    if (clauseId <= 0)
                    {
                        missingParts.Add("Clause item missing ClauseId; cannot insert without ID");
                        continue;
                    }

                    if (isChecked)
                    {
                        await db.ExecuteAsync($"EXEC [C358413_imguru].[SP_Insert_Ear_Engineering_Above_Risk_Clause_Master] @p1,@p2,@p3,@p4",
                            new { p1 = model.QuoteId, p2 = model.QuotationId, p3 = clauseId, p4 = clauseValue }, tx);
                    }
                }

                if (!anyStructured)
                {
                    missingParts.Add("Clauses present as plain strings only; Clause IDs not available in MVC model");
                }
            }

            // Persist free-text special conditions and exclusions so an edit/update round-trip
            // does not silently discard these fields. These are the same tables used by Generate Slip.
            await db.ExecuteAsync(@"
DELETE FROM [dbo].[EAR_Special_Conditions_Data]
WHERE Above_QuoteID=@QuoteId AND Above_QuotationID=@QuotationId AND ModuleName='EAR';
DELETE FROM [dbo].[Common_Exclusions_Data]
WHERE QuoteID=@QuoteId AND QuotationID=@QuotationId AND ModuleName='EAR';",
                new { QuoteId = model.QuoteId, QuotationId = model.QuotationId }, tx);

            if (model.SpecialConditions != null)
            {
                foreach (var condition in model.SpecialConditions.Where(x => !string.IsNullOrWhiteSpace(x)))
                    await db.ExecuteAsync(@"
INSERT INTO [dbo].[EAR_Special_Conditions_Data] (Above_QuoteID, Above_QuotationID, ModuleName, Special_Conditions)
VALUES (@QuoteId, @QuotationId, 'EAR', @Value);",
                        new { QuoteId = model.QuoteId, QuotationId = model.QuotationId, Value = condition.Trim() }, tx);
            }
            if (model.Exclusions != null)
            {
                foreach (var exclusion in model.Exclusions.Where(x => !string.IsNullOrWhiteSpace(x)))
                    await db.ExecuteAsync(@"
INSERT INTO [dbo].[Common_Exclusions_Data] (QuoteID, QuotationID, ModuleName, Exclusions)
VALUES (@QuoteId, @QuotationId, 'EAR', @Value);",
                        new { QuoteId = model.QuoteId, QuotationId = model.QuotationId, Value = exclusion.Trim() }, tx);
            }

            // If missing parts were detected, append to message
            string extraMsg = missingParts.Count > 0 ? ("Some collections were not persisted because structured IDs/flags are missing: " + string.Join("; ", missingParts)) : string.Empty;

            tx.Commit();

            return new SaveResult { Success = true, QuoteId = model.QuoteId, QuotationId = model.QuotationId, UniqueNumber = model.UniqueNumber, ProductId = model.ProductId, Message = string.IsNullOrEmpty(extraMsg) ? "Saved locations and details." : ("Saved locations and details. " + extraMsg) };
            //return new SaveResult
            //{
            //    Success = true,
            //    Message = "Quotation saved successfully.",
            //    QuoteId = model.QuoteId,,
            //    QuotationId = model.QuotationId,
            //    ProductId = model.ProductId
            //};
        }
        catch (Exception ex)
        {
            try { tx.Rollback(); } catch { }
            return new SaveResult { Success = false, QuoteId = model.QuoteId, QuotationId = model.QuotationId, UniqueNumber = model.UniqueNumber, ProductId = model.ProductId, Message = ex.Message };
        }
    }

    public async Task<SaveResult> UpdateAsync(EngineeringAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct)
    {
        // For update we reuse SaveAsync semantics (delete/insert) for locations/details and header update.
        // SaveAsync takes the "update" branch when QuoteId > 0 and keeps the existing Quote No,
        // so a new Quote No is generated only on the first Save.
        var result = await SaveAsync(model, loginId, locationId, ct);

        // Always return the original Quote No to the page after an update.
        if (result != null && string.IsNullOrWhiteSpace(result.UniqueNumber))
            result.UniqueNumber = model.UniqueNumber;

        return result!;
    }


    private static DateTime? GetDate(
    IDictionary<string, object>? row,
    string name)
    {
        if (row == null)
            return null;

        var value = GetValue(row, name);

        if (value == null || value == DBNull.Value)
            return null;

        if (value is DateTime date)
            return date;

        return DateTime.TryParse(
            Convert.ToString(value, CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsedDate)
                ? parsedDate
                : null;
    }
    private static DateTime? GetDateOld(IDictionary<string, object>? row, string name)
    {
        if (row == null || !row.TryGetValue(name, out var value) || value == null || value == DBNull.Value)
            return null;
        return DateTime.TryParse(Convert.ToString(value), CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ? dt : null;
    }

    private static object? GetValue(IDictionary<string, object> row, string name)
    {
        if (row.TryGetValue(name, out var exact)) return exact;
        var match = row.FirstOrDefault(kv => string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrEmpty(match.Key) ? null : match.Value;
    }

    private static string GetString(IDictionary<string, object> row, string name, string fallback = "")
    {
        var value = GetValue(row, name);
        return value != null && value != DBNull.Value ? Convert.ToString(value) ?? fallback : fallback;
    }

    private static long GetLong(IDictionary<string, object> d, string key, long fallback = 0)
    {
        var v = GetValue(d, key);
        return v != null && v != DBNull.Value && long.TryParse(Convert.ToString(v), out var n) ? n : fallback;
    }

    private static int GetInt(IDictionary<string, object> row, string name, int fallback = 0)
        => int.TryParse(GetString(row, name), out var value) ? value : fallback;

    private static decimal GetDecimal(
    IDictionary<string, object> row,
    string name,
    decimal fallback = 0m)
    {
        return decimal.TryParse(
            GetString(row, name),
            NumberStyles.Any,
            CultureInfo.InvariantCulture,
            out var value)
            ? value
            : fallback;
    }



    public async Task<EngineeringAboveRiskViewModel> LoadFormLookupsAsync(
        CancellationToken ct)
    {
        var model = new EngineeringAboveRiskViewModel();

        // Entities and States
        model.Entities = (await GetEntitiesAsync(ct))
            .Select(x => new SelectListItem
            {
                Value = x.Value,
                Text = x.Text
            }).ToList();

        model.States = (await GetStatesAsync(ct))
            .Select(x => new SelectListItem
            {
                Value = x.Value,
                Text = x.Text
            }).ToList();

        await using var db = Connection;
        await db.OpenAsync(ct);

        // Occupancies
        var occupancies = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Risk_Desc_Master] @p0",
                new { p0 = true },
                cancellationToken: ct));

        model.Occupancies = occupancies
            .Select(x => (IDictionary<string, object>)x)
            .Select(x => new SelectListItem
            {
                Value = GetString(x, "Ear_Descrition"),
                Text = GetString(x, "Ear_Descrition")
            })
            .Where(x => !string.IsNullOrWhiteSpace(x.Text))
            .OrderBy(x => x.Text)
            .ToList();

        // Insurance companies
        var companies = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[SP_Get_Insurance_Company_New]",
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        model.InsuranceCompanies = companies
            .Select(x => new SelectListItem
            {
                Value = Convert.ToString(x.PK_CompanyID),
                Text = Convert.ToString(x.CompanyName)
            })
            .OrderBy(x => x.Text)
            .ToList();

        // Add-ons
        //var addons = await db.QueryAsync<dynamic>(
        //    new CommandDefinition(
        //        "[C358413_imguru].[SP_Get_Ear_Engineering_Above_Addon_Master]",
        //        commandType: CommandType.StoredProcedure,
        //        cancellationToken: ct));

        //model.Addons = addons.Select(x => new EarAddonViewModel
        //{
        //    AddonId = GetLong(
        //        (IDictionary<string, object>)x, "Ear_AboveAddonId"),
        //    AddonName = GetString(
        //        (IDictionary<string, object>)x, "Ear_AddonName"),
        //    Checked = false,
        //    AddonValue = string.Empty
        //}).ToList(); hz


        // Add-ons
        var addons = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[SP_Get_Ear_Engineering_Above_Addon_Master]",
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        model.Addons = addons
            .Select(x =>
            {
                var row = (IDictionary<string, object>)x;

                return new EarAddonViewModel
                {
                    AddonId = GetLong(row, "Ear_AboveAddonId"),
                    AddonName = GetString(row, "Ear_AddonName"),

                    // Select all add-ons by default for a new quotation
                    Checked = true,

                    // Read the value only if the stored procedure returns it
                    AddonValue = GetString(
                        row,
                        "AddonValue",
                        GetString(row, "Ear_AddonValue"))
                };
            })
            .ToList();


        // Clauses
        //var clauses = await db.QueryAsync<dynamic>(
        //    new CommandDefinition(
        //        "[C358413_imguru].[SP_Get_Ear_Engineering_Above_Clauses_master]",
        //        commandType: CommandType.StoredProcedure,
        //        cancellationToken: ct));

        //model.Clauses = clauses.Select(x => new EarClauseViewModel
        //{
        //    ClauseId = GetLong(
        //        (IDictionary<string, object>)x, "Ear_ClauseId"),
        //    ClauseName = GetString(
        //        (IDictionary<string, object>)x, "Ear_ClauseName"),
        //    Checked = false,
        //    ClauseValue = string.Empty
        //}).ToList(); hz


        // Clauses / Covers
        var clauses = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[SP_Get_Ear_Engineering_Above_Clauses_master]",
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        model.Clauses = clauses.Select(x =>
        {
            var row = (IDictionary<string, object>)x;

            var clauseName = GetString(row, "Ear_ClauseName");

            var clauseValue = clauseName switch
            {
                "Loss Minimisation Expenses Cover" =>
                    "Covered upto INR 10 Cr AOA:AOY",

                "Professional Fee Cover" =>
                    "Covered upto INR 5 Cr AOA:AOY",

                "50/50 clause" =>
                    "50:50 Clause subject to marine policy to be placed with HEGI",

                "72 hrs. clause" =>
                    "Covered for AOG Perils",

                "Arbitration Clause" =>
                    "Waiver of Contribution Between Principal & Contractor",

                "Payment of On Account Clause" =>
                    "Cancellation as per standard EAR policy wordings",

                _ => string.Empty
            };

            return new EarClauseViewModel
            {
                ClauseId = GetLong(row, "Ear_ClauseId"),
                ClauseName = clauseName,

                // Select all clauses by default for a new quotation
                Checked = true,

                // Assign default clause values
                ClauseValue = clauseValue
            };
        }).ToList();


        // Deductibles
        var deductibles = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                @"SELECT Deductibles
              FROM [dbo].[EAR_Above_Deductibles]
              ORDER BY ID",
                cancellationToken: ct));

        model.Deductibles = deductibles
            .Select(x => GetString(
                (IDictionary<string, object>)x, "Deductibles"))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToList();

        // New form: no saved quotation-specific values
        model.SpecialConditions = new();
        model.Exclusions = new();

        return model;
    }

}
