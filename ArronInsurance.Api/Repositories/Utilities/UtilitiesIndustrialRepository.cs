using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using Dapper;
using IAR.MVC10.Models.Utilities;
using Microsoft.Data.SqlClient;

namespace IAR.MVC10.Repositories.Utilities;

public sealed class UtilitiesIndustrialRepository : IUtilitiesIndustrialRepository
{
    private readonly IConfiguration _configuration;
    private const string DbSchema = "C358413_imguru";
    private const string DeductibleTable = "Fire_Deductible_Data";
    private const string DeductibleModuleName = "Utilities";   // Module_Name stored for this page

    public UtilitiesIndustrialRepository(IConfiguration configuration) => _configuration = configuration;

    private SqlConnection CreateConnection() => new(
        _configuration.GetConnectionString("InsuranceDb")
        ?? _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Connection string 'InsuranceDb' or 'DefaultConnection' is required."));

    public async Task BindLookupsAsync(UtilitiesIndustrialPremiumCalcViewModel model, CancellationToken ct)
    {
        await using var db = CreateConnection();
        await db.OpenAsync(ct);
            
        model.InsuranceCompanies = await SelectItemsAsync(db,
            $"EXEC [{DbSchema}].[SP_Get_Insurance_Company_New]", "PK_CompanyID", "CompanyName", ct);
        model.Countries = await SelectItemsAsync(db, "EXEC [dbo].[SelectCountry]", "PK_CountryID", "CountryName", ct);
        model.States = await SelectItemsAsync(db, "EXEC [dbo].[SelectState]", "PK_StateID", "Statename", ct);
        model.Occupancies = await SelectItemsAsync(db,
            $"EXEC [{DbSchema}].[sp_get_All_Utilities_Industrial_RiskDiscription_Autocomplete]", "util_descriptionId", "util_description", ct);
        model.BuildingTypes = model.Occupancies.ToList();
        model.StandardClauses = await SelectItemsAsync(db,
            $"EXEC [{DbSchema}].[sp_getAll_fire_Clauses_master]", "fire_ClauseId", "fire_ClauseName", ct);
        model.Intermediaries = await SelectItemsAsync(db,
            $"EXEC [{DbSchema}].[SP_Get_AssignIntermediatry_List]", "FK_LocatioID", "IntermediatryName", ct,
            allowEmpty: true);

        var savedAddons = model.Addons.ToList();
        if (model.Addons.Count == 0 || model.QuotationId > 0)
        {
            try
            {
                model.Addons = (await db.QueryAsync(
                    $"EXEC [{DbSchema}].[sp_getAll_Utilities_Addon_Master]", commandTimeout: 60))
                    .Cast<object>()
                    .Select(x => new UtilitiesAddonViewModel
                    {
                        AddonId = GetLong(x, "fire_AddonId"),
                        AddonName = GetString(x, "fire_AddonName"),
                        // New quotation: tick all. Existing quotation: tick only the saved add-ons.
                        Selected = model.QuotationId == 0 && savedAddons.Count == 0,
                        // default text from the add-on master, as on Non-Industrial
                        Value = FirstString(x, "fire_Addon_Value", "fire_AddonValue"),
                        Amount = 0,
                        Rate = 0,
                        Sign = "%"
                    }).ToList();
                foreach (var a in model.Addons)
                {
                    var saved = savedAddons.FirstOrDefault(s => s.AddonId == a.AddonId);
                    if (saved is null) continue;
                    a.Selected = true; a.Amount = saved.Amount; if (!string.IsNullOrWhiteSpace(saved.Value)) a.Value = saved.Value; a.Rate = saved.Rate; a.Premium = saved.Premium;
                }
            }
            catch { model.Addons = savedAddons; }
        }

        if (model.StateId > 0)
            model.Districts = (await GetDistrictsAsync(model.StateId, ct))
                .Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem { Value = x.Value, Text = x.Text })
                .ToList();
    }

    private static async Task<List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>> SelectItemsAsync(
        SqlConnection db, string sql, string valueColumn, string textColumn, CancellationToken ct,
        string? fallbackValue = null, string? fallbackText = null, bool allowEmpty = false)
    {
        try
        {
            var rows = (await db.QueryAsync(sql, commandTimeout: 60)).ToList();
            var result = new List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>();
            if (allowEmpty)
                result.Add(new() { Value = "", Text = "Select" });
            foreach (var row in rows)
            {
                var value = ReadProperty(row, valueColumn, fallbackValue is null ? "" : ReadProperty(row, fallbackValue, ""));
                var text = ReadProperty(row, textColumn, fallbackText is null ? value : ReadProperty(row, fallbackText, value));
                if (!string.IsNullOrWhiteSpace(value))
                    result.Add(new() { Value = value, Text = text });
            }
            return result;
        }
        catch
        {
            return new List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>();
        }
    }

    public async Task<IReadOnlyList<UtilitiesLookupItem>> GetDistrictsAsync(int stateId, CancellationToken ct)
    {
        await using var db = CreateConnection();
        var rows = await db.QueryAsync(
            $"EXEC [{DbSchema}].[sp_get_District_byStateId] @p0",
            new { p0 = stateId }, commandTimeout: 60);
        return rows
            .Select(r => new UtilitiesLookupItem(ReadProperty(r, "PK_DistrictId", ""), ReadProperty(r, "DistrictName", "")))
            .Where(x => x.Value != "")
            .ToList();
    }

    public async Task<decimal?> GetBuildingRateAsync(long buildingTypeId, CancellationToken ct)
    {
        await using var db = CreateConnection();
        var row = (await db.QueryAsync(
            $"EXEC [{DbSchema}].[sp_get_Utilities_Industrial_Risk_ById] @p0",
            new { p0 = buildingTypeId }, commandTimeout: 60)).FirstOrDefault();
        if (row is null) return null;

        foreach (var name in new[] { "util_BuildingRate", "util_Rate", "util_Risk_rate", "util_RiskRate", "BuildingRate", "Rate" })
        {
            object? raw = GetValue(row, name);
            string text = Convert.ToString(raw, CultureInfo.InvariantCulture) ?? "";
            decimal rate;
            if (decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out rate))
                return rate;
        }

        // Last resort: first numeric column whose name contains "rate" (and is not a discount column).
        if (row is IDictionary<string, object> dict)
        {
            foreach (var kv in dict.Where(k => k.Key.Contains("rate", StringComparison.OrdinalIgnoreCase)
                                               && !k.Key.Contains("disc", StringComparison.OrdinalIgnoreCase)))
            {
                string text = Convert.ToString(kv.Value, CultureInfo.InvariantCulture) ?? "";
                decimal r;
                if (decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out r))
                    return r;
            }
        }
        return null;
    }

    public async Task<UtilitiesIndustrialPremiumCalcViewModel?> LoadAsync(long quotationId, long quoteId, CancellationToken ct)
    {
        await using var db = CreateConnection();
        var row = (await db.QueryAsync(
            $"EXEC [{DbSchema}].[sp_get_Utilities_Industrial_Quotation_byQuotationId] @p0, @p1",
            new { p0 = quoteId, p1 = quotationId }, commandTimeout: 60)).FirstOrDefault();

        if (row is null) return null;
        var model = new UtilitiesIndustrialPremiumCalcViewModel
        {
            QuotationId = quotationId,
            QuoteId = quoteId,
            ProductId = checked((int)GetLong(row, "ProductID")),
            InsuredName = FirstString(row, "util_InsuredName", "util_Insured_Name"),
            UniqueNumber = FirstString(row, "UniqueNumber", "util_UniqueNumber"),
            ClientType = GetString(row, "util_clientType", "Corporate"),
            InsuredAddress = FirstString(row, "util_Address", "util_InsuredAddress", "Address"),
            Mobile = FirstString(row, "util_Mobile", "util_MobileNo", "Mobile"),
            Email = FirstString(row, "util_EmailID", "Email"),
            OtherDetail = GetString(row, "OtherDetail"),
            Occupancy = GetString(row, "util_Occupancy"),
            BuildingTypeId = GetLong(row, "util_OccupancyId"),
            PreviousPolicyNumber = FirstString(row, "util_previous_policy", "util_PreviousPolicy"),
            // util_InceptionDate / util_ExpiryDate belong to Previous Policy Details.
            PreviousPolicyDate = GetDate(row, "util_InceptionDate"),
            PreviousPolicyExpiryDate = FirstDate(row, "util_ExpiryDate", "util_ExpirtyDate"),
            // Proposal dates are stored separately in PropPol_* columns.
            InceptionDate = GetDate(row, "PropPol_InceptionDate"),
            ExpiryDate = GetDate(row, "PropPol_ExpiryDate"),
            StateId = (int)GetLong(row, "util_State"),
            DistrictId = (int)GetLong(row, "util_City"),
            Zone = GetString(row, "util_Zone"),
            InsuranceCompanyId = GetLong(row, "util_InsuranceCompany"),
            BuildingDescription = GetString(row, "util_Building_desc"),
            BuildingAmount = GetDecimal(row, "util_Building_amount"),
            OtherContentsDescription = GetString(row, "util_OtherContents"),
            OtherContentsAmount = GetDecimal(row, "util_OtherContents_amount"),
            TotalSumInsured = GetDecimal(row, "util_TotalSumInsured"),
            BuildingRate = GetDecimal(row, "util_Risk_rate"),
            TotalFirePremium = GetDecimal(row, "util_Risk_premium"),
            OdDiscount = GetDecimal(row, "util_Discount"),
            DiscountAmount = GetDecimal(row, "util_Discount_premium"),
            RateAfterDiscount = GetDecimal(row, "util_AfterDiscount_rate"),
            PremiumAfterDiscount = GetDecimal(row, "util_AfterDiscount_premium"),
            Earthquake = GetBool(row, "util_Earthquake_isDisc"),
            EarthquakeAmount = GetDecimal(row, "util_Earthquake_amount"),
            EarthquakeRate = GetDecimal(row, "util_Earthquake_rate"),
            EarthquakePremium = GetDecimal(row, "util_Earthquake_Premium"),
            EarthquakeDiscount = GetDecimal(row, "util_Eq_Discount"),
            Stfi = GetBool(row, "util_Stfi_isDisc"),
            StfiAmount = GetDecimal(row, "util_Stfi_Amount"),
            StfiRate = GetDecimal(row, "util_Stfi_rate"),
            StfiPremium = GetDecimal(row, "util_Stfi_premium"),
            StfiDiscount = GetDecimal(row, "util_Stfi_Discount"),
            Flop = GetBool(row, "util_flop_isDisc"),
            Agp = GetDecimal(row, "util_flop_agp"),
            Process = GetString(row, "util_flop_process", "0"),
            Period = (int)GetLong(row, "util_flop_period"),
            FlopRate = GetDecimal(row, "util_flop_rate"),
            FlopPremium = GetDecimal(row, "util_flop_premium"),
            FlopServiceTax = GetDecimal(row, "util_flop_serviceTax"),
            FlopGrossPremium = GetDecimal(row, "util_flop_GrossPremium"),
            NetPremium = GetDecimal(row, "util_NetPremium"),
            FloterRate = GetDecimal(row, "util_Floter_rate"),
            FloterPremium = GetDecimal(row, "util_Floter_Premium"),
            KcLoadRate = GetDecimal(row, "util_KC_LoadRate"),
            KcLoadPremium = GetDecimal(row, "util_KC_LoadPrem"),
            GrossNetPremium = GetDecimal(row, "util_GrossPremium"),
            ServiceTaxRate = GetDecimal(row, "util_ServiceTax_rate", 18m),
            ServiceTax = GetDecimal(row, "util_ServiceTax"),
            PremiumPayable = GetDecimal(row, "util_PayablePremium"),
            ShortRatePremium = GetDecimal(row, "util_Short_Rate_Premium"),
            ShortGstPremium = GetDecimal(row, "util_Short_Rate_GST_Premium"),
            ShortPremium = GetDecimal(row, "util_sortPeriodPremium"),
            ClausesCsv = GetString(row, "util_Clauses"),
            SumInsuredSlab = GetString(row, "util_SumInsuredSlab"),
            CoverageDetails = GetString(row, "util_CoverageDetails"),
            ProposalPolicyInceptionDate = GetDate(row, "PropPol_InceptionDate"),
            ProposalPolicyExpiryDate = GetDate(row, "PropPol_ExpiryDate"),
            SubjectMatterInsured = FirstString(row, "Subject_Matter_Insured", "util_SubjectMatterInsured", "SubjectMatterInsured"),
            Coverage = GetString(row, "Coverage"),
            SpecialConditions = GetString(row, "SpecialConditions"),
            Notes = GetString(row, "Notes"),
            Hypothecation = GetString(row, "util_Hypotication")
        };

        // Fallback: when the get SP omits columns, read the header and master tables directly.
        try
        {
            object? hdr = (await db.QueryAsync(
                $"SELECT TOP 1 * FROM [{DbSchema}].[Utilities_Industrial_QuotationHeader_Master] WHERE util_QuoteId=@quoteId",
                new { quoteId })).FirstOrDefault();
            if (hdr is not null)
            {
                if (string.IsNullOrWhiteSpace(model.InsuredAddress)) model.InsuredAddress = FirstString(hdr, "util_Address");
                if (string.IsNullOrWhiteSpace(model.Mobile)) model.Mobile = FirstString(hdr, "util_Mobile");
                if (string.IsNullOrWhiteSpace(model.Email)) model.Email = FirstString(hdr, "util_EmailID");
            }

            object? mst = (await db.QueryAsync(
                $"SELECT TOP 1 * FROM [{DbSchema}].[Utilities_Industrial_Quotation_master] WHERE util_QuotationId=@quotationId",
                new { quotationId })).FirstOrDefault();
            if (mst is not null)
            {
                if (string.IsNullOrWhiteSpace(model.PreviousPolicyNumber)) model.PreviousPolicyNumber = FirstString(mst, "util_previous_policy");
                if (string.IsNullOrWhiteSpace(model.PreviousPolicyDate)) model.PreviousPolicyDate = GetDate(mst, "util_InceptionDate");
                if (string.IsNullOrWhiteSpace(model.PreviousPolicyExpiryDate)) model.PreviousPolicyExpiryDate = FirstDate(mst, "util_ExpiryDate", "util_ExpirtyDate");
                if (model.InsuranceCompanyId == 0) model.InsuranceCompanyId = GetLong(mst, "util_InsuranceCompany");
                if (string.IsNullOrWhiteSpace(model.ProposalPolicyInceptionDate)) model.ProposalPolicyInceptionDate = GetDate(mst, "PropPol_InceptionDate");
                if (string.IsNullOrWhiteSpace(model.ProposalPolicyExpiryDate)) model.ProposalPolicyExpiryDate = GetDate(mst, "PropPol_ExpiryDate");
                if (string.IsNullOrWhiteSpace(model.InceptionDate)) model.InceptionDate = model.ProposalPolicyInceptionDate;
                if (string.IsNullOrWhiteSpace(model.ExpiryDate)) model.ExpiryDate = model.ProposalPolicyExpiryDate;
                if (string.IsNullOrWhiteSpace(model.SubjectMatterInsured))
                    model.SubjectMatterInsured = FirstString(mst, "Subject_Matter_Insured", "util_SubjectMatterInsured", "SubjectMatterInsured");
            }
        }
        catch { /* fallback only */ }

        if (string.IsNullOrWhiteSpace(model.UniqueNumber))
            model.UniqueNumber = await ReadUniqueNumberAsync(db, quoteId);

        // Optional child sections must not prevent the main quotation from opening.
        try
        {
            model.ExtraDescriptions = (await db.QueryAsync(
                $"EXEC [{DbSchema}].[sp_get_Utilities_Industrial_Extra_Description_master] @p0",
                new { p0 = quotationId }, commandTimeout: 60))
                .Select(x => new UtilitiesExtraDescriptionViewModel
                {
                    Description = GetString(x, "util_ExtraDesc"),
                    Amount = GetDecimal(x, "util_ExtraAmount")
                }).ToList();
        }
        catch { model.ExtraDescriptions = []; }

        // Add-ons: the screen saves its value only into util_Addon (the Amount/Rate/Premium columns are 0),
        // so read straight from the table and take the value from util_Addon.
        try
        {
            var addonRows = await db.QueryAsync(
                $"SELECT util_AddonId, util_Addon, util_Addon_Amount, util_Addon_rate, util_Addon_premium " +
                $"FROM [{DbSchema}].[Utilities_Industrial_Quotation_Addon_master] WHERE util_Quotationid = @quotationId",
                new { quotationId });

            model.Addons = addonRows.Select(x =>
            {
                object r = x;
                var raw = GetString(r, "util_Addon").Trim();
                if (raw == "0") raw = "";   // older saves stored "0" for a blank box
                var amt = GetDecimal(r, "util_Addon_Amount");
                if (amt == 0 && decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)) amt = parsed;
                return new UtilitiesAddonViewModel
                {
                    AddonId = GetLong(r, "util_AddonId"),
                    Selected = true,
                    Amount = amt,
                    Value = raw.Length > 0 ? raw : amt != 0 ? amt.ToString(CultureInfo.InvariantCulture) : "",
                    Rate = GetDecimal(r, "util_Addon_rate"),
                    Premium = GetDecimal(r, "util_Addon_premium")
                };
            }).ToList();
        }
        catch (Exception ex) { throw new InvalidOperationException("Add-on load failed: " + ex.Message, ex); }

        model.Locations = await ReadLocationRowsAsync(db, quotationId, quoteId);
        try { model.Claims = await ReadClaimRowsAsync(db, quotationId, quoteId); }
        catch { model.Claims = []; }

        model.Deductibles = (await db.QueryAsync<UtilitiesDeductibleViewModel>(new CommandDefinition(
            $"SELECT DeductibleID AS DeductibleId, ISNULL(Deductible,'') AS Deductible, ISNULL(Deductible_Value,'') AS DeductibleValue FROM [{DbSchema}].[{DeductibleTable}] WHERE QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module ORDER BY DeductibleID",
            new { quoteId, quotationId, module = DeductibleModuleName }, cancellationToken: ct))).ToList();

        // Entity and company codes are stored on every location row; restore them for the dropdowns.
        var firstRow = (await db.QueryAsync(
            $"SELECT TOP 1 util_Listed_Entity, util_Co_Code FROM [{DbSchema}].[Utilities_Industrial_Insured_Details_Location_Wise] " +
            "WHERE util_QuotationId=@quotationId AND util_QuoteId=@quoteId ORDER BY util_Location_Wise_ID",
            new { quotationId, quoteId })).FirstOrDefault();
        if (firstRow is not null)
        {
            model.EntityName = GetString(firstRow, "util_Listed_Entity");
            model.SelectedCompanyCodes = GetString(firstRow, "util_Co_Code");
        }
        return model;
    }

    /// <summary>Fallback when the get-by-id SP does not return UniqueNumber: read it from the header table.</summary>
    private static async Task<string> ReadUniqueNumberAsync(SqlConnection db, long quoteId)
    {
        try
        {
            const string tableSql = @"SELECT TOP (1) QUOTENAME(s.name) + '.' + QUOTENAME(t.name)
FROM sys.tables t INNER JOIN sys.schemas s ON s.schema_id=t.schema_id
INNER JOIN sys.columns c ON c.object_id=t.object_id
WHERE c.name='UniqueNumber' AND t.name LIKE '%Utilities%QuotationHeader%'
ORDER BY CASE WHEN t.name='Utilities_Industrial_QuotationHeader_master' THEN 0 ELSE 1 END, t.name;";
            var table = await db.ExecuteScalarAsync<string?>(tableSql);
            if (string.IsNullOrWhiteSpace(table)) return "";
            var keyCol = await db.ExecuteScalarAsync<string?>(
                "SELECT TOP (1) name FROM sys.columns WHERE object_id=OBJECT_ID(@t) AND name IN ('QuoteId','Quote_Id','util_QuoteId','PK_QuoteId','PK_QuoteID') " +
                "ORDER BY CASE name WHEN 'QuoteId' THEN 0 ELSE 1 END;", new { t = table });
            if (string.IsNullOrWhiteSpace(keyCol)) return "";
            return await db.ExecuteScalarAsync<string?>(
                $"SELECT TOP (1) UniqueNumber FROM {table} WHERE [{keyCol}]=@quoteId;", new { quoteId }) ?? "";
        }
        catch { return ""; }
    }

    public async Task<long> SaveAsync(UtilitiesIndustrialPremiumCalcViewModel m, int loginId, int locationId, CancellationToken ct)
    {
        await using var db = CreateConnection();
        await db.OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        try
        {
            var headerParams = new DynamicParameters();

            headerParams.Add("@util_Cdate", DateTime.Now);
            headerParams.Add("@util_InsuredName", m.InsuredName);
            headerParams.Add("@util_clientType", "Corporate");
            headerParams.Add("@util_Dob", ParseDate(m.ClientDob));
            headerParams.Add("@util_Address", m.InsuredAddress);
            headerParams.Add("@util_IntermediatryName", "ARRON INSURANCE");
            headerParams.Add("@util_locationAddress", "Select Plant");
            headerParams.Add("@util_InsurerBusiness", "");
            headerParams.Add("@util_ModifiedDate", DateTime.Now);
            headerParams.Add("@fk_LoginId", loginId);
            headerParams.Add("@util_Status", true);
            headerParams.Add("@util_Mobile", m.Mobile);
            headerParams.Add("@util_EmailID", m.Email);
            headerParams.Add("@FK_ClientID", 0L);
            headerParams.Add("@FK_GroupID", 0L);
            headerParams.Add("@FK_PlantID", 0L);
            headerParams.Add("@ProductID", m.ProductId);
            headerParams.Add("@OtherDetail", "");
            headerParams.Add("@FK_LocationID", locationId);
            headerParams.Add("@util_Entity", m.EntityName);
            // A new quotation always gets its number from the server.
            m.UniqueNumber = await GenerateUniqueQuoteNumberAsync(db, tx, m.EntityName, CompanyCodeOf(m), ct);
            headerParams.Add("@UniqueNumber", m.UniqueNumber);

            headerParams.Add("@ReturnValue", dbType: DbType.Int32, direction: ParameterDirection.ReturnValue);

            await db.ExecuteAsync(
                new CommandDefinition(
                    $"[{DbSchema}].[sp_Insert_Utilities_Industrial_QuotationHeader_master]",
                    headerParams,
                    transaction: tx,
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: ct));

            long quoteId = headerParams.Get<int>("@ReturnValue");

            if (quoteId <= 0)
                throw new InvalidOperationException("Header stored procedure did not return a valid QuoteId.");

            var quotationId = await SaveQuotationMasterAsync(db, tx, m, quoteId, locationId, ct);
            if (quotationId <= 0)
            {
                // The insert procedure did not return its new id as the first scalar. Take the identity it
                // generated on this connection and confirm it by loading the row through the existing GET procedure.
                var candidate = await db.ExecuteScalarAsync<long?>(
                    new CommandDefinition("SELECT CAST(@@IDENTITY AS bigint)", transaction: tx, cancellationToken: ct)) ?? 0;
                if (candidate > 0)
                {
                    var check = (await db.QueryAsync(
                        $"EXEC [{DbSchema}].[sp_get_Utilities_Industrial_Quotation_byQuotationId] @p0, @p1",
                        new { p0 = quoteId, p1 = candidate }, tx, commandTimeout: 60)).FirstOrDefault();
                    if (check is not null) quotationId = candidate;
                }
            }
            if (quotationId <= 0)
                throw new InvalidOperationException(
                    "sp_insert_Utilities_Industrial_Quotation_master did not return the new QuotationId. " +
                    "Make the procedure end with SELECT SCOPE_IDENTITY() (or SELECT @QuotationId).");
            m.QuoteId = quoteId;
            m.QuotationId = quotationId;
            await SaveCollectionsAsync(db, tx, m, loginId, locationId, ct);
            await tx.CommitAsync(ct);
            return quotationId;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    // First selected company code; Entity ID when none is selected (same as IAR).
    private static string CompanyCodeOf(UtilitiesIndustrialPremiumCalcViewModel m) =>
        (m.SelectedCompanyCodes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()
        ?? (string.IsNullOrWhiteSpace(m.EntityId) ? "0" : m.EntityId.Trim());

    // Format: <year><entity><first company code>UTIL<4 digits>
    private static async Task<string> GenerateUniqueQuoteNumberAsync(
        SqlConnection db, IDbTransaction tx, string? EntityName, string companyCode, CancellationToken ct)
    {
        var entity = new string((EntityName ?? string.Empty).Where(char.IsLetterOrDigit).ToArray());
        if (entity.Length > 20) entity = entity[..20];
        var code = companyCode.Length > 35 ? companyCode[..35] : companyCode;
        if (string.IsNullOrWhiteSpace(entity) || entity == "0")
            throw new InvalidOperationException("Select an Entity before generating the unique quote number.");

        for (var attempt = 0; attempt < 10000; attempt++)
        {
            var suffix = RandomNumberGenerator.GetInt32(0, 10000).ToString("D4", CultureInfo.InvariantCulture);
            var uniqueNumber = string.Concat(DateTime.Now.Year.ToString(CultureInfo.InvariantCulture), entity, code, "UTIL", suffix);
            const string tableSql = @"SELECT TOP (1) QUOTENAME(s.name) + '.' + QUOTENAME(t.name)
FROM sys.tables t INNER JOIN sys.schemas s ON s.schema_id=t.schema_id
INNER JOIN sys.columns c ON c.object_id=t.object_id
WHERE c.name='UniqueNumber' AND t.name LIKE '%Utilities%QuotationHeader%'
ORDER BY CASE WHEN t.name='Utilities_Industrial_QuotationHeader_master' THEN 0 ELSE 1 END, t.name;";
            var tableName = await db.ExecuteScalarAsync<string?>(new CommandDefinition(tableSql, transaction: tx, cancellationToken: ct));
            if (string.IsNullOrWhiteSpace(tableName))
                throw new InvalidOperationException("Utilities quotation header table with UniqueNumber column was not found. Add the UniqueNumber column and stored-procedure parameter first.");
            var exists = await db.ExecuteScalarAsync<int?>(new CommandDefinition(
                $"SELECT TOP (1) 1 FROM {tableName} WITH (UPDLOCK, HOLDLOCK) WHERE UniqueNumber=@UniqueNumber;",
                new { UniqueNumber = uniqueNumber }, transaction: tx, cancellationToken: ct));
            if (!exists.HasValue) return uniqueNumber;
        }
        throw new InvalidOperationException("Unable to generate a unique Utilities quote number after repeated attempts.");
    }

    public async Task UpdateAsync(UtilitiesIndustrialPremiumCalcViewModel m, int loginId, int locationId, CancellationToken ct)
    {
        if (m.QuoteId <= 0 || m.QuotationId <= 0)
            throw new InvalidOperationException("QuoteId and QuotationId are required for update.");

        await using var db = CreateConnection();
        await db.OpenAsync(ct);
        // Read before the transaction starts: an existing number is never changed on edit.
        var savedNumber = await ReadUniqueNumberAsync(db, m.QuoteId);
        await using var tx = await db.BeginTransactionAsync(ct);

        try
        {
            if (!string.IsNullOrWhiteSpace(savedNumber))
                m.UniqueNumber = savedNumber;
            else if (string.IsNullOrWhiteSpace(m.UniqueNumber))
                m.UniqueNumber = await GenerateUniqueQuoteNumberAsync(db, tx, m.EntityName, CompanyCodeOf(m), ct);

            var headerParams = new DynamicParameters();
            headerParams.Add("@quoteid", m.QuoteId);
            headerParams.Add("@util_Cdate", DateTime.Now);
            headerParams.Add("@util_InsuredName", m.InsuredName);
            headerParams.Add("@util_clientType", m.ClientType);
            headerParams.Add("@util_Dob", ParseDate(m.ClientDob));
            headerParams.Add("@util_Address", m.InsuredAddress);
            headerParams.Add("@util_IntermediatryName", m.Intermediary);
            headerParams.Add("@util_locationAddress", m.PlantName);
            headerParams.Add("@util_InsurerBusiness", "");
            headerParams.Add("@util_ModifiedDate", DateTime.Now);
            headerParams.Add("@fk_LoginId", loginId);
            headerParams.Add("@util_Status", true); // SQL BIT
            headerParams.Add("@util_Mobile", m.Mobile);
            headerParams.Add("@util_EmailID", m.Email);
            headerParams.Add("@FK_ClientID", m.ClientId);
            headerParams.Add("@FK_GroupID", m.GroupId);
            headerParams.Add("@FK_PlantID", m.PlantId);
            headerParams.Add("@ProductID", m.ProductId);
            headerParams.Add("@OtherDetail", m.OtherDetail);
            headerParams.Add("@util_Entity", m.EntityName);
            headerParams.Add("@UniqueNumber", m.UniqueNumber);

            await db.ExecuteAsync(new CommandDefinition(
                $"[{DbSchema}].[sp_update_Utilites_Industrial_QuotationHeader_master]",
                headerParams, transaction: tx, commandType: CommandType.StoredProcedure,
                commandTimeout: 120, cancellationToken: ct));

            await SaveQuotationMasterAsync(db, tx, m, m.QuoteId, locationId, ct, update: true);
            await SaveCollectionsAsync(db, tx, m, loginId, locationId, ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static async Task<long> SaveQuotationMasterAsync(
        SqlConnection db, IDbTransaction tx, UtilitiesIndustrialPremiumCalcViewModel m,
        long quoteId, int locationId, CancellationToken ct, bool update = false)
    {
        // Common arguments, in the order of the INSERT procedure.
        var args = new object?[]
        {
            quoteId,                              // 0
            DateTime.Now,                         // 1
            m.Occupancy,                          // 2
            m.BuildingTypeId,                     // 3
            m.PreviousPolicyNumber,               // 4
            ParseDate(m.PreviousPolicyDate),      // 5
            m.Hypothecation,                      // 6
            ParseDate(m.PreviousPolicyDate),      // 7  util_InceptionDate (Previous Policy)
            ParseDate(m.PreviousPolicyExpiryDate),// 8  util_ExpiryDate (Previous Policy)
            m.ShortPeriodInsurance,               // 9
            m.CountryId,
            m.StateId,
            m.DistrictId,
            m.Zone,
            m.InsuranceCompanyId,
            m.BuildingDescription,
            m.BuildingAmount,
            m.OtherContentsDescription,
            m.OtherContentsAmount,
            m.TotalSumInsured,
            m.BuildingRate,
            m.TotalFirePremium,
            m.OdDiscount,
            m.DiscountAmount,
            m.RateAfterDiscount,
            m.PremiumAfterDiscount,
            m.Earthquake,                         // 26 bit
            m.EarthquakeAmount,
            m.EarthquakeRate,
            m.EarthquakePremium,
            m.Stfi,                               // 30 bit
            m.StfiAmount,
            m.StfiRate,
            m.StfiPremium,
            m.Flop,                               // 34 bit
            m.Agp,
            m.Process,
            m.Period,
            m.FlopRate,
            m.FlopPremium,
            m.FlopServiceTax,
            m.FlopGrossPremium,
            m.NetPremium,
            m.FloterRate,
            m.FloterPremium,
            m.KcLoadRate,
            m.KcLoadPremium,
            m.GrossNetPremium,
            m.ServiceTaxRate,
            m.ServiceTax,
            m.PremiumPayable,
            m.ShortRatePremium,
            m.ShortGstPremium,
            m.ShortPremium,
            m.ClausesCsv,                         // 54
            true,                                 // 55 util_Status (bit)
            "",                                   // 56 util_LocationFile
            false,                                // 57 Renew_Status (bit)
            DBNull.Value,                         // 58 Renew_Date
            locationId,                           // 59 FK_LocationID
            m.EarthquakeDiscount,                 // 60
            m.StfiDiscount,                       // 61
            m.SumInsuredSlab,                     // 62
            m.CoverageDetails                     // 63
        };

        var proposal = new object?[]
        {
            ParseDate(m.ProposalPolicyInceptionDate),
            ParseDate(m.ProposalPolicyExpiryDate),
            m.SubjectMatterInsured,
            m.Coverage,
            m.SpecialConditions,
            m.Notes
        };

        const string updateProc = "[" + DbSchema + "].[sp_update_Utilities_Industrial_Quotation_master]";

        if (update)
        {
            // The update procedure's exact signature varies between deployments (with / without the
            // Renew_Status, Renew_Date, FK_LocationID trio and with / without the six proposal fields).
            // Build every plausible layout and let ExecBestFitAsync pick the one that matches the
            // procedure's real parameter list (count and types), instead of guessing.
            var core = args.Take(57).ToArray();            // 0..56
            var renew = args.Skip(57).Take(3).ToArray();   // 57..59
            var tail = args.Skip(60).Take(4).ToArray();    // 60..63
            var layouts = new List<object?[]>();
            foreach (var withRenew in new[] { false, true })
                foreach (var withProposal in new[] { true, false })
                {
                    var l = new List<object?> { m.QuotationId };
                    l.AddRange(core);
                    if (withRenew) l.AddRange(renew);
                    l.AddRange(tail);
                    if (withProposal) l.AddRange(proposal);
                    layouts.Add(l.ToArray());
                }

            await ExecBestFitAsync(db, tx, updateProc, layouts);
            return m.QuotationId;
        }

        var insertArgs = args.Concat(proposal).ToArray();
        return await ExecScalarLongAsync(db, tx, $"[{DbSchema}].[sp_insert_Utilities_Industrial_Quotation_master]", insertArgs);
    }

    private sealed class SpParam
    {
        public int Pos { get; set; }
        public string Name { get; set; } = "";
        public string TypeName { get; set; } = "";
    }

    /// <summary>
    /// Reads the stored procedure's real parameter list, picks the candidate argument layout that matches it
    /// (same count and compatible types), converts bool-like text ("true", "1", "yes", "") for BIT parameters,
    /// then executes. When nothing matches it throws a message that lists every parameter next to the value sent.
    /// </summary>
    private static async Task ExecBestFitAsync(SqlConnection db, IDbTransaction tx, string proc, IReadOnlyList<object?[]> layouts)
    {
        var ps = (await db.QueryAsync<SpParam>(
            "SELECT p.parameter_id AS Pos, p.name AS Name, TYPE_NAME(p.user_type_id) AS TypeName " +
            "FROM sys.parameters p WHERE p.object_id = OBJECT_ID(@proc) ORDER BY p.parameter_id",
            new { proc }, tx)).ToList();

        if (ps.Count == 0)
            throw new InvalidOperationException($"{proc} was not found or has no parameters.");

        object?[]? chosen = null;
        foreach (var layout in layouts)
        {
            if (layout.Length != ps.Count) continue;
            var ok = true;
            for (var i = 0; i < layout.Length && ok; i++) ok = Compatible(ps[i].TypeName, layout[i]);
            if (ok) { chosen = layout; break; }
        }

        if (chosen is null)
        {
            var sample = layouts.FirstOrDefault(l => l.Length == ps.Count) ?? layouts[0];
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"{proc}: no argument layout matches the procedure ({ps.Count} parameters; layouts tried have " +
                          string.Join("/", layouts.Select(l => l.Length).Distinct()) + " values).");
            for (var i = 0; i < Math.Max(ps.Count, sample.Length); i++)
            {
                var p = i < ps.Count ? ps[i] : null;
                var v = i < sample.Length ? sample[i] : null;
                var bad = p is not null && i < sample.Length && !Compatible(p.TypeName, v) ? "   <== MISMATCH" : "";
                sb.AppendLine($"#{i} {(p is null ? "<no parameter>" : p.Name + " (" + p.TypeName + ")")} <= " +
                              $"{(v is null || v is DBNull ? "NULL" : v.GetType().Name + ": " + v)}{bad}");
            }
            throw new InvalidOperationException(sb.ToString());
        }

        var values = new object?[chosen.Length];
        for (var i = 0; i < chosen.Length; i++)
            values[i] = ps[i].TypeName.Equals("bit", StringComparison.OrdinalIgnoreCase) ? ToBit(chosen[i]) : chosen[i];

        await ExecAsync(db, tx, proc, values);
    }

    private static bool Compatible(string sqlType, object? v)
    {
        if (v is null || v is DBNull) return true;
        switch (sqlType.ToLowerInvariant())
        {
            case "bit":
                return v is bool || (v is string s && TryBool(s, out _));
            case "tinyint":
            case "smallint":
            case "int":
            case "bigint":
            case "decimal":
            case "numeric":
            case "money":
            case "smallmoney":
            case "float":
            case "real":
                return v is byte or short or int or long or decimal or double or float;
            case "date":
            case "datetime":
            case "datetime2":
            case "smalldatetime":
                return v is DateTime or string;
            default:
                return true;
        }
    }

    private static bool TryBool(string s, out bool value)
    {
        switch (s.Trim().ToLowerInvariant())
        {
            case "true": case "1": case "yes": case "y": case "on": value = true; return true;
            case "false": case "0": case "no": case "n": case "off": case "": value = false; return true;
            default: value = false; return false;
        }
    }

    private static object? ToBit(object? v)
    {
        if (v is null || v is DBNull) return null;
        if (v is bool) return v;
        if (v is string s && TryBool(s, out var b)) return b;
        return v;
    }

    private static async Task SaveCollectionsAsync(SqlConnection db, IDbTransaction tx,
        UtilitiesIndustrialPremiumCalcViewModel m, int loginId, int locationId, CancellationToken ct)
    {
        await ExecAsync(db, tx, $"[{DbSchema}].[sp_delete_Utilities_Industrial_Extra_Description_master]", m.QuotationId);
        foreach (var d in m.ExtraDescriptions.Where(x => !string.IsNullOrWhiteSpace(x.Description)))
            await ExecAsync(db, tx, $"[{DbSchema}].[sp_insert_Utilities_Industrial_Extra_Description_master]",
                m.QuotationId, DateTime.Now, d.Description, d.Amount);

        await ExecAsync(db, tx, $"[{DbSchema}].[sp_delete_Utilities_Industrial_Quotation_Addon_byQuotationId]", m.QuotationId);
        foreach (var a in m.Addons.Where(x => x.Selected))
            await ExecAsync(db, tx, $"[{DbSchema}].[sp_insert_Utilities_Industrial_Quotation_Addon_master]",
                m.QuotationId, a.AddonId, DateTime.Now, 0, 0, 0,
                !string.IsNullOrWhiteSpace(a.Value) ? a.Value.Trim() : a.Amount != 0 ? a.Amount.ToString(CultureInfo.InvariantCulture) : "");

        await SaveLocationRowsAsync(db, tx, m);
        await SaveClaimRowsAsync(db, tx, m);
        await SaveDeductiblesAsync(db, tx, m, ct);
    }

    // Insert new, update existing, delete removed rows in [Fire_Deductible_Data].
    private static async Task SaveDeductiblesAsync(SqlConnection db, IDbTransaction tx, UtilitiesIndustrialPremiumCalcViewModel m, CancellationToken ct)
    {
        if (m.Deductibles is null) return;
        var posted = m.Deductibles
            .Select(x => new UtilitiesDeductibleViewModel { DeductibleId = x.DeductibleId, Deductible = (x.Deductible ?? "").Trim(), DeductibleValue = (x.DeductibleValue ?? "").Trim() })
            .Where(x => x.Deductible.Length > 0 || x.DeductibleValue.Length > 0).ToList();

        var existing = (await db.QueryAsync<long>(new CommandDefinition(
            $"SELECT DeductibleID FROM [{DbSchema}].[{DeductibleTable}] WHERE QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module",
            new { quoteId = m.QuoteId, quotationId = m.QuotationId, module = DeductibleModuleName }, tx, cancellationToken: ct))).ToHashSet();
        var keep = new HashSet<long>();

        foreach (var d in posted)
        {
            if (d.DeductibleId > 0 && existing.Contains(d.DeductibleId) && keep.Add(d.DeductibleId))
                await db.ExecuteAsync(new CommandDefinition(
                    $@"UPDATE [{DbSchema}].[{DeductibleTable}] SET Deductible=@Deductible, Deductible_Value=@DeductibleValue
                       WHERE DeductibleID=@DeductibleId AND QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module",
                    new { d.Deductible, d.DeductibleValue, d.DeductibleId, quoteId = m.QuoteId, quotationId = m.QuotationId, module = DeductibleModuleName }, tx, cancellationToken: ct));
            else
            {
                d.DeductibleId = await db.ExecuteScalarAsync<long>(new CommandDefinition(
                    $@"INSERT INTO [{DbSchema}].[{DeductibleTable}](QuoteID,QuotationID,Deductible,Deductible_Value,Module_Name)
                       VALUES(@quoteId,@quotationId,@Deductible,@DeductibleValue,@module);
                       SELECT CAST(SCOPE_IDENTITY() AS BIGINT);",
                    new { quoteId = m.QuoteId, quotationId = m.QuotationId, d.Deductible, d.DeductibleValue, module = DeductibleModuleName }, tx, cancellationToken: ct));
                keep.Add(d.DeductibleId);
            }
        }
        foreach (var stale in existing.Where(id => !keep.Contains(id)))
            await db.ExecuteAsync(new CommandDefinition(
                $"DELETE FROM [{DbSchema}].[{DeductibleTable}] WHERE DeductibleID=@stale AND QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module",
                new { stale, quoteId = m.QuoteId, quotationId = m.QuotationId, module = DeductibleModuleName }, tx, cancellationToken: ct));
        m.Deductibles = posted;
    }

    private static string Trunc(string? value, int max)
    {
        var s = value?.Trim() ?? "";
        return s.Length <= max ? s : s[..max];
    }

    // [Utilities_Industrial_Insured_Details_Location_Wise] - delete + re-insert inside the quotation transaction.
    private static async Task SaveLocationRowsAsync(SqlConnection db, IDbTransaction tx, UtilitiesIndustrialPremiumCalcViewModel m)
    {
        await db.ExecuteAsync(
            $"DELETE FROM [{DbSchema}].[Utilities_Industrial_Insured_Details_Location_Wise] WHERE util_QuotationId = @q",
            new { q = m.QuotationId }, tx);

        var no = 0;
        foreach (var l in m.Locations)
        {
            no++;
            var cols = new List<(string Column, object? Value)>
            {
                ("util_QuotationId", m.QuotationId),
                ("util_QuoteId", m.QuoteId),
                ("util_Location", Trunc(no.ToString(CultureInfo.InvariantCulture), 200)),
                ("util_Listed_Entity", Trunc(m.EntityName, 200)),
                ("util_Co_Code", Trunc(m.SelectedCompanyCodes, 200)),
                ("util_Insured_Name", string.IsNullOrWhiteSpace(l.InsuredName) ? m.InsuredName : l.InsuredName),
                ("util_InsuranceCompany", m.InsuranceCompanyId == 0 ? DBNull.Value : (object)m.InsuranceCompanyId),
                ("Address", m.InsuredAddress),
                ("util_Mobile", Trunc(m.Mobile, 50)),
                ("util_EmailID", Trunc(m.Email, 200)),
                ("util_Occupancy", l.Occupancy ?? ""),
                ("util_OccupancyId", l.OccupancyId),
                ("util_Country", l.CountryId <= 0 ? 1 : l.CountryId),
                ("util_State", l.StateId),
                ("util_City", l.DistrictId),
                ("util_Zone", Trunc(l.Zone, 10)),
                ("util_Building_desc", l.BuildingDescription ?? ""),
                ("util_Building_amount", l.BuildingAmount),
                ("util_OtherContents", l.OtherContentsDescription ?? ""),
                ("util_OtherContents_amount", l.OtherContentsAmount),
                ("util_TotalSumInsured", l.TotalSumInsured),
                ("util_Risk_rate", l.RiskRate),
                ("util_Risk_premium", l.RiskPremium),
                ("util_Discount", l.Discount),
                ("util_Discount_premium", l.DiscountPremium),
                ("util_AfterDiscount_rate", l.AfterDiscountRate),
                ("util_AfterDiscount_premium", l.AfterDiscountPremium),
                ("util_Earthquake_isDisc", l.Earthquake),
                ("util_Earthquake_amount", l.EarthquakeAmount),
                ("util_Earthquake_rate", l.EarthquakeRate),
                ("util_Earthquake_Premium", l.EarthquakePremium),
                ("util_Stfi_isDisc", l.Stfi),
                ("util_Stfi_Amount", l.StfiAmount),
                ("util_Stfi_rate", l.StfiRate),
                ("util_Stfi_premium", l.StfiPremium),
                ("util_flop_isDisc", l.Flop),
                ("util_flop_agp", l.Agp),
                ("util_flop_process", Trunc(l.Process, 20)),
                ("util_flop_period", l.Period),
                ("util_flop_rate", l.FlopRate),
                ("util_flop_premium", l.FlopPremium),
                ("util_flop_serviceTax", l.FlopServiceTax),
                ("util_flop_GrossPremium", l.FlopGrossPremium),
                ("util_NetPremium", l.NetPremium),
                ("util_Floter_rate", l.FloterRate),
                ("util_Floter_Premium", l.FloterPremium),
                ("util_KC_LoadRate", l.KcLoadRate),
                ("util_KC_LoadPrem", l.KcLoadPremium),
                ("util_GrossPremium", l.GrossPremium),
                ("util_ServiceTax_rate", l.ServiceTaxRate),
                ("util_ServiceTax", l.ServiceTax),
                ("util_PayablePremium", l.PayablePremium),
                ("util_Short_Rate_Premium", 0m),
                ("util_Short_Rate_GST_Premium", 0m),
                ("util_sortPeriodPremium", 0m),
                ("util_Eq_Discount", l.EarthquakeDiscount),
                ("util_Stfi_Discount", l.StfiDiscount)
            };
            await InsertAsync(db, tx, "Utilities_Industrial_Insured_Details_Location_Wise", cols);
        }
    }

    // [Utilities_Claim_Exp]
    private static async Task SaveClaimRowsAsync(SqlConnection db, IDbTransaction tx, UtilitiesIndustrialPremiumCalcViewModel m)
    {
        await db.ExecuteAsync(
            $"DELETE FROM [{DbSchema}].[Utilities_Claim_Exp] WHERE QuotationId = @q",
            new { q = m.QuotationId }, tx);

        foreach (var c in m.Claims.Where(x => !string.IsNullOrWhiteSpace(x.CompanyName)))
        {
            var cols = new List<(string Column, object? Value)>
            {
                ("QuotationId", m.QuotationId),
                ("QuoteId", m.QuoteId),
                ("Company_Name", Trunc(c.CompanyName, 500)),
                ("Year", Trunc(c.Year, 200)),
                ("Line_of_Business", c.LineOfBusiness ?? ""),
                ("Premium_bef_GST", c.PremiumBeforeGst),
                ("Claim_Paid", c.ClaimPaid),
                ("Claim_Outstanding", c.ClaimOutstanding),
                ("Incurred_Claims", c.IncurredClaims),
                ("Claims_Ratio", c.ClaimsRatio),
                ("Remarks", c.Remarks ?? "")
            };
            await InsertAsync(db, tx, "Utilities_Claim_Exp", cols);
        }
    }

    private static Task InsertAsync(SqlConnection db, IDbTransaction tx, string table, List<(string Column, object? Value)> cols)
    {
        var dp = new DynamicParameters();
        for (var i = 0; i < cols.Count; i++) dp.Add("v" + i, cols[i].Value);
        var sql = $"INSERT INTO [{DbSchema}].[{table}] ({string.Join(", ", cols.Select(c => $"[{c.Column}]"))}) " +
                  $"VALUES ({string.Join(", ", cols.Select((_, i) => "@v" + i))})";
        return db.ExecuteAsync(sql, dp, tx);
    }

    private static async Task<List<UtilitiesInsuredLocationViewModel>> ReadLocationRowsAsync(SqlConnection db, long quotationId, long quoteId)
    {
        var rows = await db.QueryAsync(
            $"SELECT * FROM [{DbSchema}].[Utilities_Industrial_Insured_Details_Location_Wise] " +
            "WHERE util_QuotationId = @quotationId AND util_QuoteId = @quoteId ORDER BY util_Location_Wise_ID",
            new { quotationId, quoteId });
        var list = new List<UtilitiesInsuredLocationViewModel>();
        foreach (var x in rows)
        {
            list.Add(new UtilitiesInsuredLocationViewModel
            {
                LocationId = GetLong(x, "util_Location_Wise_ID"),
                LocationNo = list.Count + 1,
                InsuredName = GetString(x, "util_Insured_Name"),
                OccupancyId = GetLong(x, "util_OccupancyId"),
                Occupancy = GetString(x, "util_Occupancy"),
                CountryId = (int)GetLong(x, "util_Country"),
                StateId = (int)GetLong(x, "util_State"),
                DistrictId = (int)GetLong(x, "util_City"),
                Zone = GetString(x, "util_Zone"),
                BuildingDescription = GetString(x, "util_Building_desc"),
                BuildingAmount = GetDecimal(x, "util_Building_amount"),
                OtherContentsDescription = GetString(x, "util_OtherContents"),
                OtherContentsAmount = GetDecimal(x, "util_OtherContents_amount"),
                TotalSumInsured = GetDecimal(x, "util_TotalSumInsured"),
                RiskRate = GetDecimal(x, "util_Risk_rate"),
                RiskPremium = GetDecimal(x, "util_Risk_premium"),
                Discount = GetDecimal(x, "util_Discount"),
                DiscountPremium = GetDecimal(x, "util_Discount_premium"),
                AfterDiscountRate = GetDecimal(x, "util_AfterDiscount_rate"),
                AfterDiscountPremium = GetDecimal(x, "util_AfterDiscount_premium"),
                Earthquake = GetBool(x, "util_Earthquake_isDisc"),
                EarthquakeAmount = GetDecimal(x, "util_Earthquake_amount"),
                EarthquakeRate = GetDecimal(x, "util_Earthquake_rate"),
                EarthquakePremium = GetDecimal(x, "util_Earthquake_Premium"),
                EarthquakeDiscount = GetDecimal(x, "util_Eq_Discount"),
                Stfi = GetBool(x, "util_Stfi_isDisc"),
                StfiAmount = GetDecimal(x, "util_Stfi_Amount"),
                StfiRate = GetDecimal(x, "util_Stfi_rate"),
                StfiPremium = GetDecimal(x, "util_Stfi_premium"),
                StfiDiscount = GetDecimal(x, "util_Stfi_Discount"),
                Flop = GetBool(x, "util_flop_isDisc"),
                Agp = GetDecimal(x, "util_flop_agp"),
                Process = GetString(x, "util_flop_process", "0"),
                Period = (int)GetLong(x, "util_flop_period"),
                FlopRate = GetDecimal(x, "util_flop_rate"),
                FlopPremium = GetDecimal(x, "util_flop_premium"),
                FlopServiceTax = GetDecimal(x, "util_flop_serviceTax"),
                FlopGrossPremium = GetDecimal(x, "util_flop_GrossPremium"),
                NetPremium = GetDecimal(x, "util_NetPremium"),
                FloterRate = GetDecimal(x, "util_Floter_rate"),
                FloterPremium = GetDecimal(x, "util_Floter_Premium"),
                KcLoadRate = GetDecimal(x, "util_KC_LoadRate"),
                KcLoadPremium = GetDecimal(x, "util_KC_LoadPrem"),
                GrossPremium = GetDecimal(x, "util_GrossPremium"),
                ServiceTaxRate = GetDecimal(x, "util_ServiceTax_rate"),
                ServiceTax = GetDecimal(x, "util_ServiceTax"),
                PayablePremium = GetDecimal(x, "util_PayablePremium")
            });
        }
        return list;
    }

    private static async Task<List<UtilitiesClaimExperienceViewModel>> ReadClaimRowsAsync(SqlConnection db, long quotationId, long quoteId)
    {
        var rows = await db.QueryAsync(
            $"SELECT * FROM [{DbSchema}].[Utilities_Claim_Exp] WHERE QuotationId = @quotationId AND QuoteId = @quoteId ORDER BY Utilities_Claim_Exp_Id",
            new { quotationId, quoteId });
        return rows.Select(x => new UtilitiesClaimExperienceViewModel
        {
            ClaimId = GetLong(x, "Utilities_Claim_Exp_Id"),
            CompanyName = GetString(x, "Company_Name"),
            Year = GetString(x, "Year"),
            LineOfBusiness = GetString(x, "Line_of_Business"),
            PremiumBeforeGst = GetDecimal(x, "Premium_bef_GST"),
            ClaimPaid = GetDecimal(x, "Claim_Paid"),
            ClaimOutstanding = GetDecimal(x, "Claim_Outstanding"),
            IncurredClaims = GetDecimal(x, "Incurred_Claims"),
            ClaimsRatio = GetDecimal(x, "Claims_Ratio"),
            Remarks = GetString(x, "Remarks")
        }).ToList();
    }

    private static async Task ExecAsync(SqlConnection db, IDbTransaction tx, string proc, params object?[] values)
    {
        var (sql, dp) = BuildPositionalExec(proc, values);
        try { await db.ExecuteAsync(sql, dp, tx, commandTimeout: 120); }
        catch (SqlException ex) { throw new InvalidOperationException($"{proc} failed: {ex.Message}", ex); }
    }

    private static async Task<long> ExecScalarLongAsync(SqlConnection db, IDbTransaction tx, string proc, params object?[] values)
    {
        var (sql, dp) = BuildPositionalExec(proc, values);
        try
        {
            var result = await db.ExecuteScalarAsync<object?>(sql, dp, tx, commandTimeout: 120);
            if (result is null || result is DBNull) return 0;
            return long.TryParse(Convert.ToString(result, CultureInfo.InvariantCulture), out var value) ? value : 0;
        }
        catch (SqlException ex) { throw new InvalidOperationException($"{proc} failed: {ex.Message}", ex); }
    }

    private static (string Sql, DynamicParameters Parameters) BuildPositionalExec(string proc, object?[] values)
    {
        var names = values.Select((_, i) => "@p" + i).ToArray();
        var dp = new DynamicParameters();
        for (var i = 0; i < values.Length; i++)
        {
            var v = values[i];
            dp.Add("p" + i, v is DBNull ? null : v);
        }
        return ($"EXEC {proc} {string.Join(", ", names)}", dp);
    }

    private static DateTime? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (DateTime.TryParseExact(value, new[] { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "MM/dd/yyyy" },
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
        return DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out date) ? date : null;
    }

    // NOTE: every helper below takes the Dapper row as a plain `object` and reads values through the
    // statically-typed GetValue(object, string), so the C# runtime binder never has to pick an overload.
    private static string GetDate(object row, string name)
    {
        object? value = GetValue(row, name);
        if (value is DateTime dt) return dt.ToString("yyyy-MM-dd");
        string? text = Convert.ToString(value, CultureInfo.InvariantCulture);
        return DateTime.TryParse(text, out dt) ? dt.ToString("yyyy-MM-dd") : "";
    }

    private static string FirstDate(object row, params string[] names)
    {
        foreach (var name in names)
        {
            var d = GetDate(row, name);
            if (d.Length > 0) return d;
        }
        return "";
    }

    private static string GetString(object row, string name, string fallback = "")
    {
        object? value = GetValue(row, name);
        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? fallback;
    }

    private static string FirstString(object row, params string[] names)
    {
        foreach (var name in names)
        {
            object? v = GetValue(row, name);
            if (v is not null && v is not DBNull) return Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
        }
        return "";
    }

    private static long GetLong(object row, string name)
    {
        object? value = GetValue(row, name);
        string? text = Convert.ToString(value, CultureInfo.InvariantCulture);
        return long.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out long x) ? x : 0L;
    }

    private static decimal GetDecimal(object row, string name, decimal fallback = 0m)
    {
        object? value = GetValue(row, name);
        string? text = Convert.ToString(value, CultureInfo.InvariantCulture);
        return decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal x) ? x : fallback;
    }

    private static bool GetBool(object row, string name)
    {
        object? value = GetValue(row, name);
        if (value is bool b) return b;
        string? text = Convert.ToString(value, CultureInfo.InvariantCulture);
        if (bool.TryParse(text, out bool x)) return x;
        return text == "1";
    }

    private static object? GetValue(object row, string name)
    {
        if (row is IDictionary<string, object> dict)
        {
            var found = dict.FirstOrDefault(x => string.Equals(x.Key, name, StringComparison.OrdinalIgnoreCase));
            return found.Key is null ? null : found.Value;
        }
        return null;
    }

    private static string ReadProperty(object row, string name, string fallback)
    {
        var value = GetValue(row, name);
        return value is null ? fallback : Convert.ToString(value, CultureInfo.InvariantCulture) ?? fallback;
    }
}
