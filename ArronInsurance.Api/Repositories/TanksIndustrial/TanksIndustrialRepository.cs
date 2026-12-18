using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using IAR.MVC10.Models.TanksIndustrial;

namespace IAR.MVC10.Repositories.TanksIndustrial;

public interface ITanksIndustrialRepository
{
    Task<long> SaveAsync(TanksIndustrialQuotationViewModel model, int loginId, int locationId, CancellationToken ct);
    Task UpdateAsync(TanksIndustrialQuotationViewModel model, int loginId, int locationId, CancellationToken ct);
    Task<TanksIndustrialQuotationViewModel?> GetAsync(long quoteId, long quotationId, CancellationToken ct);
    Task<TanksIndustrialQuotationViewModel> GetNewAsync(CancellationToken ct);
    Task<IReadOnlyList<dynamic>> ListAsync(CancellationToken ct);
    // View_Tanks_Industrial_Detail.html
    Task<IReadOnlyList<Dictionary<string, object?>>> GetQuotationListAsync(long loginId, int loginType, bool status, int locationId, CancellationToken ct);
    Task<IReadOnlyList<Dictionary<string, object?>>> SearchQuotationListAsync(TanksIndustrialListSearchModel m, long loginId, int loginType, bool status, CancellationToken ct);
    Task<IReadOnlyList<Dictionary<string, object?>>> GetLocationsAsync(CancellationToken ct);
    Task<IReadOnlyList<Dictionary<string, object?>>> GetQuotationDetailsAsync(long quoteId, bool status, CancellationToken ct);
    Task DeleteQuoteAsync(long quoteId, CancellationToken ct);
    Task DeleteQuotationDetailAsync(long quotationId, CancellationToken ct);
}

public sealed class TanksIndustrialRepository : ITanksIndustrialRepository
{
    private const string Schema = "C358413_imguru";
    private readonly IConfiguration _configuration;
    public TanksIndustrialRepository(IConfiguration configuration) => _configuration = configuration;
    private SqlConnection CreateConnection() => new(_configuration.GetConnectionString("InsuranceDb") ?? _configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("InsuranceDb connection string is missing."));
    private static DateTime ParseDate(string? value, DateTime fallback) => DateTime.TryParse(value, out var date) ? date : fallback;

    public async Task<long> SaveAsync(TanksIndustrialQuotationViewModel m, int loginId, int locationId, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct); await using var tx = await db.BeginTransactionAsync(ct);
        try
        {
            var header = HeaderParameters(m, loginId, locationId);
            header.Add("@RETURN_VALUE", dbType: DbType.Int32, direction: ParameterDirection.ReturnValue);
            header = await FitToProcAsync(db, tx, "sp_Insert_Tanks_Industrial_QuotationHeader_master", header);
            await db.ExecuteAsync($"[{Schema}].[sp_Insert_Tanks_Industrial_QuotationHeader_master]", header, tx, commandType: CommandType.StoredProcedure);
            m.QuoteId = Convert.ToInt64(header.Get<int>("@RETURN_VALUE"));
            // Persist identity/product even when the legacy insert SP does not declare these parameters.
            await PersistHeaderIdentityAsync(db, tx, m.QuoteId, loginId, m.ProductId, ct);
            await SaveUniqueNumberAsync(db, tx, m, ct);
            var detail = DetailParameters(m, m.QuoteId, locationId, true);
            detail.Add("@RETURN_VALUE", dbType: DbType.Int32, direction: ParameterDirection.ReturnValue);
            detail = await FitToProcAsync(db, tx, "sp_insert_Tanks_Industrial_Quotation_master", detail);
            await db.ExecuteAsync($"[{Schema}].[sp_insert_Tanks_Industrial_Quotation_master]", detail, tx, commandType: CommandType.StoredProcedure);
            m.QuotationId = Convert.ToInt64(detail.Get<int>("@RETURN_VALUE"));
            await SaveChildrenAsync(db, tx, m, ct, true);
            await SaveDeductiblesAsync(db, tx, m, ct);
            await SaveSupplementalFieldsAsync(db, tx, m, ct);
            await tx.CommitAsync(ct); return m.QuotationId;
        }
        catch { await tx.RollbackAsync(ct); throw; }
    }

    public async Task UpdateAsync(TanksIndustrialQuotationViewModel m, int loginId, int locationId, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct); await using var tx = await db.BeginTransactionAsync(ct);
        try
        {
            // The update SP overwrites UniqueNumber / tanks_Entity: keep the saved values when the page did not send them.
            if (string.IsNullOrWhiteSpace(m.UniqueNumber) || string.IsNullOrWhiteSpace(m.EntityName))
            {
                var saved = await db.QueryFirstOrDefaultAsync(
                    $"SELECT UniqueNumber, tanks_Entity FROM [{Schema}].[Tanks_Industrial_QuotationHeader_Master] WHERE tanks_QuoteId=@q", new { q = m.QuoteId }, tx);
                if (saved != null)
                {
                    if (string.IsNullOrWhiteSpace(m.UniqueNumber)) m.UniqueNumber = Convert.ToString((object?)saved.UniqueNumber) ?? "";
                    if (string.IsNullOrWhiteSpace(m.EntityName)) m.EntityName = Convert.ToString((object?)saved.tanks_Entity) ?? "";
                }
            }
            var header = HeaderParameters(m, loginId, locationId);
            header.Add("@descId", m.QuoteId); header.Add("@quoteid", m.QuoteId);   // header update SP names the id @descId
            header = await FitToProcAsync(db, tx, "sp_Update_Tanks_Industrial_QuotationHeader_master", header);
            await db.ExecuteAsync($"[{Schema}].[sp_Update_Tanks_Industrial_QuotationHeader_master]", header, tx, commandType: CommandType.StoredProcedure);
            var detail = DetailParameters(m, m.QuoteId, locationId, false); detail.Add("@QuotationId", m.QuotationId);
            detail = await FitToProcAsync(db, tx, "sp_update_Tanks_Industrial_Quotation_master", detail);
            await db.ExecuteAsync($"[{Schema}].[sp_update_Tanks_Industrial_Quotation_master]", detail, tx, commandType: CommandType.StoredProcedure);
            await SaveChildrenAsync(db, tx, m, ct, false);
            await SaveDeductiblesAsync(db, tx, m, ct);
            await SaveSupplementalFieldsAsync(db, tx, m, ct);
            await tx.CommitAsync(ct);
        }
        catch { await tx.RollbackAsync(ct); throw; }
    }

    private static DynamicParameters HeaderParameters(TanksIndustrialQuotationViewModel m, int loginId, int locationId)
    {
        var p = new DynamicParameters();
        p.Add("@tanks_Cdate", DateTime.Now); p.Add("@tanks_clientType", m.ClientType); p.Add("@tanks_InsuredName", m.InsuredName);
        p.Add("@tanks_Dob", ParseDate(m.ClientDob, new DateTime(1800, 1, 1))); p.Add("@tanks_Address", m.InsuredAddress);
        p.Add("@tanks_IntermediatryName", m.Intermediary); p.Add("@tanks_locationAddress", m.PlantName); p.Add("@tanks_InsurerBusiness", "");
        p.Add("@tanks_ModifiedDate", DateTime.Now); p.Add("@fk_LoginId", loginId); p.Add("@tanks_Status", true);
        p.Add("@tanks_Mobile", m.Mobile); p.Add("@tanks_EmailID", m.Email); p.Add("@FK_ClientID", m.ClientId);
        p.Add("@FK_GroupID", m.GroupId); p.Add("@FK_PlantID", m.PlantId); p.Add("@ProductID", m.ProductId);
        p.Add("@OtherDetail", m.OtherDetail ?? ""); p.Add("@FK_LocationID", locationId);
        p.Add("@tanks_Entity", m.EntityName ?? "");      // header SP parameters (never null, so they are always supplied)
        p.Add("@UniqueNumber", m.UniqueNumber ?? "");
        return p;
    }

    private static async Task PersistHeaderIdentityAsync(SqlConnection db, IDbTransaction tx, long quoteId, int loginId, int productId, CancellationToken ct)
    {
        var hasLogin = await HasColumnAsync(db, tx, "Tanks_Industrial_QuotationHeader_Master", "fk_LoginId");
        var hasProduct = await HasColumnAsync(db, tx, "Tanks_Industrial_QuotationHeader_Master", "ProductID");
        if (!hasLogin && !hasProduct) return;
        var sets = new List<string>();
        if (hasLogin) sets.Add("fk_LoginId=@loginId");
        if (hasProduct) sets.Add("ProductID=@productId");
        await db.ExecuteAsync(new CommandDefinition($"UPDATE [{Schema}].[Tanks_Industrial_QuotationHeader_Master] SET {string.Join(",", sets)} WHERE tanks_QuoteId=@quoteId",
            new { loginId, productId, quoteId }, tx, cancellationToken: ct));
    }

    // Keeps only the parameters the stored procedure declares, so a parameter the SP does not have never causes
    // "too many arguments", and (with DetailParameters sending every column) none is ever missing.
    private static async Task<DynamicParameters> FitToProcAsync(SqlConnection db, IDbTransaction tx, string procName, DynamicParameters source)
    {
        var declared = (await db.QueryAsync<string>("SELECT name FROM sys.parameters WHERE object_id = OBJECT_ID(@n)",
            new { n = $"[{Schema}].[{procName}]" }, tx)).Select(x => x.TrimStart('@')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fit = new DynamicParameters();
        foreach (var name in source.ParameterNames)
        {
            if (string.Equals(name, "RETURN_VALUE", StringComparison.OrdinalIgnoreCase)) continue;
            if (declared.Contains(name)) fit.Add("@" + name, source.Get<object?>(name));
        }
        fit.Add("@RETURN_VALUE", dbType: DbType.Int32, direction: ParameterDirection.ReturnValue);
        return fit;
    }

    private static DynamicParameters DetailParameters(TanksIndustrialQuotationViewModel m, long quoteId, int locationId, bool insert)
    {
        var p = new DynamicParameters();
        p.Add("@tanks_QuoteId", quoteId); p.Add("@fk_tanks_QuoteId", quoteId); if (insert) p.Add("@tanks_Cdate", DateTime.Now);
        var locs = (m.Locations ?? []).OrderBy(l => l.LocationNo).ToList();
        // Keep one value per saved location (including repeated occupancy values), in location order.
        var occupancyCsv = locs.Count > 0
            ? string.Join(",", locs.Select(l => (l.Occupancy ?? "").Trim()).Where(t => t.Length > 0))
            : m.Occupancy;
        var lastOccupancyId = locs.Where(l => l.OccupancyId > 0).Select(l => l.OccupancyId).LastOrDefault();
        if (lastOccupancyId == 0) lastOccupancyId = m.OccupancyId;
        p.Add("@tanks_Occupancy", occupancyCsv); p.Add("@tanks_OccupancyId", lastOccupancyId);
        p.Add("@tanks_previous_policy", m.PreviousPolicyNumber); p.Add("@tanks_previous_policy_Date", ParseDate(m.PreviousPolicyDate, new DateTime(1800,1,1)));
        p.Add("@tanks_Hypotication", m.Hypothecation); p.Add("@tanks_InceptionDate", ParseDate(m.InceptionDate, DateTime.Today)); p.Add("@tanks_ExpirtyDate", ParseDate(m.ExpiryDate, DateTime.Today.AddDays(364)));
        p.Add("@tanks_ShortPeriodInsurance", m.ShortPeriodInsurance); p.Add("@tanks_Country", m.CountryId); p.Add("@tanks_State", m.StateId); p.Add("@tanks_City", m.DistrictId); p.Add("@tanks_Zone", m.Zone); p.Add("@tanks_InsuranceCompany", m.InsuranceCompanyId);
        p.Add("@tanks_Building_desc", m.BuildingDescription); p.Add("@tanks_Building_amount", m.BuildingAmount); p.Add("@tanks_PnM_desc", m.PlantAndMachineryDescription); p.Add("@tanks_PnM_amount", m.PlantAndMachineryAmount); p.Add("@tanks_OtherContents", m.OtherContentsDescription); p.Add("@tanks_OtherContents_amount", m.OtherContentsAmount); p.Add("@tanks_TotalSumInsured", m.TotalSumInsured);
        p.Add("@tanks_Risk_rate", m.RiskRate); p.Add("@tanks_Risk_premium", m.RiskPremium); p.Add("@tanks_Discount", m.Discount); p.Add("@tanks_Discount_premium", m.DiscountPremium); p.Add("@tanks_AfterDiscount_rate", m.AfterDiscountRate); p.Add("@tanks_AfterDiscount_premium", m.AfterDiscountPremium);
        p.Add("@tanks_Earthquake_isDisc", m.Earthquake); p.Add("@tanks_Earthquake_amount", m.EarthquakeAmount); p.Add("@tanks_Earthquake_rate", m.EarthquakeRate); p.Add("@tanks_Earthquake_Premium", m.EarthquakePremium);
        p.Add("@tanks_Stfi_isDisc", m.Stfi); p.Add("@tanks_Stfi_Amount", m.StfiAmount); p.Add("@tanks_Stfi_rate", m.StfiRate); p.Add("@tanks_Stfi_premium", m.StfiPremium);
        p.Add("@tanks_flop_isDisc", m.Flop); p.Add("@tanks_flop_agp", m.Agp); p.Add("@tanks_flop_process", m.Process); p.Add("@tanks_flop_period", m.Period); p.Add("@tanks_flop_rate", m.FlopRate); p.Add("@tanks_flop_premium", m.FlopPremium); p.Add("@tanks_flop_serviceTax", m.FlopServiceTax); p.Add("@tanks_flop_GrossPremium", m.FlopGrossPremium);
        p.Add("@tanks_NetPremium", m.NetPremium); p.Add("@tanks_Floter_rate", m.FloterRate); p.Add("@tanks_FloterPremium", m.FloterPremium); p.Add("@tanks_KC_LoadRate", m.KcLoadRate); p.Add("@tanks_KC_LoadPrem", m.KcLoadPremium); p.Add("@tanks_GrossPremium", m.GrossPremium); p.Add("@tanks_ServiceTax_rate", m.ServiceTaxRate); p.Add("@tanks_ServiceTax", m.ServiceTax); p.Add("@tanks_PayablePremium", m.PayablePremium);
        p.Add("@tanks_Short_Rate_Premium", 0m); p.Add("@tanks_Short_Rate_GST_Premium", 0m); p.Add("@tanks_sortPeriodPremium", 0m);
        p.Add("@tanks_Clauses", m.ClausesCsv ?? ""); p.Add("@tanks_Status", true); p.Add("@tanks_LocationFile", m.LocationFileName ?? "");
        p.Add("@tanks_SumInsuredSlab", m.SumInsuredSlab ?? ""); p.Add("@tanks_CoverageDetails", m.CoverageDetails ?? "");
        p.Add("@tanks_Eq_Discount", m.EarthquakeDiscount); p.Add("@tanks_Stfi_Discount", m.StfiDiscount);
        p.Add("@PropPol_InceptionDate", DateTime.TryParse(m.ProposalPolicyInceptionDate, out var propIncep) ? (DateTime?)propIncep : null);
        p.Add("@PropPol_ExpiryDate", DateTime.TryParse(m.ProposalPolicyExpiryDate, out var propExpiry) ? (DateTime?)propExpiry : null);
        p.Add("@Subject_Matter_Insured", m.SubjectMatterInsured ?? ""); p.Add("@Coverage", m.Coverage ?? "");
        p.Add("@SpecialConditions", m.SpecialConditions ?? ""); p.Add("@Notes", m.Notes ?? "");
        if (insert) { p.Add("@FK_LocationID", locationId); p.Add("@Renew_Status", false); p.Add("@Renew_Date", null); }
        return p;
    }

    public async Task<TanksIndustrialQuotationViewModel?> GetAsync(long quoteId, long quotationId, CancellationToken ct)
    {
        await using var db = CreateConnection();
        var r = await db.QueryFirstOrDefaultAsync($"EXEC [{Schema}].[sp_get_Tanks_Industrial_Quotation_byQuotationId] @quoteId, @quotationId", new { quoteId, quotationId });
        if (r == null) return null;
        var m = new TanksIndustrialQuotationViewModel
        {
            QuoteId = quoteId, QuotationId = quotationId,
            InsuredName = (string?)r.tanks_InsuredName ?? "",
            ClientType = (string?)r.tanks_ClientType ?? "",
            Email = (string?)r.tanks_EmailID ?? "", Mobile = (string?)r.tanks_Mobile ?? "",
            InsuredAddress = (string?)r.tanks_Address ?? "",
            Occupancy = (string?)r.tanks_Occupancy ?? "",
            PreviousPolicyNumber = (string?)r.tanks_previous_policy ?? "",
            InceptionDate = DateValue(r.tanks_InceptionDate),
            ExpiryDate = DateValue(r.tanks_ExpirtyDate),
            PreviousPolicyDate = DateValue(r.tanks_previous_policy_Date),
            InsuranceCompanyId = (long?)r.tanks_InsuranceCompany ?? 0,
            BuildingDescription = (string?)r.tanks_Building_desc ?? "",
            BuildingAmount = (decimal?)r.tanks_Building_amount ?? 0m,
            PlantAndMachineryDescription = (string?)r.tanks_PnM_desc ?? "",
            PlantAndMachineryAmount = (decimal?)r.tanks_PnM_amount ?? 0m,
            OtherContentsDescription = (string?)r.tanks_OtherContents ?? "",
            OtherContentsAmount = (decimal?)r.tanks_OtherContents_amount ?? 0m,
            TotalSumInsured = (decimal?)r.tanks_TotalSumInsured ?? 0m,
            RiskRate = (decimal?)r.tanks_Risk_rate ?? 0m,
            RiskPremium = (decimal?)r.tanks_Risk_premium ?? 0m,
            Discount = (decimal?)r.tanks_Discount ?? 0m,
            DiscountPremium = (decimal?)r.tanks_Discount_premium ?? 0m,
            AfterDiscountRate = (decimal?)r.tanks_AfterDiscount_rate ?? 0m,
            AfterDiscountPremium = (decimal?)r.tanks_AfterDiscount_premium ?? 0m,
            Earthquake = (bool?)r.tanks_Earthquake_isDisc ?? false,
            EarthquakeAmount = (decimal?)r.tanks_Earthquake_amount ?? 0m,
            EarthquakeRate = (decimal?)r.tanks_Earthquake_rate ?? 0m,
            EarthquakePremium = (decimal?)r.tanks_Earthquake_Premium ?? 0m,
            Stfi = (bool?)r.tanks_Stfi_isDisc ?? false,
            StfiAmount = (decimal?)r.tanks_Stfi_Amount ?? 0m,
            StfiRate = (decimal?)r.tanks_Stfi_rate ?? 0m,
            StfiPremium = (decimal?)r.tanks_Stfi_premium ?? 0m,
            NetPremium = (decimal?)r.tanks_NetPremium ?? 0m,
            FloterPremium = (decimal?)r.tanks_FloterPremium ?? 0m,
            KcLoadPremium = (decimal?)r.tanks_KC_LoadPrem ?? 0m,
            GrossPremium = (decimal?)r.tanks_GrossPremium ?? 0m,
            ServiceTaxRate = (decimal?)r.tanks_ServiceTax_rate ?? 18m,
            ServiceTax = (decimal?)r.tanks_ServiceTax ?? 0m,
            PayablePremium = (decimal?)r.tanks_PayablePremium ?? 0m,
            ClausesCsv = (string?)r.tanks_Clauses ?? "",
            Hypothecation = (string?)r.tanks_Hypotication ?? "",
            SubjectMatterInsured = Convert.ToString(Pick((IDictionary<string, object>)r, "Subject_Matter_Insured")) ?? "",
            Coverage = Convert.ToString(Pick((IDictionary<string, object>)r, "Coverage")) ?? "",
            CoverageDetails = Convert.ToString(Pick((IDictionary<string, object>)r, "tanks_CoverageDetails", "Coverage")) ?? "",
            ProposalPolicyInceptionDate = DateValue(Pick((IDictionary<string, object>)r, "PropPol_InceptionDate")),
            ProposalPolicyExpiryDate = DateValue(Pick((IDictionary<string, object>)r, "PropPol_ExpiryDate"))
        };
        // tanks_previous_policy_ExpiryDate is not part of the master table in every database: read it only when the column exists.
        var hasPrevExpiry = await HasColumnAsync(db, null, "Tanks_Industrial_Quotation_master", "tanks_previous_policy_ExpiryDate");
        var supplemental = await db.QueryFirstOrDefaultAsync(new CommandDefinition($@"
SELECT {(hasPrevExpiry ? "tanks_previous_policy_ExpiryDate" : "CAST(NULL AS datetime)")} AS PreviousPolicyExpiryDate,
       Subject_Matter_Insured, Coverage, tanks_CoverageDetails,
       PropPol_InceptionDate, PropPol_ExpiryDate,
       SpecialConditions AS SpecialConditions,
       Notes AS Notes
FROM [{Schema}].[Tanks_Industrial_Quotation_master]
WHERE tanks_QuotationId=@quotationId", new { quotationId }, cancellationToken: ct));
        if (supplemental != null)
        {
            m.PreviousPolicyExpiryDate = DateValue((object?)supplemental.PreviousPolicyExpiryDate);
            m.SubjectMatterInsured = Convert.ToString((object?)supplemental.Subject_Matter_Insured) ?? m.SubjectMatterInsured;
            m.Coverage = Convert.ToString((object?)supplemental.Coverage) ?? m.Coverage;
            m.CoverageDetails = Convert.ToString((object?)supplemental.tanks_CoverageDetails) ?? m.Coverage;
            m.ProposalPolicyInceptionDate = DateValue((object?)supplemental.PropPol_InceptionDate);
            m.ProposalPolicyExpiryDate = DateValue((object?)supplemental.PropPol_ExpiryDate);
            m.SpecialConditions = Convert.ToString((object?)supplemental.SpecialConditions) ?? "";
            m.Notes = Convert.ToString((object?)supplemental.Notes) ?? "";
        }
        await LoadLookupsAndChildrenAsync(db, m, ct);
        await LoadSavedChildrenAsync(db, m, ct);
        return m;
    }

    private static async Task SaveSupplementalFieldsAsync(SqlConnection db, IDbTransaction tx, TanksIndustrialQuotationViewModel m, CancellationToken ct)
    {
        var hasPrevExpiry = await HasColumnAsync(db, tx, "Tanks_Industrial_Quotation_master", "tanks_previous_policy_ExpiryDate");
        await db.ExecuteAsync(new CommandDefinition($@"
UPDATE [{Schema}].[Tanks_Industrial_Quotation_master]
SET {(hasPrevExpiry ? "tanks_previous_policy_ExpiryDate = @PreviousPolicyExpiryDate," : "")}
    SpecialConditions = @SpecialConditions,
    Notes = @Notes
WHERE tanks_QuotationId = @QuotationId",
            new {
                PreviousPolicyExpiryDate = DateTime.TryParse(m.PreviousPolicyExpiryDate, out var prevExpiry) ? (DateTime?)prevExpiry : null,
                SpecialConditions = m.SpecialConditions ?? "", Notes = m.Notes ?? "", m.QuotationId
            }, tx, cancellationToken: ct));
    }

    private static string DateValue(object? value)
    {
        if (value == null || value == DBNull.Value) return "";
        DateTime d;
        return DateTime.TryParse(Convert.ToString(value), out d) && d.Year > 1800 ? d.ToString("yyyy-MM-dd") : "";
    }

    private async Task LoadLookupsAndChildrenAsync(SqlConnection db, TanksIndustrialQuotationViewModel m, CancellationToken ct)
    {
        var companies = await db.QueryAsync(new CommandDefinition($"EXEC [{Schema}].[SP_Get_Insurance_Company_New]", cancellationToken: ct));
        m.InsuranceCompanies = companies.Select(x => new TanksIndustrialLookupItem {
            Value = Convert.ToString((object?)x.PK_CompanyID) ?? "",
            Text = Convert.ToString((object?)x.CompanyName) ?? ""
        }).Where(x => x.Value != "" && x.Text != "").ToList();

        // Occupancy (Tanks risk description master) and State lists for the location form
        var occupancies = await db.QueryAsync(new CommandDefinition($"EXEC [{Schema}].[sp_get_All_Tanks_Industrial_RiskDiscription_Autocomplete]", cancellationToken: ct));
        m.Occupancies = occupancies.Select(x => new TanksIndustrialLookupItem {
            Value = Convert.ToString((object?)x.tanks_descriptionId) ?? "",
            Text = Convert.ToString((object?)x.tanks_description) ?? ""
        }).Where(x => x.Value != "" && x.Text != "").OrderBy(x => x.Text).ToList();
        var states = await db.QueryAsync(new CommandDefinition("EXEC [dbo].[SelectState]", cancellationToken: ct));
        m.States = states.Select(x => new TanksIndustrialLookupItem {
            Value = Convert.ToString((object?)x.PK_StateID) ?? "",
            Text = Convert.ToString((object?)x.Statename) ?? ""
        }).Where(x => x.Value != "" && x.Text != "").ToList();

        var addonMaster = await db.QueryAsync(new CommandDefinition($"EXEC [{Schema}].[sp_getAll_Tanks_Addon_Master]", cancellationToken: ct));
        var saved = m.QuotationId > 0
            ? (await db.QueryAsync(new CommandDefinition($"EXEC [{Schema}].[sp_get_Tanks_Industrial_Quotation_Addons_byQuotationId] @p0", new { p0 = m.QuotationId }, cancellationToken: ct))).ToList()
            : new List<dynamic>();
        m.Addons = addonMaster.Select(a => {
            var id = Convert.ToInt32((object?)a.fire_AddonId ?? 0);
            var match = saved.FirstOrDefault(x => Convert.ToInt32((object?)x.tanks_AddonId ?? 0) == id);
            return new TanksIndustrialAddonViewModel {
                AddonId = id, AddonName = Convert.ToString((object?)a.fire_AddonName) ?? "",
                Selected = match != null,
                Value = match == null ? Convert.ToString(Pick((IDictionary<string, object>)a, "fire_Addon_Value", "fire_AddonValue", "Addon_Value", "AddonValue")) ?? "" : Convert.ToString(Pick((IDictionary<string, object>)match, "tanks_Addon_value", "fire_Addon_Value", "Addon_Value", "AddonValue")) ?? "",
                Rate = match == null ? 0m : Convert.ToDecimal((object?)match.tanks_Addon_rate ?? 0m),
                Amount = match == null ? 0m : Convert.ToDecimal((object?)match.tanks_Addon_Amount ?? 0m)
            };
        }).ToList();

        if (m.QuotationId > 0)
            m.Deductibles = (await db.QueryAsync<TanksIndustrialDeductibleViewModel>(new CommandDefinition($@"
SELECT DeductibleID AS DeductibleId, ISNULL(Deductible,'') AS Deductible,
       ISNULL(Deductible_Value,'') AS DeductibleValue
FROM [{Schema}].[Fire_Deductible_Data]
WHERE QuoteID=@quoteId AND QuotationID=@quotationId
ORDER BY DeductibleID", new { quoteId = m.QuoteId, quotationId = m.QuotationId }, cancellationToken: ct))).ToList();

        var clauses = await db.QueryAsync(new CommandDefinition($"EXEC [{Schema}].[sp_getAll_fire_Clauses_master]", cancellationToken: ct));
        m.StandardClauses = clauses.Where(x => Convert.ToInt32((object?)x.fire_AddonId ?? 0) == 0)
            .Select(x => new TanksIndustrialLookupItem {
                Value = Convert.ToString((object?)x.fire_ClauseId) ?? "",
                Text = Convert.ToString((object?)x.fire_ClauseName) ?? ""
            }).Where(x => x.Value != "" && x.Text != "").ToList();

        var extras = m.QuotationId > 0
            ? await db.QueryAsync(new CommandDefinition($"EXEC [{Schema}].[sp_get_Tanks_Industrial_Extra_Description_master] @p0", new { p0 = m.QuotationId }, cancellationToken: ct))
            : Enumerable.Empty<dynamic>();
        m.ExtraDescriptions = extras.Select(x => new TanksIndustrialExtraDescriptionViewModel {
            Description = Convert.ToString((object?)x.tanks_ExtraDesc) ?? "",
            Amount = Convert.ToDecimal((object?)x.tanks_ExtraAmount ?? 0m)
        }).ToList();
    }

    private static async Task SaveChildrenAsync(SqlConnection db, IDbTransaction tx, TanksIndustrialQuotationViewModel m, CancellationToken ct, bool isInsert)
    {
        await db.ExecuteAsync(new CommandDefinition($"EXEC [{Schema}].[sp_delete_tanks_Industrial_Quotation_Addon_byQuotationId] @p0", new { p0 = m.QuotationId }, tx, cancellationToken: ct));
        foreach (var addon in m.Addons.Where(x => x.Selected))
            await db.ExecuteAsync(new CommandDefinition($"EXEC [{Schema}].[sp_insert_Tanks_Industrial_Quotation_Addon_master] @p1,@p2,@p3,@p4,@p5,@p6,@p7",
                new { p1 = m.QuotationId, p2 = addon.AddonId, p3 = DateTime.Now, p4 = addon.Amount, p5 = addon.Rate, p6 = 0m, p7 = addon.Value ?? "" }, tx, cancellationToken: ct));

        if (!isInsert)
            await db.ExecuteAsync(new CommandDefinition($"EXEC [{Schema}].[sp_delete_Tanks_Industrial_Extra_Description_master] @p0", new { p0 = m.QuotationId }, tx, cancellationToken: ct));
        if (m.ExtraDescriptions.Count > 0)
            foreach (var extra in m.ExtraDescriptions.Where(x => !string.IsNullOrWhiteSpace(x.Description) && x.Amount > 0))
                await db.ExecuteAsync(new CommandDefinition($"EXEC [{Schema}].[sp_insert_Tanks_Industrial_Extra_Description_master] @p1,@p2,@p3,@p4",
                    new { p1 = m.QuotationId, p2 = DateTime.Now, p3 = extra.Description, p4 = extra.Amount }, tx, cancellationToken: ct));

        await SaveLocationsAsync(db, tx, m, ct);
        await SaveClaimsAsync(db, tx, m, ct);
    }

    private static async Task SaveDeductiblesAsync(SqlConnection db, IDbTransaction tx, TanksIndustrialQuotationViewModel m, CancellationToken ct)
    {
        if (m.Deductibles is null) return;
        const string module = "Tanks_Industrial";
        var existing = (await db.QueryAsync<long>($@"SELECT DeductibleID FROM [{Schema}].[Fire_Deductible_Data]
WHERE QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module",
            new { quoteId = m.QuoteId, quotationId = m.QuotationId, module }, tx)).ToHashSet();
        var keep = new HashSet<long>();
        foreach (var d in m.Deductibles.Select(x => new TanksIndustrialDeductibleViewModel
                 {
                     DeductibleId = x.DeductibleId,
                     Deductible = (x.Deductible ?? "").Trim(),
                     DeductibleValue = (x.DeductibleValue ?? "").Trim()
                 }).Where(x => x.Deductible.Length > 0 || x.DeductibleValue.Length > 0))
        {
            if (d.DeductibleId > 0 && existing.Contains(d.DeductibleId) && keep.Add(d.DeductibleId))
            {
                await db.ExecuteAsync($@"UPDATE [{Schema}].[Fire_Deductible_Data]
SET Deductible=@Deductible, Deductible_Value=@DeductibleValue
WHERE DeductibleID=@DeductibleId AND QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module",
                    new { d.Deductible, d.DeductibleValue, d.DeductibleId, quoteId = m.QuoteId, quotationId = m.QuotationId, module }, tx);
            }
            else
            {
                d.DeductibleId = await db.ExecuteScalarAsync<long>($@"INSERT INTO [{Schema}].[Fire_Deductible_Data]
(QuoteID,QuotationID,Deductible,Deductible_Value,Module_Name)
VALUES(@quoteId,@quotationId,@Deductible,@DeductibleValue,@module);
SELECT CAST(SCOPE_IDENTITY() AS BIGINT);",
                    new { quoteId = m.QuoteId, quotationId = m.QuotationId, d.Deductible, d.DeductibleValue, module }, tx);
                keep.Add(d.DeductibleId);
            }
        }
        foreach (var stale in existing.Where(id => !keep.Contains(id)))
            await db.ExecuteAsync($@"DELETE FROM [{Schema}].[Fire_Deductible_Data]
WHERE DeductibleID=@stale AND QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module",
                new { stale, quoteId = m.QuoteId, quotationId = m.QuotationId, module }, tx);
    }

    // ------------------------------------------------------------------ unique number
    private static async Task<bool> HasColumnAsync(SqlConnection db, IDbTransaction? tx, string table, string column) =>
        await db.ExecuteScalarAsync<int>($"SELECT COUNT(1) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA=@s AND TABLE_NAME=@t AND COLUMN_NAME=@c",
            new { s = Schema, t = table, c = column }, tx) > 0;

    // Stores the auto generated unique number on the header row (needs a UniqueNumber column on Tanks_Industrial_QuotationHeader_Master).
    private static async Task SaveUniqueNumberAsync(SqlConnection db, IDbTransaction tx, TanksIndustrialQuotationViewModel m, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(m.UniqueNumber) || m.QuoteId <= 0) return;
        if (!await HasColumnAsync(db, tx, "Tanks_Industrial_QuotationHeader_Master", "UniqueNumber")) return;
        await db.ExecuteAsync(new CommandDefinition(
            $"UPDATE [{Schema}].[Tanks_Industrial_QuotationHeader_Master] SET UniqueNumber=@u WHERE tanks_QuoteId=@q AND (UniqueNumber IS NULL OR UniqueNumber='')",
            new { u = m.UniqueNumber, q = m.QuoteId }, tx, cancellationToken: ct));
    }

    // ------------------------------------------------------------------ locations (Tanks_Industrial_Quotation_master_location_wise)
    private static async Task SaveLocationsAsync(SqlConnection db, IDbTransaction tx, TanksIndustrialQuotationViewModel m, CancellationToken ct)
    {
        await db.ExecuteAsync(new CommandDefinition($"DELETE FROM [{Schema}].[Tanks_Industrial_Quotation_master_location_wise] WHERE tanks_QuotationId=@q", new { q = m.QuotationId }, tx, cancellationToken: ct));
        var no = 0;
        foreach (var x in (m.Locations ?? []).OrderBy(l => l.LocationNo))
        {
            no++;
            var total = x.BuildingAmount + x.PlantAndMachineryAmount + x.OtherContentsAmount;
            await db.ExecuteAsync(new CommandDefinition($@"
INSERT INTO [{Schema}].[Tanks_Industrial_Quotation_master_location_wise]
(tanks_QuotationId,tanks_QuoteId,tanks_Location,tanks_Listed_Entity,tanks_Co_Code,tanks_Insured_Name,tanks_InsuranceCompany,Address,tanks_Mobile,tanks_EmailID,
 tanks_Cdate,tanks_Occupancy,tanks_OccupancyId,tanks_previous_policy,tanks_previous_policy_Date,tanks_Hypotication,tanks_InceptionDate,tanks_ExpirtyDate,tanks_ShortPeriodInsurance,
 tanks_Country,tanks_State,tanks_City,tanks_Zone,FK_LocationID,
 tanks_Building_desc,tanks_Building_amount,tanks_PnM_desc,tanks_PnM_amount,tanks_OtherContents,tanks_OtherContents_amount,tanks_TotalSumInsured,
 tanks_Risk_rate,tanks_Risk_premium,tanks_Discount,tanks_Discount_premium,tanks_AfterDiscount_rate,tanks_AfterDiscount_premium,
 tanks_Earthquake_isDisc,tanks_Earthquake_amount,tanks_Earthquake_rate,tanks_Earthquake_Premium,
 tanks_Stfi_isDisc,tanks_Stfi_Amount,tanks_Stfi_rate,tanks_Stfi_premium,
 tanks_flop_isDisc,tanks_flop_agp,tanks_flop_process,tanks_flop_period,tanks_flop_rate,tanks_flop_premium,tanks_flop_serviceTax,tanks_flop_GrossPremium,
 tanks_NetPremium,tanks_Floter_rate,tanks_FloterPremium,tanks_KC_LoadRate,tanks_KC_LoadPrem,tanks_GrossPremium,tanks_ServiceTax_rate,tanks_ServiceTax,tanks_PayablePremium,
 tanks_Short_Rate_Premium,tanks_Short_Rate_GST_Premium,tanks_sortPeriodPremium,tanks_Clauses,tanks_Status,tanks_LocationFile,Renew_Status,Renew_Date,
 Generate_Slip_Status,tanks_SumInsuredSlab,tanks_CoverageDetails,tanks_Eq_Discount,tanks_Stfi_Discount,PropPol_InceptionDate,PropPol_ExpiryDate,
 Subject_Matter_Insured,Coverage,SpecialConditions,Notes)
VALUES
(@QuotationId,@QuoteId,@Location,@ListedEntity,@CoCode,@InsuredName,@InsuranceCompany,@Address,@Mobile,@Email,
 @Cdate,@Occupancy,@OccupancyId,@PrevPolicy,@PrevPolicyDate,@Hypothecation,@Inception,@Expiry,@ShortPeriod,
 @Country,@State,@City,@Zone,@FkLocation,
 @BuildingDesc,@BuildingAmt,@PnmDesc,@PnmAmt,@OtherDesc,@OtherAmt,@Total,
 @RiskRate,@RiskPrem,@Discount,@DiscountPrem,@AfterRate,@AfterPrem,
 @EqOn,@EqAmt,@EqRate,@EqPrem,
 @StOn,@StAmt,@StRate,@StPrem,
 @FlopOn,@Agp,@Process,@Period,@FlopRate,@FlopPrem,@FlopTax,@FlopGross,
 @Net,@FloterRate,@FloterPrem,@KcRate,@KcPrem,@Gross,@GstRate,@Gst,@Payable,
 0,0,0,@Clauses,1,@LocationFile,0,NULL,
 NULL,@SlabNote,@CoverageDetails,@EqDisc,@StDisc,@PropIncep,@PropExpiry,
 @Subject,@Coverage,@Special,@Notes)",
                new
                {
                    QuotationId = m.QuotationId, QuoteId = m.QuoteId, Location = no.ToString(),
                    ListedEntity = Nz(string.IsNullOrWhiteSpace(x.ListedEntity) ? m.EntityName : x.ListedEntity),
                    CoCode = Nz(string.IsNullOrWhiteSpace(x.CompanyCode) ? m.SelectedCompanyCodes : x.CompanyCode),
                    InsuredName = Nz(x.InsuredName), InsuranceCompany = m.InsuranceCompanyId > 0 ? (long?)m.InsuranceCompanyId : null,
                    Address = Nz(string.IsNullOrWhiteSpace(x.Address) ? m.InsuredAddress : x.Address), Mobile = Nz(m.Mobile), Email = Nz(m.Email),
                    Cdate = DateTime.Now, Occupancy = Nz(x.Occupancy), OccupancyId = x.OccupancyId,
                    PrevPolicy = Nz(m.PreviousPolicyNumber), PrevPolicyDate = ParseDate(m.PreviousPolicyDate, new DateTime(1800, 1, 1)),
                    Hypothecation = Nz(m.Hypothecation),
                    Inception = ParseDate(m.InceptionDate, DateTime.Today), Expiry = ParseDate(m.ExpiryDate, DateTime.Today.AddDays(364)),
                    ShortPeriod = m.ShortPeriodInsurance, Country = x.CountryId > 0 ? x.CountryId : 1, State = x.StateId, City = x.DistrictId, Zone = Nz(x.Zone),
                    FkLocation = (int?)null,
                    BuildingDesc = Nz(x.BuildingDescription), BuildingAmt = x.BuildingAmount, PnmDesc = Nz(x.PlantAndMachineryDescription), PnmAmt = x.PlantAndMachineryAmount,
                    OtherDesc = Nz(x.OtherContentsDescription), OtherAmt = x.OtherContentsAmount, Total = x.TotalSumInsured > 0 ? x.TotalSumInsured : total,
                    RiskRate = x.RiskRate, RiskPrem = x.RiskPremium, Discount = x.Discount, DiscountPrem = x.DiscountPremium, AfterRate = x.AfterDiscountRate, AfterPrem = x.AfterDiscountPremium,
                    EqOn = x.Earthquake, EqAmt = x.EarthquakeAmount, EqRate = x.EarthquakeRate, EqPrem = x.EarthquakePremium,
                    StOn = x.Stfi, StAmt = x.StfiAmount, StRate = x.StfiRate, StPrem = x.StfiPremium,
                    FlopOn = x.Flop, Agp = x.Agp, Process = string.IsNullOrWhiteSpace(x.Process) ? "0" : x.Process, Period = x.Period, FlopRate = x.FlopRate,
                    FlopPrem = x.FlopPremium, FlopTax = x.FlopServiceTax, FlopGross = x.FlopGrossPremium,
                    Net = x.NetPremium, FloterRate = x.FloterRate, FloterPrem = x.FloterPremium, KcRate = x.KcLoadRate, KcPrem = x.KcLoadPremium,
                    Gross = x.GrossPremium, GstRate = x.ServiceTaxRate, Gst = x.ServiceTax, Payable = x.PayablePremium,
                    Clauses = Nz(m.ClausesCsv), LocationFile = Nz(m.LocationFileName), SlabNote = Nz(m.SumInsuredSlab), CoverageDetails = Nz(m.CoverageDetails),
                    EqDisc = x.EarthquakeDiscount, StDisc = x.StfiDiscount,
                    PropIncep = DateTime.TryParse(m.ProposalPolicyInceptionDate, out var pi) ? (DateTime?)pi : null,
                    PropExpiry = DateTime.TryParse(m.ProposalPolicyExpiryDate, out var pe) ? (DateTime?)pe : null,
                    Subject = Nz(m.SubjectMatterInsured), Coverage = Nz(m.Coverage), Special = Nz(m.SpecialConditions), Notes = Nz(m.Notes)
                }, tx, cancellationToken: ct));
        }
    }
    private static string Nz(string? v) => v ?? "";

    // ------------------------------------------------------------------ claims (Tanks_Industrial_Claim_Exp)
    private static async Task SaveClaimsAsync(SqlConnection db, IDbTransaction tx, TanksIndustrialQuotationViewModel m, CancellationToken ct)
    {
        await db.ExecuteAsync(new CommandDefinition($"DELETE FROM [{Schema}].[Tanks_Industrial_Claim_Exp] WHERE QuotationId=@q", new { q = m.QuotationId }, tx, cancellationToken: ct));
        foreach (var c in m.Claims ?? [])
        {
            var incurred = c.IncurredClaims != 0 ? c.IncurredClaims : c.ClaimPaid + c.ClaimOutstanding;
            var ratio = c.ClaimsRatio != 0 ? c.ClaimsRatio : (c.PremiumBeforeGst > 0 ? Math.Round(incurred / c.PremiumBeforeGst * 100m, 2) : 0m);
            await db.ExecuteAsync(new CommandDefinition($@"
INSERT INTO [{Schema}].[Tanks_Industrial_Claim_Exp]
(QuotationId,QuoteId,Company_Name,[Year],Line_of_Business,Premium_bef_GST,Claim_Paid,Claim_Outstanding,Incurred_Claims,Claims_Ratio,Remarks)
VALUES (@QuotationId,@QuoteId,@Company,@Year,@Lob,@Prem,@Paid,@Out,@Inc,@Ratio,@Remarks)",
                new { QuotationId = m.QuotationId, QuoteId = m.QuoteId, Company = Nz(c.CompanyName), Year = Nz(c.Year), Lob = Nz(c.LineOfBusiness),
                      Prem = c.PremiumBeforeGst, Paid = c.ClaimPaid, Out = c.ClaimOutstanding, Inc = incurred, Ratio = ratio, Remarks = Nz(c.Remarks) }, tx, cancellationToken: ct));
        }
    }

    // ------------------------------------------------------------------ load saved unique number, locations and claims
    private async Task LoadSavedChildrenAsync(SqlConnection db, TanksIndustrialQuotationViewModel m, CancellationToken ct)
    {
        if (await HasColumnAsync(db, null, "Tanks_Industrial_QuotationHeader_Master", "UniqueNumber"))
        {
            var u = await db.ExecuteScalarAsync<string?>(new CommandDefinition($"SELECT UniqueNumber FROM [{Schema}].[Tanks_Industrial_QuotationHeader_Master] WHERE tanks_QuoteId=@q", new { q = m.QuoteId }, cancellationToken: ct));
            if (!string.IsNullOrWhiteSpace(u)) m.UniqueNumber = u!;
        }
        var locs = (await db.QueryAsync(new CommandDefinition($"SELECT * FROM [{Schema}].[Tanks_Industrial_Quotation_master_location_wise] WHERE tanks_QuotationId=@q ORDER BY tanks_Location_Wise_ID", new { q = m.QuotationId }, cancellationToken: ct))).ToList();
        static decimal D(object? o) => o == null || o == DBNull.Value ? 0m : Convert.ToDecimal(o);
        static string S(object? o) => o == null || o == DBNull.Value ? "" : Convert.ToString(o) ?? "";
        static bool B(object? o) => o != null && o != DBNull.Value && Convert.ToBoolean(o);
        var i = 0;
        m.Locations = locs.Select(r => {
            i++;
            return new TanksIndustrialLocationViewModel {
                LocationWiseId = Convert.ToInt64((object?)r.tanks_Location_Wise_ID ?? 0L), LocationNo = int.TryParse(S((object?)r.tanks_Location), out var no) ? no : i,
                ListedEntity = S((object?)r.tanks_Listed_Entity), CompanyCode = S((object?)r.tanks_Co_Code), InsuredName = S((object?)r.tanks_Insured_Name), Address = S((object?)r.Address),
                Occupancy = S((object?)r.tanks_Occupancy), OccupancyId = Convert.ToInt64((object?)r.tanks_OccupancyId ?? 0L),
                CountryId = Convert.ToInt32((object?)r.tanks_Country ?? 1), StateId = Convert.ToInt32((object?)r.tanks_State ?? 0), DistrictId = Convert.ToInt32((object?)r.tanks_City ?? 0), Zone = S((object?)r.tanks_Zone),
                BuildingDescription = S((object?)r.tanks_Building_desc), BuildingAmount = D((object?)r.tanks_Building_amount),
                PlantAndMachineryDescription = S((object?)r.tanks_PnM_desc), PlantAndMachineryAmount = D((object?)r.tanks_PnM_amount),
                OtherContentsDescription = S((object?)r.tanks_OtherContents), OtherContentsAmount = D((object?)r.tanks_OtherContents_amount),
                TotalSumInsured = D((object?)r.tanks_TotalSumInsured),
                RiskRate = D((object?)r.tanks_Risk_rate), RiskPremium = D((object?)r.tanks_Risk_premium), Discount = D((object?)r.tanks_Discount), DiscountPremium = D((object?)r.tanks_Discount_premium),
                AfterDiscountRate = D((object?)r.tanks_AfterDiscount_rate), AfterDiscountPremium = D((object?)r.tanks_AfterDiscount_premium),
                Earthquake = B((object?)r.tanks_Earthquake_isDisc), EarthquakeAmount = D((object?)r.tanks_Earthquake_amount), EarthquakeRate = D((object?)r.tanks_Earthquake_rate), EarthquakePremium = D((object?)r.tanks_Earthquake_Premium), EarthquakeDiscount = D((object?)r.tanks_Eq_Discount),
                Stfi = B((object?)r.tanks_Stfi_isDisc), StfiAmount = D((object?)r.tanks_Stfi_Amount), StfiRate = D((object?)r.tanks_Stfi_rate), StfiPremium = D((object?)r.tanks_Stfi_premium), StfiDiscount = D((object?)r.tanks_Stfi_Discount),
                Flop = B((object?)r.tanks_flop_isDisc), Agp = D((object?)r.tanks_flop_agp), Process = S((object?)r.tanks_flop_process) == "" ? "0" : S((object?)r.tanks_flop_process), Period = Convert.ToInt32((object?)r.tanks_flop_period ?? 0),
                FlopRate = D((object?)r.tanks_flop_rate), FlopPremium = D((object?)r.tanks_flop_premium), FlopServiceTax = D((object?)r.tanks_flop_serviceTax), FlopGrossPremium = D((object?)r.tanks_flop_GrossPremium),
                NetPremium = D((object?)r.tanks_NetPremium), FloterRate = D((object?)r.tanks_Floter_rate), FloterPremium = D((object?)r.tanks_FloterPremium), KcLoadRate = D((object?)r.tanks_KC_LoadRate), KcLoadPremium = D((object?)r.tanks_KC_LoadPrem),
                GrossPremium = D((object?)r.tanks_GrossPremium), ServiceTaxRate = D((object?)r.tanks_ServiceTax_rate), ServiceTax = D((object?)r.tanks_ServiceTax), PayablePremium = D((object?)r.tanks_PayablePremium)
            };
        }).ToList();
        if (m.Locations.Count > 0)
        {
            var first = m.Locations[0];
            m.EntityName = first.ListedEntity;
            m.SelectedCompanyCodes = string.Join(",", m.Locations.Select(l => l.CompanyCode).Where(c => c != "").Distinct());
            if (string.IsNullOrWhiteSpace(m.Occupancy)) m.Occupancy = string.Join(",", m.Locations.Select(l => l.Occupancy).Distinct());
        }
        var claimRows = await db.QueryAsync(new CommandDefinition($"SELECT * FROM [{Schema}].[Tanks_Industrial_Claim_Exp] WHERE QuotationId=@q ORDER BY Tanks_Industrial_Claim_Exp_Id", new { q = m.QuotationId }, cancellationToken: ct));
        m.Claims = claimRows.Select(x => new TanksIndustrialClaimViewModel {
            ClaimId = Convert.ToInt64((object?)x.Tanks_Industrial_Claim_Exp_Id ?? 0L), CompanyName = S((object?)x.Company_Name), Year = S((object?)x.Year), LineOfBusiness = S((object?)x.Line_of_Business),
            PremiumBeforeGst = D((object?)x.Premium_bef_GST), ClaimPaid = D((object?)x.Claim_Paid), ClaimOutstanding = D((object?)x.Claim_Outstanding),
            IncurredClaims = D((object?)x.Incurred_Claims), ClaimsRatio = D((object?)x.Claims_Ratio), Remarks = S((object?)x.Remarks)
        }).ToList();
    }

    public async Task<TanksIndustrialQuotationViewModel> GetNewAsync(CancellationToken ct)
    {
        await using var db = CreateConnection();
        var model = new TanksIndustrialQuotationViewModel();
        await LoadLookupsAndChildrenAsync(db, model, ct);
        return model;
    }

    // =====================================================================================================
    //  View_Tanks_Industrial_Detail.html  (same stored procedures as View_Tanks_Industrial_Detail.aspx.cs)
    // =====================================================================================================
    private static object? Pick(IDictionary<string, object> row, params string[] names)
    {
        foreach (var n in names)
        {
            var key = row.Keys.FirstOrDefault(k => string.Equals(k, n, StringComparison.OrdinalIgnoreCase));
            if (key != null && row[key] != null && row[key] is not DBNull) return row[key];
        }
        return null;
    }
    private static long ToLong(object? v) => v == null ? 0 : long.TryParse(Convert.ToString(v), out var n) ? n : 0;

    // sp_getAll_Tanks_Industrial_QuotationHeader(loginId, loginType, status, startRow, endRow, locationId)
    public async Task<IReadOnlyList<Dictionary<string, object?>>> GetQuotationListAsync(long loginId, int loginType, bool status, int locationId, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        const int pageSize = 500;
        var all = new List<Dictionary<string, object?>>(); var seen = new HashSet<long>();
        for (var pageNo = 1; pageNo <= 200; pageNo++)
        {
            var start = (pageNo - 1) * pageSize + 1; var end = pageNo * pageSize;
            var batch = (await db.QueryAsync(new CommandDefinition(
                $"EXEC [{Schema}].[sp_getAll_Tanks_Industrial_QuotationHeader] @p1,@p2,@p3,@p4,@p5,@p6",
                new { p1 = loginId, p2 = loginType, p3 = status, p4 = start, p5 = end, p6 = locationId }, cancellationToken: ct))).ToList();
            if (batch.Count == 0) break;
            var rows = batch.Select(r => NormalizeListRow((IDictionary<string, object>)r)).ToList();
            var newIds = 0; foreach (var r in rows) if (seen.Add(ToLong(r["QuoteId"]))) newIds++;
            all.AddRange(rows);
            if (newIds == 0) break;               // SP ignored the paging values
            if (batch.Count < pageSize) break;    // last page
        }
        all.AddRange(await GetOrphanRowsAsync(db, loginId, loginType, status, locationId, 0, 0, "", new DateTime(1800, 1, 1), new DateTime(1800, 1, 1), ct));
        return await FinishListAsync(db, all, ct);
    }

    // sp_get_Filtered_Fire_Tank(flag, month, year, name, fromDate, toDate, loginId, loginType, status, startRow, endRow, locationId)
    public async Task<IReadOnlyList<Dictionary<string, object?>>> SearchQuotationListAsync(TanksIndustrialListSearchModel m, long loginId, int loginType, bool status, CancellationToken ct)
    {
        var month = 0; var year = 0; var name = "";
        var from = new DateTime(1800, 1, 1); var to = from;
        var combine = m.CombineFilters;
        var useMonth = combine || string.Equals(m.SearchMode, "Month", StringComparison.OrdinalIgnoreCase);
        var useName = combine || string.Equals(m.SearchMode, "Name", StringComparison.OrdinalIgnoreCase);
        var useDate = combine || string.Equals(m.SearchMode, "Date", StringComparison.OrdinalIgnoreCase);
        if (!useMonth && !useName && !useDate) throw new InvalidOperationException("Please select a filter option to search.");
        if (useMonth) { if (m.Month is < 1 or > 12) throw new InvalidOperationException("Please select a month."); month = m.Month; year = m.Year; }
        if (useName) { name = (m.Name ?? "").Trim(); if (name.Length == 0) throw new InvalidOperationException("Please enter an insured name."); name = "%" + name + "%"; }
        if (useDate)
        {
            if (!DateTime.TryParseExact(m.GenerateDate, "dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out from))
                throw new InvalidOperationException("Please enter a valid date (dd/mm/yyyy).");
            to = from.Date.AddDays(1);
        }
        var flag = combine ? 4 : useMonth ? 1 : useName ? 2 : 3;   // same flags as the ASPX page
        if (!useDate) { from = new DateTime(1800, 1, 1); to = from; }
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        var batch = await db.QueryAsync(new CommandDefinition(
            $"EXEC [{Schema}].[sp_get_Filtered_Fire_Tank] @p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12",
            new { p1 = flag, p2 = month, p3 = year, p4 = name, p5 = from, p6 = to, p7 = loginId, p8 = loginType, p9 = status, p10 = 1, p11 = 100000, p12 = m.LocationId }, cancellationToken: ct));
        var found = batch.Select(r => NormalizeListRow((IDictionary<string, object>)r)).ToList();
        found.AddRange(await GetOrphanRowsAsync(db, loginId, loginType, status, m.LocationId, month, year, name, useDate ? from : new DateTime(1800, 1, 1), useDate ? to : new DateTime(1800, 1, 1), ct));
        return await FinishListAsync(db, found, ct);
    }

    // sp_getAll_Tanks_Industrial_QuotationHeader joins "CTE.PK_LoginID = pm.fk_loginid", so a quotation saved with fk_LoginId = 0
    // (or an id that is not in User_Login_master) never comes back. Add those orphaned quotations (administrators only) so the
    // latest saved data is always visible. The same filters as the search are applied in SQL.
    private async Task<List<Dictionary<string, object?>>> GetOrphanRowsAsync(SqlConnection db, long loginId, int loginType, bool status, int locationId,
        int month, int year, string name, DateTime from, DateTime to, CancellationToken ct)
    {
        var result = new List<Dictionary<string, object?>>();
        if (loginType != 1) return result;
        try
        {
            var rows = await db.QueryAsync(new CommandDefinition($@"
SELECT h.tanks_QuoteId, h.tanks_Cdate, h.tanks_InsuredName, h.UniqueNumber,
       d.tanks_Occupancy, d.tanks_PayablePremium, ps.ps_isPrint, ps.ps_isTransfer
FROM [{Schema}].[Tanks_Industrial_QuotationHeader_Master] h WITH (NOLOCK)
OUTER APPLY (SELECT TOP 1 x.tanks_QuotationId, x.tanks_Occupancy, x.tanks_PayablePremium, x.FK_LocationID
             FROM [{Schema}].[Tanks_Industrial_Quotation_master] x WITH (NOLOCK)
             WHERE x.tanks_QuoteId = h.tanks_QuoteId AND x.tanks_Status = @status
             ORDER BY x.tanks_QuotationId DESC) d
OUTER APPLY (SELECT TOP 1 p.ps_isPrint, p.ps_isTransfer FROM PlacementSlip_master p WITH (NOLOCK)
             WHERE p.fk_quotationId = d.tanks_QuotationId ORDER BY p.ps_Cdate DESC) ps
WHERE h.tanks_Status = @status AND d.tanks_QuotationId IS NOT NULL
  AND (ISNULL(h.fk_LoginId, 0) = 0 OR NOT EXISTS (SELECT 1 FROM User_Login_master u WHERE u.PK_LoginID = h.fk_LoginId))
  AND (@locationId = 0 OR d.FK_LocationID = @locationId)
  AND (@month = 0 OR (MONTH(h.tanks_Cdate) = @month AND YEAR(h.tanks_Cdate) = @year))
  AND (@name = '' OR h.tanks_InsuredName LIKE @name)
  AND (@from <= '18000101' OR (h.tanks_Cdate >= @from AND h.tanks_Cdate < @to))
ORDER BY h.tanks_Cdate DESC",
                new { status, locationId, month, year, name, from, to }, cancellationToken: ct));
            foreach (var r in rows)
            {
                var d = (IDictionary<string, object>)r;
                result.Add(new Dictionary<string, object?>
                {
                    ["QuoteId"] = ToLong(Pick(d, "tanks_QuoteId")), ["Cdate"] = Pick(d, "tanks_Cdate"),
                    ["InsuredName"] = Convert.ToString(Pick(d, "tanks_InsuredName")) ?? "", ["Occupancy"] = Convert.ToString(Pick(d, "tanks_Occupancy")) ?? "",
                    ["PayablePremium"] = Pick(d, "tanks_PayablePremium"), ["CreatedBy"] = "",
                    ["IsPrint"] = Pick(d, "ps_isPrint"), ["IsTransfer"] = Pick(d, "ps_isTransfer"),
                    ["UniqueNumber"] = Convert.ToString(Pick(d, "UniqueNumber")) ?? ""
                });
            }
        }
        catch (SqlException) { /* optional supplement: ignore when a table / column is not available */ }
        return result;
    }

    // One flat row with fixed names, whatever the exact column names of the stored procedure are.
    private static Dictionary<string, object?> NormalizeListRow(IDictionary<string, object> r) => new()
    {
        ["QuoteId"] = ToLong(Pick(r, "tanks_QuoteId", "QuoteId", "fk_tanks_QuoteId", "PK_QuoteId")),
        ["Cdate"] = Pick(r, "tanks_Cdate", "tanks_CDate", "ps_Cdate"),
        ["InsuredName"] = Convert.ToString(Pick(r, "tanks_InsuredName", "tanks_insuredName", "InsuredName")) ?? "",
        ["Occupancy"] = Convert.ToString(Pick(r, "tanks_Occupancy", "tanks_occupancy", "Occupancy")) ?? "",
        ["PayablePremium"] = Pick(r, "tanks_PayablePremium", "PayablePremium"),
        ["CreatedBy"] = Convert.ToString(Pick(r, "login_FirstName", "CreatedBy", "FirstName", "Fullname")) ?? "",
        ["IsPrint"] = Pick(r, "ps_isPrint", "isPrint"),
        ["IsTransfer"] = Pick(r, "ps_isTransfer", "isTransfer"),
        ["UniqueNumber"] = Convert.ToString(Pick(r, "UniqueNumber", "tanks_UniqueNumber")) ?? ""
    };

    // newest first, one row per quote, then fill Unique Number / Occupancy / Premium when the list SP does not return them
    private async Task<IReadOnlyList<Dictionary<string, object?>>> FinishListAsync(SqlConnection db, List<Dictionary<string, object?>> rows, CancellationToken ct)
    {
        var list = rows.OrderByDescending(x => x["Cdate"] is DateTime d ? d : DateTime.MinValue)
            .GroupBy(x => ToLong(x["QuoteId"])).Select(g => g.OrderByDescending(x => string.IsNullOrEmpty(Convert.ToString(x["CreatedBy"])) ? 0 : 1).First()).ToList();
        var ids = list.Where(x => string.IsNullOrWhiteSpace(Convert.ToString(x["UniqueNumber"])) || string.IsNullOrWhiteSpace(Convert.ToString(x["Occupancy"])) || x["PayablePremium"] == null)
            .Select(x => ToLong(x["QuoteId"])).Where(i => i > 0).Distinct().ToList();
        if (ids.Count == 0) return list;
        try
        {
            var unique = (await db.QueryAsync<(long QuoteId, string? UniqueNumber)>(new CommandDefinition(
                $"SELECT tanks_QuoteId, UniqueNumber FROM [{Schema}].[Tanks_Industrial_QuotationHeader_Master] WHERE tanks_QuoteId IN @ids", new { ids }, cancellationToken: ct))).ToDictionary(x => x.QuoteId, x => x.UniqueNumber);
            var detail = (await db.QueryAsync<(long QuoteId, string? Occupancy, decimal? Premium)>(new CommandDefinition($@"
SELECT d.tanks_QuoteId, d.tanks_Occupancy, d.tanks_PayablePremium
FROM [{Schema}].[Tanks_Industrial_Quotation_master] d
WHERE d.tanks_QuoteId IN @ids
  AND d.tanks_QuotationId = (SELECT MAX(x.tanks_QuotationId) FROM [{Schema}].[Tanks_Industrial_Quotation_master] x WHERE x.tanks_QuoteId = d.tanks_QuoteId)", new { ids }, cancellationToken: ct))).ToDictionary(x => x.QuoteId);
            foreach (var r in list)
            {
                var id = ToLong(r["QuoteId"]);
                if (string.IsNullOrWhiteSpace(Convert.ToString(r["UniqueNumber"])) && unique.TryGetValue(id, out var u)) r["UniqueNumber"] = u ?? "";
                if (detail.TryGetValue(id, out var d))
                {
                    if (string.IsNullOrWhiteSpace(Convert.ToString(r["Occupancy"]))) r["Occupancy"] = d.Occupancy ?? "";
                    if (r["PayablePremium"] == null) r["PayablePremium"] = d.Premium;
                }
            }
        }
        catch (SqlException) { /* the list still works when an optional column is not available */ }
        return list;
    }

    // SP_Get_Location_Master
    public async Task<IReadOnlyList<Dictionary<string, object?>>> GetLocationsAsync(CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        var rows = await db.QueryAsync(new CommandDefinition($"EXEC [{Schema}].[SP_Get_Location_Master]", cancellationToken: ct));
        return rows.Select(r => { var d = (IDictionary<string, object>)r;
            return new Dictionary<string, object?> { ["value"] = Convert.ToString(Pick(d, "PK_LocatioID", "PK_LocationID")) ?? "", ["text"] = Convert.ToString(Pick(d, "Location_Name")) ?? "" }; }).ToList();
    }

    // sp_get_Tanks_Industrial_Quotation_master_byQuoteId(quoteId, status)
    public async Task<IReadOnlyList<Dictionary<string, object?>>> GetQuotationDetailsAsync(long quoteId, bool status, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        var rows = await db.QueryAsync(new CommandDefinition($"EXEC [{Schema}].[sp_get_Tanks_Industrial_Quotation_master_byQuoteId] @p1,@p2", new { p1 = quoteId, p2 = status }, cancellationToken: ct));
        return rows.Select(r => { var d = (IDictionary<string, object>)r;
            return new Dictionary<string, object?>
            {
                ["QuotationId"] = ToLong(Pick(d, "tanks_QuotationID", "tanks_QuotationId", "QuotationId")),
                ["InsuredName"] = Convert.ToString(Pick(d, "tanks_InsuredName", "InsuredName")) ?? "",
                ["CDate"] = Pick(d, "tanks_CDate", "tanks_Cdate", "CDate"),
                ["InsuranceCompany"] = Convert.ToString(Pick(d, "Ins_companyName", "CompanyName", "InsuranceCompany")) ?? "",
                ["PayablePremium"] = Pick(d, "tanks_PayablePremium", "PayablePremium")
            }; })
            .OrderByDescending(x => x["CDate"] is DateTime t ? t : DateTime.MinValue).ToList();
    }

    // sp_delete_Tanks_Industrial_QuotationHeader_master(quoteId)
    public async Task DeleteQuoteAsync(long quoteId, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        await db.ExecuteAsync(new CommandDefinition($"EXEC [{Schema}].[sp_delete_Tanks_Industrial_QuotationHeader_master] @p1", new { p1 = quoteId }, cancellationToken: ct));
    }

    // sp_delete_Tanks_Industrial_Quotation_master(quotationId, false)
    public async Task DeleteQuotationDetailAsync(long quotationId, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        await db.ExecuteAsync(new CommandDefinition($"EXEC [{Schema}].[sp_delete_Tanks_Industrial_Quotation_master] @p1,@p2", new { p1 = quotationId, p2 = false }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<dynamic>> ListAsync(CancellationToken ct)
    {
        await using var db = CreateConnection();
        var rows = await db.QueryAsync($"SELECT h.tanks_QuoteId AS QuoteId,h.tanks_Cdate,h.tanks_InsuredName,h.tanks_Mobile,h.tanks_EmailID,d.tanks_QuotationId AS QuotationId,d.tanks_Occupancy,d.tanks_PayablePremium FROM [{Schema}].[Tanks_Industrial_QuotationHeader_Master] h LEFT JOIN [{Schema}].[Tanks_Industrial_Quotation_master] d ON d.fk_tanks_QuoteId=h.tanks_QuoteId WHERE h.tanks_Status=1 ORDER BY h.tanks_QuoteId DESC");
        return rows.ToList();
    }
}
