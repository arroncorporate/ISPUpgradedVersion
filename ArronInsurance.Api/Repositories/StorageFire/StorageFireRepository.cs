using System.Globalization;
using System.Data;
using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;
using IAR.MVC10.Models.StorageFire;

namespace IAR.MVC10.Repositories.StorageFire;

public sealed class StorageFireListSearchModel { public string SearchMode { get; set; } = ""; public bool CombineFilters { get; set; } public int Month { get; set; } public int Year { get; set; } public string Name { get; set; } = ""; public string GenerateDate { get; set; } = ""; public int LocationId { get; set; } }

public interface IStorageFireRepository
{
    Task<long> SaveAsync(StorageFireQuotationViewModel m, int loginId, int locationId, CancellationToken ct);
    Task UpdateAsync(StorageFireQuotationViewModel m, int loginId, int locationId, CancellationToken ct);
    Task<StorageFireQuotationViewModel?> GetAsync(long quoteId, long quotationId, CancellationToken ct);
    Task<IReadOnlyList<dynamic>> ListAsync(long loginId, int loginType, bool status, int locationId, CancellationToken ct);
    Task<IReadOnlyList<dynamic>> SearchAsync(StorageFireListSearchModel model, long loginId, int loginType, bool status, CancellationToken ct);
    // Generate Slip: id -> name lookups for add-ons and clauses (used by the slip page, exports and mail).
    Task<StorageFireSlipLookups> GetSlipLookupsAsync(CancellationToken ct);
}

public sealed class StorageFireRepository : IStorageFireRepository
{
    private readonly IConfiguration _cfg;
    private const string S = "C358413_imguru";
    private const string DeductibleModuleName = "Fire_Storage";
    private const string DeductibleTable = "Fire_Deductible_Data";
    public StorageFireRepository(IConfiguration cfg) => _cfg = cfg;
    private SqlConnection Conn() => new(_cfg.GetConnectionString("InsuranceDb") ?? _cfg.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Missing InsuranceDb connection string"));
    private static DateTime? Dt(string? s) => DateTime.TryParse(s, out var d) ? d : null;
    private static object? V(object? row, string name)
    {
        if (row is IDictionary<string, object> d)
        {
            var key = d.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
            return key == null ? null : d[key];
        }
        return row?.GetType().GetProperties().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.GetValue(row);
    }
    private static object? VAny(object? row, params string[] names)
    {
        foreach (var name in names)
        {
            var value = V(row, name);
            if (value != null && value != DBNull.Value) return value;
        }
        return null;
    }
    private static string Str(object? x) => Convert.ToString(x) ?? "";
    private static decimal Dec(object? x) => decimal.TryParse(Str(x), out var n) ? n : 0m;
    private static long Lng(object? x) => long.TryParse(Str(x), out var n) ? n : 0L;
    private static int Int(object? x) => int.TryParse(Str(x), out var n) ? n : 0;
    private static bool Bool(object? x) => x != null && x != DBNull.Value && Convert.ToBoolean(x);
    private const string ExtraContentsMarker = "\n[STORAGE_FIRE_EXTRA_CONTENTS_V1]";

    private static string StoreOtherContents(string? description, IEnumerable<StorageFireExtraContentViewModel>? extraContents)
    {
        var extras = (extraContents ?? []).Where(x => !string.IsNullOrWhiteSpace(x.Description) || x.Amount > 0).ToList();
        if (extras.Count == 0) return description ?? "";
        return (description ?? "") + ExtraContentsMarker + Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(extras));
    }

    private static (string Description, decimal Amount, List<StorageFireExtraContentViewModel> ExtraContents) RestoreOtherContents(string? stored, decimal amount)
    {
        var value = stored ?? "";
        var markerIndex = value.LastIndexOf(ExtraContentsMarker, StringComparison.Ordinal);
        if (markerIndex < 0) return (value, amount, []);

        try
        {
            var payload = value[(markerIndex + ExtraContentsMarker.Length)..];
            var extras = JsonSerializer.Deserialize<List<StorageFireExtraContentViewModel>>(Convert.FromBase64String(payload)) ?? [];
            return (value[..markerIndex], Math.Max(0m, amount - extras.Sum(x => x.Amount)), extras);
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            throw new InvalidOperationException("Stored Storage Fire additional Other Contents data is invalid.", ex);
        }
    }

    // First selected company code; Entity ID when none is selected (same as IAR).
    private static string CompanyCodeOf(StorageFireQuotationViewModel m) =>
        (m.SelectedCompanyCodes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()
        ?? (string.IsNullOrWhiteSpace(m.EntityId) ? "0" : m.EntityId.Trim());

    // Format: <year><entity><first company code>STORAGE<4 digits>
    private async Task<string> GenerateUniqueNumberAsync(SqlConnection db, IDbTransaction tx, string? entityName, string companyCode, CancellationToken ct)
    {
        var entity = new string((entityName ?? string.Empty).Where(char.IsLetterOrDigit).ToArray());
        var code = companyCode.Length > 35 ? companyCode[..35] : companyCode;
        if (string.IsNullOrWhiteSpace(entity) || entity == "0")
            throw new InvalidOperationException("Please select an Entity before saving the Storage Fire quotation.");
        if (entity.Length > 20) entity = entity[..20];

        for (var attempt = 0; attempt < 10000; attempt++)
        {
            var suffix = Random.Shared.Next(0, 10000).ToString("D4", CultureInfo.InvariantCulture);
            var number = string.Concat(DateTime.Now.Year.ToString(CultureInfo.InvariantCulture), entity, code, "STORAGE", suffix);
            var exists = await db.ExecuteScalarAsync<int>(new CommandDefinition(
                $"SELECT COUNT(1) FROM [{S}].[Storage_Industrial_QuotationHeader_Master] WITH (UPDLOCK, HOLDLOCK) WHERE UniqueNumber=@number",
                new { number }, transaction: tx, cancellationToken: ct));
            if (exists == 0) return number;
        }
        throw new InvalidOperationException("Unable to generate a unique Storage Fire quotation number. Please try again.");
    }

    public async Task<long> SaveAsync(StorageFireQuotationViewModel m, int loginId, int locationId, CancellationToken ct)
    {
        await using var db = Conn(); await db.OpenAsync(ct); await using var tx = await db.BeginTransactionAsync(ct);
        try
        {
            // A new quotation always gets its number from the server.
            m.UniqueNumber = await GenerateUniqueNumberAsync(db, tx, m.EntityName, CompanyCodeOf(m), ct);

            var h = new DynamicParameters();
            h.Add("@st_Cdate", DateTime.Now); h.Add("@st_clientType", m.ClientType); h.Add("@st_InsuredName", m.InsuredName);
            h.Add("@st_Dob", Dt(m.ClientDob) ?? new DateTime(1800, 1, 1)); h.Add("@st_Address", m.InsuredAddress);
            h.Add("@st_IntermediatryName", m.Intermediary); h.Add("@st_locationAddress", m.InsuredAddress);
            h.Add("@st_InsurerBusiness", m.Occupancy); h.Add("@st_ModifiedDate", DateTime.Now); h.Add("@fk_LoginId", loginId);
            h.Add("@st_Status", true); h.Add("@st_Mobile", m.Mobile); h.Add("@st_EmailID", m.Email);
            h.Add("@FK_ClientID", m.ClientId); h.Add("@FK_GroupID", m.GroupId); h.Add("@FK_PlantID", m.PlantId);
            h.Add("@ProductID", m.ProductId); h.Add("@OtherDetail", m.OtherDetail); h.Add("@FK_LocationID", locationId);
            h.Add("@st_Entity", m.EntityName); h.Add("@UniqueNumber", m.UniqueNumber);
            h.Add("@RETURN_VALUE", dbType: DbType.Int32, direction: ParameterDirection.ReturnValue);
            await db.ExecuteAsync($"[{S}].[sp_Insert_Storage_Industrial_QuotationHeader_master]", h, tx, commandType: CommandType.StoredProcedure);
            var quoteId = Convert.ToInt64(h.Get<int>("@RETURN_VALUE"));
            if (quoteId <= 0) throw new InvalidOperationException("Storage header stored procedure did not return a valid QuoteId.");

            var quotationId = await InsertDetailAsync(db, tx, m, quoteId, locationId, ct);
            m.QuoteId = quoteId; m.QuotationId = quotationId;
            await SaveAddonsAsync(db, tx, m.Addons, quotationId, ct);
            await SaveLocationsAsync(db, tx, m, quoteId, quotationId, locationId, ct);
            await SaveClaimsAsync(db, tx, m.Claims, quoteId, quotationId, ct);
            await SaveDeductiblesAsync(db, tx, m, ct);
            await tx.CommitAsync(ct);
            return quotationId;
        }
        catch { await tx.RollbackAsync(ct); throw; }
    }

    public async Task UpdateAsync(StorageFireQuotationViewModel m, int loginId, int locationId, CancellationToken ct)
    {
        await using var db = Conn(); await db.OpenAsync(ct); await using var tx = await db.BeginTransactionAsync(ct);
        try
        {
            // An existing number is never changed on edit; a missing one is generated.
            var savedNumber = await db.ExecuteScalarAsync<string?>(new CommandDefinition(
                $"SELECT TOP (1) UniqueNumber FROM [{S}].[Storage_Industrial_QuotationHeader_Master] WHERE st_QuoteId=@quoteId",
                new { quoteId = m.QuoteId }, transaction: tx, cancellationToken: ct));
            m.UniqueNumber = !string.IsNullOrWhiteSpace(savedNumber)
                ? savedNumber
                : await GenerateUniqueNumberAsync(db, tx, m.EntityName, CompanyCodeOf(m), ct);

            var h = new DynamicParameters();
            h.Add("@quoteid", m.QuoteId); h.Add("@st_clientType", m.ClientType); h.Add("@st_InsuredName", m.InsuredName);
            h.Add("@st_Dob", Dt(m.ClientDob) ?? new DateTime(1800, 1, 1)); h.Add("@st_Address", m.InsuredAddress);
            h.Add("@st_IntermediatryName", m.Intermediary); h.Add("@st_locationAddress", m.InsuredAddress);
            h.Add("@st_InsurerBusiness", m.Occupancy); h.Add("@st_ModifiedDate", DateTime.Now); h.Add("@fk_LoginId", loginId);
            h.Add("@st_Status", true); h.Add("@st_Mobile", m.Mobile); h.Add("@st_EmailID", m.Email);
            h.Add("@FK_ClientID", m.ClientId); h.Add("@FK_GroupID", m.GroupId); h.Add("@FK_PlantID", m.PlantId);
            h.Add("@ProductID", m.ProductId); h.Add("@OtherDetail", m.OtherDetail); h.Add("@st_Entity", m.EntityName); h.Add("@UniqueNumber", m.UniqueNumber);
            var (headerParams, _) = await FitToProcAsync(db, tx, "sp_update_Storage_Industrial_QuotationHeader_master", h);
            await db.ExecuteAsync($"[{S}].[sp_update_Storage_Industrial_QuotationHeader_master]", headerParams, tx, commandType: CommandType.StoredProcedure);
            // Saves the number even if the update procedure has no @UniqueNumber parameter.
            await db.ExecuteAsync(new CommandDefinition(
                $"UPDATE [{S}].[Storage_Industrial_QuotationHeader_Master] SET UniqueNumber=@number WHERE st_QuoteId=@quoteId",
                new { number = m.UniqueNumber, quoteId = m.QuoteId }, transaction: tx, cancellationToken: ct));

            await UpdateDetailAsync(db, tx, m, locationId, ct);
            await db.ExecuteAsync($"DELETE FROM [{S}].[Storage_Industrial_Quotation_master_location_wise] WHERE st_QuotationId=@id", new { id = m.QuotationId }, tx);
            await db.ExecuteAsync($"DELETE FROM [{S}].[Storage_Industrial_Claim_Exp] WHERE QuotationId=@id", new { id = m.QuotationId }, tx);
            await db.ExecuteAsync($"EXEC [{S}].[sp_delete_Storage_Industrial_Quotation_Addon_byQuotationId] @p0", new { p0 = m.QuotationId }, tx, commandType: CommandType.Text);
            await SaveAddonsAsync(db, tx, m.Addons, m.QuotationId, ct);
            await SaveLocationsAsync(db, tx, m, m.QuoteId, m.QuotationId, locationId, ct);
            await SaveClaimsAsync(db, tx, m.Claims, m.QuoteId, m.QuotationId, ct);
            await SaveDeductiblesAsync(db, tx, m, ct);
            await tx.CommitAsync(ct);
        }
        catch { await tx.RollbackAsync(ct); throw; }
    }

    //private async Task<long> InsertDetailAsync(SqlConnection db, IDbTransaction tx, StorageFireQuotationViewModel m, long quoteId, int locationId, CancellationToken ct)
    //{
    //    var p = DetailParams(m, quoteId, locationId);
    //    p.Add("@RETURN_VALUE", dbType: DbType.Int32, direction: ParameterDirection.ReturnValue);
    //    var (fit, dropped) = await FitToProcAsync(db, tx, "sp_insert_Storage_Industrial_Quotation_master", p);
    //    await db.ExecuteAsync($"[{S}].[sp_insert_Storage_Industrial_Quotation_master]", fit, tx, commandType: CommandType.StoredProcedure);
    //    var id = Convert.ToInt64(fit.Get<int>("@RETURN_VALUE"));
    //    if (id <= 0) throw new InvalidOperationException("Storage detail stored procedure did not return a valid QuotationId.");
    //    await WriteDroppedColumnsAsync(db, tx, "Storage_Industrial_Quotation_master", "st_QuotationId", id, dropped);
    //    return id;
    //}

    private async Task<long> InsertDetailAsync(
    SqlConnection db,
    IDbTransaction tx,
    StorageFireQuotationViewModel m,
    long quoteId,
    int locationId,
    CancellationToken ct)
    {
        var p = DetailParams(m, quoteId, locationId);

        p.Add("@RETURN_VALUE",
            dbType: DbType.Int32,
            direction: ParameterDirection.ReturnValue);

        var (fit, dropped) = await FitToProcAsync(
            db, tx,
            "sp_insert_Storage_Industrial_Quotation_master",
            p);

        await db.ExecuteAsync(
            $"[{S}].[sp_insert_Storage_Industrial_Quotation_master]",
            fit, tx,
            commandType: CommandType.StoredProcedure);

        var id = Convert.ToInt64(fit.Get<int>("@RETURN_VALUE"));

        if (id <= 0)
            throw new InvalidOperationException(
                "Storage detail stored procedure did not return a valid QuotationId.");

        await WriteDroppedColumnsAsync(
            db, tx,
            "Storage_Industrial_Quotation_master",
            "st_QuotationId",
            id,
            dropped);

        return id;
    }

    private async Task UpdateDetailAsync(SqlConnection db, IDbTransaction tx, StorageFireQuotationViewModel m, int locationId, CancellationToken ct)
    {
        var p = DetailParams(m, m.QuoteId, locationId);
        p.Add("@QuotationId", m.QuotationId); p.Add("@st_QuotationId", m.QuotationId);
        var (fit, dropped) = await FitToProcAsync(db, tx, "sp_update_Storage_Industrial_Quotation_master", p);
        await db.ExecuteAsync($"[{S}].[sp_update_Storage_Industrial_Quotation_master]", fit, tx, commandType: CommandType.StoredProcedure);
        await WriteDroppedColumnsAsync(db, tx, "Storage_Industrial_Quotation_master", "st_QuotationId", m.QuotationId, dropped);
    }

    private DynamicParameters DetailParams(StorageFireQuotationViewModel m, long quoteId, int locationId)
    {
        var p = new DynamicParameters();
        p.Add("@st_QuoteId", quoteId);
        p.Add("@st_Cdate", DateTime.Now);
        // Header row stores every location's value, comma separated (distinct, in location order).
        static string Csv(IEnumerable<string?> items) => string.Join(",", items
            .Select(x => (x ?? "").Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
        var locs = (m.Locations ?? []).OrderBy(l => l.LocationNo).ToList();
        var storageTypeCsv = locs.Count > 0 ? Csv(locs.Select(l => l.StorageType)) : (m.StorageType ?? "");
        var occupancyCsv = locs.Count > 0 ? Csv(locs.Select(l => l.Occupancy)) : (m.Occupancy ?? "");
        var occupancyIdCsv = locs.Count > 0 ? Csv(locs.Where(l => l.OccupancyId > 0).Select(l => l.OccupancyId.ToString())) : (m.OccupancyId > 0 ? m.OccupancyId.ToString() : "");
        p.Add("@st_StorageType", storageTypeCsv);
        p.Add("@st_Occupancy", occupancyCsv); p.Add("@st_ExpiringInsurer_Details", m.ExpiringInsurerDetails);
        p.Add("@st_Financier_Details", m.FinancierDetails); p.Add("@st_OccupancyId", 0);
        p.Add("@st_previous_policy", m.PreviousPolicyNumber); p.Add("@st_previous_policy_Date", Dt(m.PreviousPolicyDate) ?? DateTime.Today);
        p.Add("@st_Hypotication", m.Hypothecation); p.Add("@st_InceptionDate", Dt(m.InceptionDate) ?? DateTime.Today);
        p.Add("@st_ExpirtyDate", Dt(m.ExpiryDate) ?? DateTime.Today.AddDays(364)); p.Add("@st_ShortPeriodInsurance", m.ShortPeriodInsurance);
        p.Add("@st_Country", m.CountryId); p.Add("@st_State", m.StateId); p.Add("@st_City", m.DistrictId); p.Add("@st_Zone", m.Zone);
        p.Add("@st_InsuranceCompany", m.InsuranceCompanyId);
        p.Add("@st_Building_desc", m.BuildingDescription); p.Add("@st_Building_amount", m.BuildingAmount);
        p.Add("@st_PlantAndMachinery_desc", m.PlantAndMachineryDescription); p.Add("@st_PlantAndMachinery_amount", m.PlantAndMachineryAmount);
        p.Add("@st_StockAndPocess_desc", m.StockAndProcessDescription); p.Add("@st_StockAndPocess_amount", m.StockAndProcessAmount);
        p.Add("@st_Furniture_desc", m.FurnitureDescription); p.Add("@st_Furniture_amount", m.FurnitureAmount);
        p.Add("@st_OtherContents", m.OtherContentsDescription); p.Add("@st_OtherContents_amount", m.OtherContentsAmount);
        p.Add("@st_TotalSumInsured", m.TotalSumInsured); p.Add("@st_Risk_rate", m.RiskRate); p.Add("@st_Risk_premium", m.RiskPremium);
        p.Add("@st_Discount", m.Discount); p.Add("@st_Discount_premium", m.DiscountPremium);
        p.Add("@st_AfterDiscount_rate", m.AfterDiscountRate); p.Add("@st_AfterDiscount_premium", m.AfterDiscountPremium);
        p.Add("@st_Earthquake_isDisc", m.Earthquake); p.Add("@st_Earthquake_amount", m.EarthquakeAmount);
        p.Add("@st_Earthquake_rate", m.EarthquakeRate); p.Add("@st_Earthquake_Premium", m.EarthquakePremium);
        p.Add("@st_Stfi_isDisc", m.Stfi); p.Add("@st_Stfi_Amount", m.StfiAmount); p.Add("@st_Stfi_rate", m.StfiRate); p.Add("@st_Stfi_premium", m.StfiPremium);
        p.Add("@st_flop_isDisc", m.Flop); p.Add("@st_flop_agp", m.Agp); p.Add("@st_flop_process", m.Process);
        p.Add("@st_flop_period", m.Period); p.Add("@st_flop_rate", m.FlopRate); p.Add("@st_flop_premium", m.FlopPremium);
        p.Add("@st_flop_serviceTax", m.FlopServiceTax); p.Add("@st_flop_GrossPremium", m.FlopGrossPremium);
        p.Add("@st_NetPremium", m.NetPremium); p.Add("@st_Floter_rate", m.FloterRate); p.Add("@st_Floter_premium", m.FloterPremium);
        p.Add("@st_KC_LoadRate", m.KcLoadRate); p.Add("@st_KC_LoadPrem", m.KcLoadPremium); p.Add("@st_GrossPremium", m.GrossPremium);
        p.Add("@st_ServiceTax_rate", m.ServiceTaxRate); p.Add("@st_ServiceTax", m.ServiceTax); p.Add("@st_PayablePremium", m.PayablePremium);
        p.Add("@st_Short_Rate_Premium", m.ShortRatePremium); p.Add("@st_Short_Rate_GST_Premium", m.ShortGstPremium);
        p.Add("@st_sortPeriodPremium", m.ShortPremium); p.Add("@st_Clauses", string.Join(",", m.Clauses ?? []));
        p.Add("@st_Status", true); p.Add("@st_LocationFile", m.LocationFileName); p.Add("@Renew_Status", false);
        p.Add("@Renew_Date", null); p.Add("@FK_LocationID", locationId); p.Add("@st_SumInsuredSlab", m.SumInsuredSlab);
        p.Add("@st_CoverageDetails", m.CoverageDetails); p.Add("@st_Eq_Discount", m.EarthquakeDiscount);
        p.Add("@st_Stfi_Discount", m.StfiDiscount); p.Add("@PropPol_InceptionDate", Dt(m.ProposalPolicyInceptionDate));
        p.Add("@PropPol_ExpiryDate", Dt(m.ProposalPolicyExpiryDate)); p.Add("@Subject_Matter_Insured", m.SubjectMatterInsured);
        p.Add("@Coverage", m.Coverage); p.Add("@SpecialConditions", m.SpecialConditions); p.Add("@Notes", m.Notes);
        return p;
    }

    private async Task<(DynamicParameters fitted, Dictionary<string, object?> dropped)> FitToProcAsync(SqlConnection db, IDbTransaction tx, string proc, DynamicParameters source)
    {
        var declared = (await db.QueryAsync<string>(
            "SELECT REPLACE(name,'@','') FROM sys.parameters WHERE object_id=OBJECT_ID(@name) AND parameter_id>0",
            new { name = $"[{S}].[{proc}]" }, tx)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fit = new DynamicParameters(); var dropped = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in source.ParameterNames)
        {
            if (name.Equals("RETURN_VALUE", StringComparison.OrdinalIgnoreCase))
            { fit.Add("@RETURN_VALUE", dbType: DbType.Int32, direction: ParameterDirection.ReturnValue); continue; }
            var value = source.Get<object?>(name);
            if (declared.Count == 0 || declared.Contains(name)) fit.Add("@" + name, value);
            else dropped[name] = value;
        }
        return (fit, dropped);
    }

    private async Task WriteDroppedColumnsAsync(SqlConnection db, IDbTransaction tx, string table, string keyColumn, long key, Dictionary<string, object?> dropped)
    {
        if (dropped.Count == 0) return;
        var cols = (await db.QueryAsync<string>(
            "SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA=@schema AND TABLE_NAME=@table",
            new { schema = S, table }, tx)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var set = new List<string>(); var p = new DynamicParameters();
        foreach (var pair in dropped)
        {
            var col = pair.Key.TrimStart('@');
            if (!cols.Contains(col) || col.Equals(keyColumn, StringComparison.OrdinalIgnoreCase) || col.Equals("fk_st_QuoteId", StringComparison.OrdinalIgnoreCase)) continue;
            set.Add($"[{col}]=@p{set.Count}"); p.Add("@p" + (set.Count - 1), pair.Value);
        }
        if (set.Count == 0) return;
        p.Add("@key", key);
        await db.ExecuteAsync($"UPDATE [{S}].[{table}] SET {string.Join(",", set)} WHERE [{keyColumn}]=@key", p, tx);
    }

    private async Task SaveAddonsAsync(SqlConnection db, IDbTransaction tx, IEnumerable<StorageFireAddonViewModel>? addons, long quotationId, CancellationToken ct)
    {
        foreach (var a in addons ?? [])
        {
            if (!a.Selected || a.AddonId <= 0) continue;
            await db.ExecuteAsync(
                $"EXEC [{S}].[sp_insert_Storage_Industrial_Quotation_Addon_master] @p0,@p1,@p2,@p3,@p4,@p5,@p6",
                new { p0 = quotationId, p1 = a.AddonId, p2 = DateTime.Now, p3 = 0m, p4 = 0m, p5 = 0m, p6 = a.Value ?? "" },
                tx, commandType: CommandType.Text);
        }
    }

    private static async Task SaveDeductiblesAsync(SqlConnection db, IDbTransaction tx, StorageFireQuotationViewModel m, CancellationToken ct)
    {
        if (m.Deductibles is null) return;
        var posted = m.Deductibles
            .Select(x => new StorageFireDeductibleViewModel { DeductibleId = x.DeductibleId, Deductible = (x.Deductible ?? "").Trim(), DeductibleValue = (x.DeductibleValue ?? "").Trim() })
            .Where(x => x.Deductible.Length > 0 || x.DeductibleValue.Length > 0).ToList();
        var existing = (await db.QueryAsync<long>(new CommandDefinition(
            $"SELECT DeductibleID FROM [{S}].[{DeductibleTable}] WHERE QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module",
            new { quoteId = m.QuoteId, quotationId = m.QuotationId, module = DeductibleModuleName }, tx, cancellationToken: ct))).ToHashSet();
        var keep = new HashSet<long>();
        foreach (var d in posted)
        {
            if (d.DeductibleId > 0 && existing.Contains(d.DeductibleId) && keep.Add(d.DeductibleId))
                await db.ExecuteAsync(new CommandDefinition(
                    $"UPDATE [{S}].[{DeductibleTable}] SET Deductible=@Deductible, Deductible_Value=@DeductibleValue WHERE DeductibleID=@DeductibleId AND QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module",
                    new { d.Deductible, d.DeductibleValue, d.DeductibleId, quoteId = m.QuoteId, quotationId = m.QuotationId, module = DeductibleModuleName }, tx, cancellationToken: ct));
            else
            {
                d.DeductibleId = await db.ExecuteScalarAsync<long>(new CommandDefinition(
                    $"INSERT INTO [{S}].[{DeductibleTable}](QuoteID,QuotationID,Deductible,Deductible_Value,Module_Name) VALUES(@quoteId,@quotationId,@Deductible,@DeductibleValue,@module); SELECT CAST(SCOPE_IDENTITY() AS BIGINT);",
                    new { quoteId = m.QuoteId, quotationId = m.QuotationId, d.Deductible, d.DeductibleValue, module = DeductibleModuleName }, tx, cancellationToken: ct));
                keep.Add(d.DeductibleId);
            }
        }
        foreach (var stale in existing.Where(id => !keep.Contains(id)))
            await db.ExecuteAsync(new CommandDefinition(
                $"DELETE FROM [{S}].[{DeductibleTable}] WHERE DeductibleID=@stale AND QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module",
                new { stale, quoteId = m.QuoteId, quotationId = m.QuotationId, module = DeductibleModuleName }, tx, cancellationToken: ct));
        m.Deductibles = posted;
    }

    private async Task SaveLocationsAsync(SqlConnection db, IDbTransaction tx, StorageFireQuotationViewModel m, long quoteId, long quotationId, int locationId, CancellationToken ct)
    {
        foreach (var l in m.Locations ?? [])
        {
            var p = new DynamicParameters();
            p.Add("@st_QuotationId", quotationId); p.Add("@st_QuoteId", quoteId);
            p.Add("@st_Location", l.LocationNo.ToString()); p.Add("@st_Listed_Entity", l.ListedEntity ?? m.EntityName);
            p.Add("@st_Co_Code", l.CompanyCode ?? ""); p.Add("@st_Insured_Name", l.InsuredName ?? m.InsuredName);
            p.Add("@st_InsuranceCompany", l.InsuranceCompanyId > 0 ? l.InsuranceCompanyId : m.InsuranceCompanyId);
            p.Add("@Address", l.Address ?? l.InsuredAddress); p.Add("@st_Mobile", l.Mobile ?? m.Mobile); p.Add("@st_EmailID", l.Email ?? m.Email);
            p.Add("@st_Cdate", DateTime.Now); p.Add("@st_StorageType", l.StorageType ?? l.Process ?? ""); p.Add("@st_Occupancy", l.Occupancy ?? "");
            p.Add("@st_OccupancyId", l.OccupancyId); p.Add("@st_previous_policy", l.PreviousPolicyNumber ?? m.PreviousPolicyNumber);
            p.Add("@st_previous_policy_Date", Dt(l.PreviousPolicyDate) ?? Dt(m.PreviousPolicyDate) ?? DateTime.Today);
            p.Add("@st_Hypotication", l.Hypothecation ?? m.Hypothecation);
            p.Add("@st_InceptionDate", Dt(l.InceptionDate) ?? Dt(m.InceptionDate) ?? DateTime.Today);
            p.Add("@st_ExpirtyDate", Dt(l.ExpiryDate) ?? Dt(m.ExpiryDate) ?? DateTime.Today.AddDays(364));
            p.Add("@st_ShortPeriodInsurance", l.ShortPeriodInsurance); p.Add("@st_Country", l.CountryId);
            p.Add("@st_State", l.StateId); p.Add("@st_City", l.DistrictId); p.Add("@st_Zone", l.Zone ?? "");
            p.Add("@FK_LocationID", locationId);
            p.Add("@st_Building_desc", l.BuildingDescription ?? ""); p.Add("@st_Building_amount", l.BuildingAmount);
            p.Add("@st_PlantAndMachinery_desc", l.PlantAndMachineryDescription ?? ""); p.Add("@st_PlantAndMachinery_amount", l.PlantAndMachineryAmount);
            p.Add("@st_StockAndPocess_desc", l.StockAndProcessDescription ?? ""); p.Add("@st_StockAndPocess_amount", l.StockAndProcessAmount);
            p.Add("@st_Furniture_desc", l.FurnitureDescription ?? ""); p.Add("@st_Furniture_amount", l.FurnitureAmount);
            var extraContents = (l.ExtraContents ?? []).Where(x => !string.IsNullOrWhiteSpace(x.Description) || x.Amount > 0).ToList();
            p.Add("@st_OtherContents", StoreOtherContents(l.OtherContentsDescription, extraContents));
            p.Add("@st_OtherContents_amount", l.OtherContentsAmount + extraContents.Sum(x => x.Amount));
            p.Add("@st_TotalSumInsured", l.TotalSumInsured); p.Add("@st_Risk_rate", l.RiskRate); p.Add("@st_Risk_premium", l.RiskPremium);
            p.Add("@st_Discount", l.Discount); p.Add("@st_Discount_premium", l.DiscountPremium);
            p.Add("@st_AfterDiscount_rate", l.AfterDiscountRate); p.Add("@st_AfterDiscount_premium", l.AfterDiscountPremium);
            p.Add("@st_Earthquake_isDisc", l.Earthquake); p.Add("@st_Earthquake_amount", l.EarthquakeAmount);
            p.Add("@st_Earthquake_rate", l.EarthquakeRate); p.Add("@st_Earthquake_Premium", l.EarthquakePremium);
            p.Add("@st_Stfi_isDisc", l.Stfi); p.Add("@st_Stfi_Amount", l.StfiAmount); p.Add("@st_Stfi_rate", l.StfiRate); p.Add("@st_Stfi_premium", l.StfiPremium);
            p.Add("@st_flop_isDisc", l.Flop); p.Add("@st_flop_agp", l.Agp); p.Add("@st_flop_process", l.Process ?? "0");
            p.Add("@st_flop_period", l.Period); p.Add("@st_flop_rate", l.FlopRate); p.Add("@st_flop_premium", l.FlopPremium);
            p.Add("@st_flop_serviceTax", l.FlopServiceTax); p.Add("@st_flop_GrossPremium", l.FlopGrossPremium);
            p.Add("@st_NetPremium", l.NetPremium); p.Add("@st_Floter_rate", l.FloterRate); p.Add("@st_Floter_premium", l.FloterPremium);
            p.Add("@st_KC_LoadRate", l.KcLoadRate); p.Add("@st_KC_LoadPrem", l.KcLoadPremium); p.Add("@st_GrossPremium", l.GrossPremium);
            p.Add("@st_ServiceTax_rate", l.ServiceTaxRate); p.Add("@st_ServiceTax", l.ServiceTax); p.Add("@st_PayablePremium", l.PayablePremium);
            p.Add("@st_Short_Rate_Premium", l.ShortRatePremium); p.Add("@st_Short_Rate_GST_Premium", l.ShortGstPremium);
            p.Add("@st_sortPeriodPremium", l.ShortPremium); p.Add("@st_Clauses", string.Join(",", m.Clauses ?? []));
            p.Add("@st_Status", true); p.Add("@st_LocationFile", m.LocationFileName ?? "");
            p.Add("@st_SumInsuredSlab", m.SumInsuredSlab ?? ""); p.Add("@st_CoverageDetails", m.CoverageDetails ?? "");
            p.Add("@st_Eq_Discount", l.EarthquakeDiscount); p.Add("@st_Stfi_Discount", l.StfiDiscount);
            p.Add("@PropPol_InceptionDate", Dt(m.ProposalPolicyInceptionDate)); p.Add("@PropPol_ExpiryDate", Dt(m.ProposalPolicyExpiryDate));
            p.Add("@Subject_Matter_Insured", m.SubjectMatterInsured ?? ""); p.Add("@Coverage", m.Coverage ?? "");
            p.Add("@SpecialConditions", m.SpecialConditions ?? ""); p.Add("@Notes", m.Notes ?? "");
            await db.ExecuteAsync($@"INSERT INTO [{S}].[Storage_Industrial_Quotation_master_location_wise]
(st_QuotationId,st_QuoteId,st_Location,st_Listed_Entity,st_Co_Code,st_Insured_Name,st_InsuranceCompany,Address,st_Mobile,st_EmailID,st_Cdate,st_StorageType,st_Occupancy,st_OccupancyId,st_previous_policy,st_previous_policy_Date,st_Hypotication,st_InceptionDate,st_ExpirtyDate,st_ShortPeriodInsurance,st_Country,st_State,st_City,st_Zone,FK_LocationID,st_Building_desc,st_Building_amount,st_PlantAndMachinery_desc,st_PlantAndMachinery_amount,st_StockAndPocess_desc,st_StockAndPocess_amount,st_Furniture_desc,st_Furniture_amount,st_OtherContents,st_OtherContents_amount,st_TotalSumInsured,st_Risk_rate,st_Risk_premium,st_Discount,st_Discount_premium,st_AfterDiscount_rate,st_AfterDiscount_premium,st_Earthquake_isDisc,st_Earthquake_amount,st_Earthquake_rate,st_Earthquake_Premium,st_Stfi_isDisc,st_Stfi_Amount,st_Stfi_rate,st_Stfi_premium,st_flop_isDisc,st_flop_agp,st_flop_process,st_flop_period,st_flop_rate,st_flop_premium,st_flop_serviceTax,st_flop_GrossPremium,st_NetPremium,st_Floter_rate,st_Floter_premium,st_KC_LoadRate,st_KC_LoadPrem,st_GrossPremium,st_ServiceTax_rate,st_ServiceTax,st_PayablePremium,st_Short_Rate_Premium,st_Short_Rate_GST_Premium,st_sortPeriodPremium,st_Clauses,st_Status,st_LocationFile,st_SumInsuredSlab,st_CoverageDetails,st_Eq_Discount,st_Stfi_Discount,PropPol_InceptionDate,PropPol_ExpiryDate,Subject_Matter_Insured,Coverage,SpecialConditions,Notes)
VALUES
(@st_QuotationId,@st_QuoteId,@st_Location,@st_Listed_Entity,@st_Co_Code,@st_Insured_Name,@st_InsuranceCompany,@Address,@st_Mobile,@st_EmailID,@st_Cdate,@st_StorageType,@st_Occupancy,@st_OccupancyId,@st_previous_policy,@st_previous_policy_Date,@st_Hypotication,@st_InceptionDate,@st_ExpirtyDate,@st_ShortPeriodInsurance,@st_Country,@st_State,@st_City,@st_Zone,@FK_LocationID,@st_Building_desc,@st_Building_amount,@st_PlantAndMachinery_desc,@st_PlantAndMachinery_amount,@st_StockAndPocess_desc,@st_StockAndPocess_amount,@st_Furniture_desc,@st_Furniture_amount,@st_OtherContents,@st_OtherContents_amount,@st_TotalSumInsured,@st_Risk_rate,@st_Risk_premium,@st_Discount,@st_Discount_premium,@st_AfterDiscount_rate,@st_AfterDiscount_premium,@st_Earthquake_isDisc,@st_Earthquake_amount,@st_Earthquake_rate,@st_Earthquake_Premium,@st_Stfi_isDisc,@st_Stfi_Amount,@st_Stfi_rate,@st_Stfi_premium,@st_flop_isDisc,@st_flop_agp,@st_flop_process,@st_flop_period,@st_flop_rate,@st_flop_premium,@st_flop_serviceTax,@st_flop_GrossPremium,@st_NetPremium,@st_Floter_rate,@st_Floter_premium,@st_KC_LoadRate,@st_KC_LoadPrem,@st_GrossPremium,@st_ServiceTax_rate,@st_ServiceTax,@st_PayablePremium,@st_Short_Rate_Premium,@st_Short_Rate_GST_Premium,@st_sortPeriodPremium,@st_Clauses,@st_Status,@st_LocationFile,@st_SumInsuredSlab,@st_CoverageDetails,@st_Eq_Discount,@st_Stfi_Discount,@PropPol_InceptionDate,@PropPol_ExpiryDate,@Subject_Matter_Insured,@Coverage,@SpecialConditions,@Notes)", p, tx);
        }
    }

    private async Task SaveClaimsAsync(SqlConnection db, IDbTransaction tx, IEnumerable<StorageFireClaimViewModel>? claims, long quoteId, long quotationId, CancellationToken ct)
    {
        foreach (var c in claims ?? [])
            await db.ExecuteAsync($@"INSERT INTO [{S}].[Storage_Industrial_Claim_Exp]
(QuotationId,QuoteId,Company_Name,Year,Line_of_Business,Premium_bef_GST,Claim_Paid,Claim_Outstanding,Incurred_Claims,Claims_Ratio,Remarks)
VALUES(@QuotationId,@QuoteId,@Company_Name,@Year,@Line_of_Business,@Premium_bef_GST,@Claim_Paid,@Claim_Outstanding,@Incurred_Claims,@Claims_Ratio,@Remarks)",
                new { QuotationId = quotationId, QuoteId = quoteId, Company_Name = c.CompanyName, Year = c.Year, Line_of_Business = c.LineOfBusiness,
                    Premium_bef_GST = c.PremiumBeforeGst, Claim_Paid = c.ClaimPaid, Claim_Outstanding = c.ClaimOutstanding,
                    Incurred_Claims = c.IncurredClaims, Claims_Ratio = c.ClaimsRatio, Remarks = c.Remarks }, tx);
    }

    public async Task<StorageFireQuotationViewModel?> GetAsync(long quoteId, long quotationId, CancellationToken ct)
    {
        if (quoteId <= 0 || quotationId <= 0) return null;

        await using var db = Conn();
        // Read the exact saved detail row by both keys. This avoids relying on a
        // procedure name/signature that differs between the legacy and MVC projects.
        var r = await db.QueryFirstOrDefaultAsync(new CommandDefinition(
            $"SELECT TOP (1) * FROM [{S}].[Storage_Industrial_Quotation_master] WHERE st_QuotationId=@quotationId AND st_QuoteId=@quoteId",
            new { quoteId, quotationId }, cancellationToken: ct));
        if (r == null) return null;

        var locRows = await db.QueryAsync(new CommandDefinition(
            $"SELECT * FROM [{S}].[Storage_Industrial_Quotation_master_location_wise] WHERE st_QuotationId=@quotationId AND st_QuoteId=@quoteId ORDER BY st_Location_Wise_ID",
            new { quoteId, quotationId }, cancellationToken: ct));
        var header = await db.QueryFirstOrDefaultAsync(new CommandDefinition(
            $"SELECT TOP (1) * FROM [{S}].[Storage_Industrial_QuotationHeader_Master] WHERE st_QuoteId=@quoteId",
            new { quoteId }, cancellationToken: ct));

        var m = new StorageFireQuotationViewModel
        {
            QuoteId = quoteId, QuotationId = quotationId, ProductId = Int(V(r,"ProductID")),
            InsuredName = Str(V(r,"st_InsuredName")), UniqueNumber = Str(V(r,"UniqueNumber")),
            ClientType = Str(V(r,"st_clientType")), Email = Str(V(r,"st_EmailID")), Mobile = Str(V(r,"st_Mobile")),
            InsuredAddress = Str(V(r,"st_Address")), EntityName = Str(V(r,"st_Entity")), Occupancy = Str(V(r,"st_Occupancy")),
            OccupancyId = Lng(V(r,"st_OccupancyId")), InsuranceCompanyId = Lng(V(r,"st_InsuranceCompany")),
            PreviousPolicyNumber = Str(V(r,"st_previous_policy")), PreviousPolicyDate = DateVal(V(r,"st_previous_policy_Date")),
            InceptionDate = DateVal(V(r,"st_InceptionDate")), ExpiryDate = DateVal(V(r,"st_ExpirtyDate")),
            PreviousPolicyExpiryDate = DateVal(V(r,"PreviousPolicyExpiryDate")),
            CountryId = Int(V(r,"st_Country")), StateId = Int(V(r,"st_State")), DistrictId = Int(V(r,"st_City")), Zone = Str(V(r,"st_Zone")),
            BuildingDescription = Str(V(r,"st_Building_desc")), BuildingAmount = Dec(V(r,"st_Building_amount")),
            PlantAndMachineryDescription = Str(V(r,"st_PlantAndMachinery_desc")), PlantAndMachineryAmount = Dec(V(r,"st_PlantAndMachinery_amount")),
            StockAndProcessDescription = Str(V(r,"st_StockAndPocess_desc")), StockAndProcessAmount = Dec(V(r,"st_StockAndPocess_amount")),
            FurnitureDescription = Str(V(r,"st_Furniture_desc")), FurnitureAmount = Dec(V(r,"st_Furniture_amount")),
            OtherContentsDescription = Str(V(r,"st_OtherContents")), OtherContentsAmount = Dec(V(r,"st_OtherContents_amount")),
            TotalSumInsured = Dec(V(r,"st_TotalSumInsured")), RiskRate = Dec(V(r,"st_Risk_rate")), RiskPremium = Dec(V(r,"st_Risk_premium")),
            Discount = Dec(V(r,"st_Discount")), DiscountPremium = Dec(V(r,"st_Discount_premium")),
            AfterDiscountRate = Dec(V(r,"st_AfterDiscount_rate")), AfterDiscountPremium = Dec(V(r,"st_AfterDiscount_premium")),
            Earthquake = Bool(V(r,"st_Earthquake_isDisc")), EarthquakeAmount = Dec(V(r,"st_Earthquake_amount")),
            EarthquakeRate = Dec(V(r,"st_Earthquake_rate")), EarthquakePremium = Dec(V(r,"st_Earthquake_Premium")),
            EarthquakeDiscount = Dec(V(r,"st_Eq_Discount")), Stfi = Bool(V(r,"st_Stfi_isDisc")), StfiAmount = Dec(V(r,"st_Stfi_Amount")),
            StfiRate = Dec(V(r,"st_Stfi_rate")), StfiPremium = Dec(V(r,"st_Stfi_premium")), StfiDiscount = Dec(V(r,"st_Stfi_Discount")),
            Flop = Bool(V(r,"st_flop_isDisc")), Agp = Dec(V(r,"st_flop_agp")), Process = Str(V(r,"st_flop_process")),
            Period = Int(V(r,"st_flop_period")), FlopRate = Dec(V(r,"st_flop_rate")), FlopPremium = Dec(V(r,"st_flop_premium")),
            FlopServiceTax = Dec(V(r,"st_flop_serviceTax")), FlopGrossPremium = Dec(V(r,"st_flop_GrossPremium")),
            NetPremium = Dec(V(r,"st_NetPremium")), FloterRate = Dec(V(r,"st_Floter_rate")), FloterPremium = Dec(V(r,"st_Floter_premium")), IsFloterPremium = Dec(V(r,"st_Floter_rate")) > 0 || Dec(V(r,"st_Floter_premium")) > 0,
            KcLoadRate = Dec(V(r,"st_KC_LoadRate")), KcLoadPremium = Dec(V(r,"st_KC_LoadPrem")), GrossPremium = Dec(V(r,"st_GrossPremium")),
            ServiceTaxRate = Dec(V(r,"st_ServiceTax_rate")), ServiceTax = Dec(V(r,"st_ServiceTax")), PayablePremium = Dec(V(r,"st_PayablePremium")),
            ShortRatePremium = Dec(V(r,"st_Short_Rate_Premium")), ShortGstPremium = Dec(V(r,"st_Short_Rate_GST_Premium")),
            ShortPremium = Dec(V(r,"st_sortPeriodPremium")), ClausesCsv = Str(V(r,"st_Clauses")),
            SumInsuredSlab = Str(V(r,"st_SumInsuredSlab")), CoverageDetails = Str(V(r,"st_CoverageDetails")),
            SubjectMatterInsured = Str(V(r,"Subject_Matter_Insured")), Coverage = Str(V(r,"Coverage")),
            SpecialConditions = Str(V(r,"SpecialConditions")), Notes = Str(V(r,"Notes")),
            Hypothecation = Str(V(r,"st_Hypotication")), ExpiringInsurerDetails = Str(V(r,"st_ExpiringInsurer_Details")),
            FinancierDetails = Str(V(r,"st_Financier_Details")), ProposalPolicyInceptionDate = DateVal(V(r,"PropPol_InceptionDate")),
            ProposalPolicyExpiryDate = DateVal(V(r,"PropPol_ExpiryDate")), LocationFileName = Str(V(r,"st_LocationFile"))
        };

        // Header-level values are stored separately from the quotation detail row.
        if (header != null)
        {
            m.InsuredName = Str(V(header, "st_InsuredName"));
            m.UniqueNumber = Str(V(header, "UniqueNumber"));
            m.EntityName = Str(V(header, "st_Entity"));
            m.ClientType = Str(V(header, "st_clientType"));
            m.Email = Str(V(header, "st_EmailID"));
            m.Mobile = Str(V(header, "st_Mobile"));
            m.InsuredAddress = Str(V(header, "st_Address"));
            m.ProductId = Int(V(header, "ProductID"));
            m.Intermediary = Str(V(header, "st_IntermediatryName"));
            m.OtherDetail = Str(V(header, "OtherDetail"));
        }

        m.Clauses = m.ClausesCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

        m.Locations = locRows.Select(x =>
        {
            (string Description, decimal Amount, List<StorageFireExtraContentViewModel> ExtraContents) otherContents =
            RestoreOtherContents(Str(V(x, "st_OtherContents")), Dec(V(x, "st_OtherContents_amount")));
            return new StorageFireLocationViewModel
            {
                LocationWiseId = Lng(V(x,"st_Location_Wise_ID")), LocationNo = Int(V(x,"st_Location")),
                ListedEntity = Str(V(x,"st_Listed_Entity")), CompanyCode = Str(V(x,"st_Co_Code")),
                InsuredName = Str(V(x,"st_Insured_Name")), InsuranceCompanyId = Lng(V(x,"st_InsuranceCompany")),
                Address = Str(V(x,"Address")), InsuredAddress = Str(V(x,"Address")), Mobile = Str(V(x,"st_Mobile")), Email = Str(V(x,"st_EmailID")),
                StorageType = Str(V(x,"st_StorageType")), Occupancy = Str(V(x,"st_Occupancy")), OccupancyId = Lng(V(x,"st_OccupancyId")),
                PreviousPolicyNumber = Str(V(x,"st_previous_policy")), PreviousPolicyDate = DateVal(V(x,"st_previous_policy_Date")),
                Hypothecation = Str(V(x,"st_Hypotication")), InceptionDate = DateVal(V(x,"st_InceptionDate")), ExpiryDate = DateVal(V(x,"st_ExpirtyDate")),
                ShortPeriodInsurance = Int(V(x,"st_ShortPeriodInsurance")), CountryId = Int(V(x,"st_Country")), StateId = Int(V(x,"st_State")),
                DistrictId = Int(V(x,"st_City")), Zone = Str(V(x,"st_Zone")), BuildingDescription = Str(V(x,"st_Building_desc")),
                BuildingAmount = Dec(V(x,"st_Building_amount")), PlantAndMachineryDescription = Str(V(x,"st_PlantAndMachinery_desc")),
                PlantAndMachineryAmount = Dec(V(x,"st_PlantAndMachinery_amount")), StockAndProcessDescription = Str(V(x,"st_StockAndPocess_desc")),
                StockAndProcessAmount = Dec(V(x,"st_StockAndPocess_amount")), FurnitureDescription = Str(V(x,"st_Furniture_desc")),
                FurnitureAmount = Dec(V(x,"st_Furniture_amount")), OtherContentsDescription = otherContents.Description,
                OtherContentsAmount = otherContents.Amount, ExtraContents = otherContents.ExtraContents, TotalSumInsured = Dec(V(x,"st_TotalSumInsured")),
                RiskRate = Dec(V(x,"st_Risk_rate")), RiskPremium = Dec(V(x,"st_Risk_premium")), Discount = Dec(V(x,"st_Discount")),
                DiscountPremium = Dec(V(x,"st_Discount_premium")), AfterDiscountRate = Dec(V(x,"st_AfterDiscount_rate")),
                AfterDiscountPremium = Dec(V(x,"st_AfterDiscount_premium")), Earthquake = Bool(V(x,"st_Earthquake_isDisc")),
                EarthquakeAmount = Dec(V(x,"st_Earthquake_amount")), EarthquakeRate = Dec(V(x,"st_Earthquake_rate")),
                EarthquakePremium = Dec(V(x,"st_Earthquake_Premium")), EarthquakeDiscount = Dec(V(x,"st_Eq_Discount")),
                Stfi = Bool(V(x,"st_Stfi_isDisc")), StfiAmount = Dec(V(x,"st_Stfi_Amount")), StfiRate = Dec(V(x,"st_Stfi_rate")),
                StfiPremium = Dec(V(x,"st_Stfi_premium")), StfiDiscount = Dec(V(x,"st_Stfi_Discount")), Flop = Bool(V(x,"st_flop_isDisc")),
                Agp = Dec(V(x,"st_flop_agp")), Process = Str(V(x,"st_flop_process")), Period = Int(V(x,"st_flop_period")),
                FlopRate = Dec(V(x,"st_flop_rate")), FlopPremium = Dec(V(x,"st_flop_premium")), FlopServiceTax = Dec(V(x,"st_flop_serviceTax")),
                FlopGrossPremium = Dec(V(x,"st_flop_GrossPremium")), NetPremium = Dec(V(x,"st_NetPremium")),
                FloterRate = Dec(V(x,"st_Floter_rate")), FloterPremium = Dec(V(x,"st_Floter_premium")), KcLoadRate = Dec(V(x,"st_KC_LoadRate")),
                KcLoadPremium = Dec(V(x,"st_KC_LoadPrem")), GrossPremium = Dec(V(x,"st_GrossPremium")), ServiceTaxRate = Dec(V(x,"st_ServiceTax_rate")),
                ServiceTax = Dec(V(x,"st_ServiceTax")), PayablePremium = Dec(V(x,"st_PayablePremium")), ClausesCsv = Str(V(x,"st_Clauses")),
                SumInsuredSlab = Str(V(x,"st_SumInsuredSlab")), CoverageDetails = Str(V(x,"st_CoverageDetails")),
                SubjectMatterInsured = Str(V(x,"Subject_Matter_Insured")), Coverage = Str(V(x,"Coverage")),
                SpecialConditions = Str(V(x,"SpecialConditions")), Notes = Str(V(x,"Notes"))
            };
        }).ToList();

        if (m.Locations.Count > 0)
        {
            if (string.IsNullOrWhiteSpace(m.SpecialConditions)) m.SpecialConditions = m.Locations[0].SpecialConditions;
            if (string.IsNullOrWhiteSpace(m.Notes)) m.Notes = m.Locations[0].Notes;
            if (string.IsNullOrWhiteSpace(m.EntityName)) m.EntityName = m.Locations[0].ListedEntity;
            m.SelectedCompanyCodes = string.Join(",", m.Locations.Select(x => x.CompanyCode)
                .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase));
        }

        var claimRows = await db.QueryAsync(new CommandDefinition($"SELECT * FROM [{S}].[Storage_Industrial_Claim_Exp] WHERE QuotationId=@quotationId ORDER BY Storage_Industrial_Claim_Exp_Id", new { quotationId }, cancellationToken: ct));
        m.Claims = claimRows.Select(x => new StorageFireClaimViewModel
        {
            ClaimId = Lng(V(x,"Storage_Industrial_Claim_Exp_Id")), CompanyName = Str(V(x,"Company_Name")), Year = Str(V(x,"Year")),
            LineOfBusiness = Str(V(x,"Line_of_Business")), PremiumBeforeGst = Dec(V(x,"Premium_bef_GST")), ClaimPaid = Dec(V(x,"Claim_Paid")),
            ClaimOutstanding = Dec(V(x,"Claim_Outstanding")), IncurredClaims = Dec(V(x,"Incurred_Claims")), ClaimsRatio = Dec(V(x,"Claims_Ratio")), Remarks = Str(V(x,"Remarks"))
        }).ToList();

        var addonRows = await db.QueryAsync(new CommandDefinition($"EXEC [{S}].[sp_get_Storage_Industrial_Quotation_Addons_byQuotationId] @p0", new { p0 = quotationId }, cancellationToken: ct));
        m.Addons = addonRows.Select(x => new StorageFireAddonViewModel
        {
            AddonId = Int(V(x,"st_AddonId")), AddonName = Str(V(x,"fire_AddonName")),
            Value = Str(V(x,"st_Addon_Value")), Rate = Dec(V(x,"st_Addon_rate")),
            Amount = Dec(V(x,"st_Addon_Amount")), Selected = true
        }).ToList();
        m.Deductibles = (await db.QueryAsync<StorageFireDeductibleViewModel>(new CommandDefinition(
            $"SELECT DeductibleID AS DeductibleId, ISNULL(Deductible,'') AS Deductible, ISNULL(Deductible_Value,'') AS DeductibleValue FROM [{S}].[{DeductibleTable}] WHERE QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module ORDER BY DeductibleID",
            new { quoteId, quotationId, module = DeductibleModuleName }, cancellationToken: ct))).ToList();
        return m;
    }

    // ------------------------------------------------------------------
    // Generate Slip lookups (read-only; does not affect save / update / edit)
    // Same masters the IAR slip uses, but the Storage versions of them.
    // ------------------------------------------------------------------
    public async Task<StorageFireSlipLookups> GetSlipLookupsAsync(CancellationToken ct)
    {
        var result = new StorageFireSlipLookups();
        await using var db = Conn();
        await db.OpenAsync(ct);

        var addons = await db.QueryAsync(new CommandDefinition(
            $"EXEC [{S}].[sp_getAll_Storage_Addon_Master]", commandTimeout: 60, cancellationToken: ct));
        foreach (var a in addons)
        {
            var id = Str(V(a, "fire_AddonId")).Trim();
            var name = Str(V(a, "fire_AddonName")).Trim();
            if (id != "" && name != "") result.AddonNames[id] = name;
        }

        var clauses = await db.QueryAsync(new CommandDefinition(
            $"EXEC [{S}].[sp_getAll_fire_Clauses_master]", commandTimeout: 60, cancellationToken: ct));
        foreach (var c in clauses)
        {
            var id = Str(V(c, "fire_ClauseId")).Trim();
            var name = Str(V(c, "fire_ClauseName")).Trim();
            if (id != "" && name != "") result.ClauseNames[id] = name;
        }
        return result;
    }

    private static string DateVal(object? v) => v is DateTime d ? d.ToString("yyyy-MM-dd") : DateTime.TryParse(Str(v), out var x) ? x.ToString("yyyy-MM-dd") : "";
    //public async Task<IReadOnlyList<dynamic>> ListAsync(long loginId, int loginType, bool status, int locationId, CancellationToken ct)
    //{
    //    await using var db = Conn();
    //    await db.OpenAsync(ct);

    //    // Keep the legacy Storage list procedure for its permission, creator and placement-slip fields.
    //    var rows = (await db.QueryAsync(new CommandDefinition(
    //        $"EXEC [{S}].[sp_getAll_Storage_Industrial_QuotationHeader] @p1,@p2,@p3,@p4,@p5,@p6",
    //        new { p1 = loginId, p2 = loginType, p3 = status, p4 = 1, p5 = 50000, p6 = locationId },
    //        commandType: CommandType.Text, cancellationToken: ct))).ToList();

    //    if (rows.Count == 0) return rows;

    //    // The legacy procedure may not return the newer UniqueNumber / premium columns.
    //    // Re-read those display fields from the Storage header and quotation tables.
    //    var quoteIds = rows.Select(x => Lng(VAny(x, "st_QuoteId", "QuoteId", "QuoteID")))
    //                       .Where(x => x > 0).Distinct().ToArray();
    //    if (quoteIds.Length == 0) return rows;

    //    var displayRows = await db.QueryAsync(new CommandDefinition($@"
    //        SELECT
    //            h.st_QuoteId AS QuoteId,
    //            h.UniqueNumber AS UniqueNumber,
    //            h.st_Cdate AS GenerateDate,
    //            h.st_InsuredName AS InsuredName,
    //            d.st_Occupancy AS Occupancy,
    //            d.st_PayablePremium AS PayablePremium
    //        FROM [{S}].[Storage_Industrial_QuotationHeader_Master] h
    //        OUTER APPLY
    //        (
    //            SELECT TOP (1)
    //                q.st_Occupancy,
    //                q.st_PayablePremium
    //            FROM [{S}].[Storage_Industrial_Quotation_master] q
    //            WHERE q.st_QuoteId = h.st_QuoteId
    //            ORDER BY q.st_Cdate DESC, q.st_QuotationId DESC
    //        ) d
    //        WHERE h.st_QuoteId IN @QuoteIds
    //        ", new { QuoteIds = quoteIds }, cancellationToken: ct));

    //    var byQuote = new Dictionary<long, IDictionary<string, object?>>();

    //    foreach (var item in displayRows)
    //    {
    //        if (item is IDictionary<string, object?> row)
    //        {
    //            var id = Lng(V(row, "QuoteId"));
    //            byQuote[id] = row;
    //        }
    //    }

    //    var result = new List<IDictionary<string, object?>>(rows.Count);

    //    foreach (var row in rows)
    //    {
    //        var id = Lng(VAny(row, "st_QuoteId", "QuoteId", "QuoteID"));
    //        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
    //        if (row is IDictionary<string, object> source)
    //            foreach (var pair in source) values[pair.Key] = pair.Value;
    //        else if (row != null)
    //            foreach (var prop in row.GetType().GetProperties())
    //                values[prop.Name] = prop.GetValue(row);

    //        if (byQuote.TryGetValue(id, out IDictionary<string, object?>? display))
    //        {
    //            values["UniqueNumber"] = V(display, "UniqueNumber");
    //            values["st_Cdate"] = V(display, "st_Cdate");
    //            values["st_insuredName"] = V(display, "st_insuredName");
    //            values["st_occupancy"] = V(display, "st_occupancy");
    //            values["st_PayablePremium"] = V(display, "st_PayablePremium");
    //        }
    //        result.Add(values);
    //    }

    //    // Newest quotations first; preserve the legacy status/creator columns.
    //    return result
    //        .GroupBy(x => Lng(x.TryGetValue("st_QuoteId", out var idValue) ? idValue :
    //                           x.TryGetValue("QuoteId", out var qValue) ? qValue : 0))
    //        .Select(g => g.First())
    //        .OrderByDescending(x => x.TryGetValue("st_Cdate", out var dateValue) ? dateValue : null)
    //        .Cast<dynamic>()
    //        .ToList();
    //}


    // ---- helpers (put once in the repository class) ----
    static Dictionary<string, object?> ToDict(object? row)
    {
        var d = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (row is IDictionary<string, object> src)
            foreach (var kv in src) d[kv.Key] = kv.Value is DBNull ? null : kv.Value;
        else if (row != null)
            foreach (var p in row.GetType().GetProperties()) d[p.Name] = p.GetValue(row);
        return d;
    }
    static object? V(IDictionary<string, object?> d, params string[] keys)
    {
        foreach (var k in keys) if (d.TryGetValue(k, out var v) && v != null && v is not DBNull) return v;
        return null;
    }
    //static long Lng(object? v) => v != null && long.TryParse(Convert.ToString(v), out var n) ? n : 0;
    static DateTime? Dte(object? v) => v is DateTime d ? d : (DateTime.TryParse(Convert.ToString(v), out var p) ? p : null);

    public async Task<IReadOnlyList<dynamic>> ListAsync(long loginId, int loginType, bool status, int locationId, CancellationToken ct)
    {
        await using var db = Conn();
        await db.OpenAsync(ct);

        // 1) legacy procedure: permission, creator, placement-slip columns
        var spRows = (await db.QueryAsync(new CommandDefinition(
            $"EXEC [{S}].[sp_getAll_Storage_Industrial_QuotationHeader] @p1,@p2,@p3,@p4,@p5,@p6",
            new { p1 = loginId, p2 = loginType, p3 = status, p4 = 1, p5 = 50000, p6 = locationId },
            cancellationToken: ct))).Select(ToDict).ToList();

        if (spRows.Count == 0) return new List<dynamic>();

        var quoteIds = spRows.Select(r => Lng(V(r, "st_QuoteId", "QuoteId"))).Where(x => x > 0).Distinct().ToArray();
        if (quoteIds.Length == 0) return spRows.Cast<dynamic>().ToList();

        // 2) display fields re-read from the tables. Aliases are the SAME names the SP returns.
        var display = (await db.QueryAsync(new CommandDefinition($@"
        SELECT h.st_QuoteId        AS st_QuoteId,
               h.UniqueNumber      AS UniqueNumber,
               h.st_Cdate          AS st_Cdate,
               h.st_InsuredName    AS st_insuredName,
               d.st_Occupancy      AS st_occupancy,
               d.st_PayablePremium AS st_PayablePremium
        FROM [{S}].[Storage_Industrial_QuotationHeader_Master] h
        OUTER APPLY (
            SELECT TOP (1) q.st_Occupancy, q.st_PayablePremium
            FROM [{S}].[Storage_Industrial_Quotation_master] q
            WHERE q.st_QuoteId = h.st_QuoteId
            ORDER BY q.st_Cdate DESC, q.st_QuotationId DESC) d
        WHERE h.st_QuoteId IN @QuoteIds",
            new { QuoteIds = quoteIds }, cancellationToken: ct)))
            .Select(ToDict)
            .GroupBy(r => Lng(V(r, "st_QuoteId")))
            .ToDictionary(g => g.Key, g => g.First());

        // 3) merge: take the table value when it exists, otherwise keep what the SP returned
        foreach (var row in spRows)
        {
            var id = Lng(V(row, "st_QuoteId", "QuoteId"));
            if (display.TryGetValue(id, out var disp))
                foreach (var key in new[] { "UniqueNumber", "st_Cdate", "st_insuredName", "st_occupancy", "st_PayablePremium" })
                {
                    var v = V(disp, key);
                    if (v != null) row[key] = v;
                }

            // friendly aliases so the grid binds whichever naming the JS uses
            row["QuoteId"] = V(row, "st_QuoteId", "QuoteId");
            row["GenerateDate"] = V(row, "st_Cdate");
            row["InsuredName"] = V(row, "st_insuredName", "st_InsuredName") ?? "";
            row["Occupancy"] = V(row, "st_occupancy", "st_Occupancy") ?? "";
            row["PayablePremium"] = V(row, "st_PayablePremium") ?? 0m;
        }

        return spRows
            .GroupBy(r => Lng(V(r, "st_QuoteId")))
            .Select(g => g.First())
            .OrderByDescending(r => Dte(V(r, "st_Cdate")) ?? DateTime.MinValue)
            .Cast<dynamic>()
            .ToList();
    }
    public async Task<IReadOnlyList<dynamic>> SearchAsync(StorageFireListSearchModel m, long loginId, int loginType, bool status, CancellationToken ct)
    {
        var combine = m.CombineFilters;
        var useMonth = combine || string.Equals(m.SearchMode, "Month", StringComparison.OrdinalIgnoreCase);
        var useName = combine || string.Equals(m.SearchMode, "Name", StringComparison.OrdinalIgnoreCase);
        var useDate = combine || string.Equals(m.SearchMode, "Date", StringComparison.OrdinalIgnoreCase);
        if (!combine && !useMonth && !useName && !useDate) throw new InvalidOperationException("Please select a filter option to search.");
        var flag = combine ? 4 : useMonth ? 1 : useName ? 2 : 3;
        var month = useMonth ? m.Month : 0; var year = useMonth ? m.Year : 0;
        var name = useName ? "%" + (m.Name ?? "").Trim() + "%" : "";
        if (useMonth && (month < 1 || month > 12)) throw new InvalidOperationException("Please select a month.");
        if (useName && name == "%%") throw new InvalidOperationException("Please enter an insured name.");
        var from = new DateTime(1800,1,1); var to = from;
        if (useDate) { if (!DateTime.TryParseExact(m.GenerateDate, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out from)) throw new InvalidOperationException("Please enter a valid date (dd/mm/yyyy)."); to = from.Date.AddDays(1); }
        await using var db = Conn(); await db.OpenAsync(ct);
        var rows = await db.QueryAsync(new CommandDefinition(
            $"EXEC [{S}].[sp_get_Filtered_Fire_Storage] @p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12",
            new { p1=flag,p2=month,p3=year,p4=name,p5=from,p6=to,p7=loginId,p8=loginType,p9=status,p10=1,p11=50000,p12=m.LocationId },
            commandType: CommandType.Text, cancellationToken: ct));
        return rows.GroupBy(x => Lng(V(x, "st_QuoteId"))).Select(g => g.OrderByDescending(x => V(x, "st_Cdate")).First()).OrderByDescending(x => V(x, "st_Cdate")).ToList();
    }
}
