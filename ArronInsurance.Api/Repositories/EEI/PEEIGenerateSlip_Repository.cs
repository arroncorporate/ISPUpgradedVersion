using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using ArronInsurance.Api.Peei.DTOs;

namespace ArronInsurance.Api.Peei.Repositories;

/// <summary>
/// Everything here uses the SAME stored procedures / tables as PEEI_Risk_Calc_Master.aspx.cs.
/// If a name below is wrong for your database, change it in the Sp / Tbl blocks only.
/// </summary>
public class PEEIGenerateSlip_Repository : IPEEIGenerateSlip_Repository
{
    private const string Schema = "C358413_imguru";

    // ---- stored procedures already used by the .aspx.cs (LINQ dbbridgeDataContext) ----
    private static class Sp
    {
        public const string Countries = Schema + ".SelectCountry";
        public const string States = Schema + ".SelectState";
        public const string Districts = Schema + ".sp_get_District_byStateId";
        public const string FireZone = Schema + ".sp_get_fireZone";
        public const string InsuranceCompany = Schema + ".SP_Get_Insurance_Company_New";
        public const string EqRates = Schema + ".SP_Get_Fire_EarthQuakeRate_Master";
        public const string ServiceTax = Schema + ".SP_Get_ServiceTax_master";
        public const string FireRisk = Schema + ".sp_get_Fire_Industrial_RiskDiscription_byDescription";   // fire_BuildingRate (base fire rate by occupancy)
        public const string PeeiRisk = Schema + ".sp_get_PEEI_Risk_Master_RiskDiscription_byId";   // PEEI_StfiRate
        public const string TerrorRate = Schema + ".SP_Get_EEI_Risk_Desc_Master_AutoComplete";        // EEI_Terrorism_Rate
        public const string Addons = Schema + ".sp_getAll_PEEI_Addon_Master";
        public const string Clauses = Schema + ".sp_getAll_PEEI_Clauses_master";
        public const string ClientByLocation = Schema + ".SP_Get_Premium_Registration_Master_ClientDetail_ByLocation";

        public const string HeaderInsert = Schema + ".sp_insert_PEEI_QuotationHeader_Master";
        public const string HeaderUpdate = Schema + ".sp_update_PEEI_QuotationHeader_Master";
        public const string MasterInsert = "[" + Schema + "].[sp_insert_PEEI_Quotation_master]";
        public const string MasterUpdate = "[" + Schema + "].[sp_update_PEEI_Quotation_master]";
        public const string AddonInsert = Schema + ".sp_insert_PEEI_Quotation_Addon_master";
        public const string AddonDelete = Schema + ".sp_delete_PEEI_Quotation_Addon_byQuotationId";

        // view + generate slip pages
        public const string QuoteList = Schema + ".SP_GetAll_PEEI_Quotation_ForList";
        public const string NewHeader = Schema + ".sp_getAll_PEEI_New_Header";
        public const string DeleteQuotation = Schema + ".sp_delete_PEEI_Quotation";
        public const string QuotationByQuotationId = Schema + ".sp_get_PEEI_Quotation_byQuotationId";
        public const string QuotationAddons = Schema + ".sp_get_PEEI_Quotation_Addons_byQuotationId";
    }

    // ---- tables the .aspx.cs reads/writes directly (LINQ entity or inline SQL) ----
    private static class Tbl
    {
        public const string ListedEntity = "[" + Schema + "].[ListedEntityMaster]";                 // ID, ListedEntity
        public const string EntityMigration = "[" + Schema + "].[EntityMigrationMaster]";               // ID, ListedEntityId, CoCode, EntityName
        public const string Quotation = "[" + Schema + "].[PEEI_Quotation_master]";
        public const string QuoteHeader = "[" + Schema + "].[PEEI_QuotationHeader_Master]";   // has the QuoteNumber column
        public const string LocationWise = "[" + Schema + "].[PEEI_Insured_Details_Location_Wise]";
        public const string ClaimExp = "[" + Schema + "].[PEEI_Claim_Exp]";
    }

    // The aspx looks up Terror rate with this fixed text (see getBasicRate / getEqRate).
    private const string TerrorSearchText = "pcs for personal use with or without service contract";
    private const char ClaimRemarksSeparator = '\u241F';   // Line of Business is packed into Remarks, same as the aspx
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly JsonSerializerOptions JsonRead = new() { PropertyNameCaseInsensitive = true };

    private readonly IConfiguration _configuration;
    public PEEIGenerateSlip_Repository(IConfiguration configuration) => _configuration = configuration;

    private string ConnectionString =>
        _configuration.GetConnectionString("InsuranceDb")
        ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");

    // =====================================================================
    //  LOOKUPS
    // =====================================================================
    public Task<List<ListedEntityDto>> GetListedEntitiesAsync() =>
        SqlAsync($"SELECT ID, ListedEntity FROM {Tbl.ListedEntity} ORDER BY ListedEntity", null,
            r => new ListedEntityDto { Id = GetInt(r, "ID"), ListedEntity = GetString(r, "ListedEntity") });

    public Task<List<CompanyCodeDto>> GetCompanyCodesAsync(int entityId) =>
        SqlAsync($"SELECT CoCode, EntityName FROM {Tbl.EntityMigration} WHERE ListedEntityId = @E ORDER BY EntityName",
            c => c.Parameters.AddWithValue("@E", entityId),
            r => new CompanyCodeDto { Id = GetString(r, "CoCode"), CompanyName = GetString(r, "EntityName") });

    /// <summary>Send Mail popup: same stored procedure the CGL module uses (SP_SEARCH_EMAILMASTER).</summary>
    public Task<List<PeeiEmailRecipientDto>> SearchEmailRecipientsAsync(string searchTerm) =>
        QueryAsync(ArronInsurance.Api.Data.StoredProcedureNamesOld.SP_SEARCH_EMAILMASTER,
            r => new PeeiEmailRecipientDto
            {
                EmailAddress = GetString(r, "EmailAddress"),
                GroupName = GetString(r, "GroupName"),
                DisplayName = GetString(r, "DisplayName")
            }, searchTerm);

    public async Task<List<LookupDto>> GetInsuranceCompaniesAsync()
    {
        var rows = await QueryAsync(Sp.InsuranceCompany, r => ToLookup(r, "PK_CompanyID", "CompanyName"));
        // same exclusions as FillInsuraceComapny() in the aspx.cs
        string[] skip = { "life", "adani", "health", "uiic", "united india", "hdfc general", "testing company" };
        return rows.Where(x => !skip.Any(s => x.Name.ToLowerInvariant().Contains(s)))
                   .OrderBy(x => x.Name).ToList();
    }

    public async Task<List<LookupDto>> GetCountriesAsync()
    {
        try { return await QueryAsync(Sp.Countries, r => ToLookup(r, "PK_CountryID", "CountryName")); }
        catch { return await LookupFromTableAsync("PK_CountryID", "CountryName"); }   // procedure not found: read the table directly
    }

    public async Task<List<LookupDto>> GetStatesAsync()
    {
        try { return await QueryAsync(Sp.States, r => ToLookup(r, "PK_StateID", "Statename")); }
        catch { return await LookupFromTableAsync("PK_StateID", "Statename"); }
    }

    public Task<List<LookupDto>> GetDistrictsAsync(int stateId) =>
        QueryAsync(Sp.Districts, r => ToLookup(r, "PK_DistrictId", "DistrictName"), stateId);

    public async Task<string> GetFireZoneAsync(int countryId, int stateId, int districtId)
    {
        var rows = await QueryAsync(Sp.FireZone, r => GetString(r, "fire_zoneName"), countryId, stateId, districtId);
        return rows.FirstOrDefault(z => z != "") ?? "";
    }

    /// <summary>Latest EQ rate row effective on asOn (falls back to newest row), by zone I..IV - same as getEqRate().</summary>
    public async Task<decimal> GetEqRateAsync(string zone, DateTime asOn)
    {
        var rows = await QueryAsync(Sp.EqRates, r => (On: GetDate(r, "Fire_ApplicableDate"),
            Z: new[] { GetDecimal(r, "Fire_Zone1Rate"), GetDecimal(r, "Fire_Zone2Rate"),
                       GetDecimal(r, "Fire_Zone3Rate"), GetDecimal(r, "Fire_Zone4Rate") }));
        if (rows.Count == 0) return 0m;

        var eligible = rows.Where(x => x.On <= asOn).OrderByDescending(x => x.On).ToList();
        var pick = eligible.Count > 0 ? eligible[0] : rows.OrderByDescending(x => x.On).First();

        return (zone ?? "").Trim().ToUpperInvariant() switch
        {
            "I" => pick.Z[0],
            "II" => pick.Z[1],
            "III" => pick.Z[2],
            "IV" => pick.Z[3],
            _ => 0m
        };
    }

    public async Task<PeeiRatesDto> GetRatesAsync(DateTime asOn)
    {
        var rates = new PeeiRatesDto();

        // GST % - newest row with ApplicableFrom_Date <= asOn (GetServiceTax in the aspx)
        var tax = await QueryAsync(Sp.ServiceTax, r => (On: GetDate(r, "ApplicableFrom_Date"), Per: GetDecimal(r, "ServiceTaxPer")));
        var t = tax.Where(x => x.On <= asOn).OrderByDescending(x => x.On).ToList();
        if (t.Count > 0) rates.Gst = t[0].Per;

        // STFI rate (getBasicRate: sp_get_PEEI_Risk_Master_RiskDiscription_byId(1).PEEI_StfiRate)
        // Column name is looked up flexibly so a slightly different name never leaves the rate at 0.
        var stfi = await QueryAsync(Sp.PeeiRisk, r =>
        {
            var o = Ord(r, "PEEI_StfiRate");
            if (o < 0) for (var i = 0; i < r.FieldCount; i++) { var n = r.GetName(i).ToLowerInvariant(); if (n.Contains("stfi") && n.Contains("rate")) { o = i; break; } }
            return o < 0 || r.IsDBNull(o) ? 0m : Convert.ToDecimal(r.GetValue(o), Inv);
        }, 1);
        if (stfi.Count > 0) rates.Stfi = stfi[0];

        // The aspx (GetServiceTax) loads the STFI rate by date via cs.GetSTFIRate("EEI", date). If the PEEI procedure gave 0,
        // look for any table that has an STFI rate column and take the newest non-zero value from it.
        if (rates.Stfi == 0m) rates.Stfi = await FindStfiRateFromTablesAsync();

        // Terror rate (getBasicRate: SP_Get_EEI_Risk_Desc_Master_AutoComplete(...)[0].EEI_Terrorism_Rate)
        var terror = await QueryAsync(Sp.TerrorRate, r => GetDecimal(r, "EEI_Terrorism_Rate"), TerrorSearchText);
        if (terror.Count > 0) rates.Terror = terror[0];

        return rates;
    }

    /// <summary>Base fire rate for an occupancy description (getBasicRate: sp_get_Fire_Industrial_RiskDiscription_byDescription.fire_BuildingRate).</summary>
    public async Task<decimal> GetFireBaseRateAsync(string occupancy)
    {
        if (string.IsNullOrWhiteSpace(occupancy)) return 0m;
        var rows = await QueryAsync(Sp.FireRisk, r => GetDecimal(r, "fire_BuildingRate"), occupancy.Trim());
        return rows.Count > 0 ? Math.Round(rows[0], 6) : 0m;
    }

    private async Task<decimal> FindStfiRateFromTablesAsync()
    {
        try
        {
            var cols = await SqlAsync(
                @"SELECT TOP 5 TABLE_SCHEMA + '.' + TABLE_NAME AS T, COLUMN_NAME AS C
                  FROM INFORMATION_SCHEMA.COLUMNS
                  WHERE COLUMN_NAME LIKE '%Stfi%rate%' AND TABLE_NAME NOT LIKE 'PEEI_Quotation%' AND TABLE_NAME NOT LIKE '%Location%'
                  ORDER BY CASE WHEN TABLE_NAME LIKE '%PEEI%Risk%' THEN 0 WHEN TABLE_NAME LIKE '%Risk%' THEN 1 ELSE 2 END, TABLE_NAME",
                null, r => (T: GetString(r, "T"), C: GetString(r, "C")));
            foreach (var (t, c) in cols)
            {
                var p = t.Split('.');
                var v = await SqlAsync($"SELECT TOP 1 [{c}] AS V FROM [{p[0]}].[{p[1]}] WHERE ISNULL([{c}],0) <> 0 ORDER BY 1 DESC", null, r => GetDecimal(r, "V"));
                if (v.Count > 0 && v[0] != 0m) return v[0];
            }
        }
        catch { /* leave 0 */ }
        return 0m;
    }

    public Task<List<PeeiAddonDto>> GetAddonsAsync() =>
        QueryAsync(Sp.Addons, r => new PeeiAddonDto
        {
            Id = GetInt(r, "PEEI_AddonID"),
            Name = GetString(r, "PEEI_AddonName"),
            Type = long.TryParse(GetStringAny(r, "PEEI_Addon_Type", "PEEI_AddonType", "AddonType"), out var ty) ? ty : 0,
            Rate = GetDecimalAny(r, "PEEI_Addon_Rate", "PEEI_Rate", "Rate")
        });

    public Task<List<PeeiClauseDto>> GetClausesAsync() =>
        QueryAsync(Sp.Clauses, r => new PeeiClauseDto
        {
            Id = GetInt(r, "PEEI_ClauseId"),
            Name = GetString(r, "PEEI_ClauseName"),
            AddonId = GetInt(r, "PEEI_AddonId")
        });

    public async Task<PeeiClientDto?> FindClientAsync(int locationId, string clientName)
    {
        var rows = await QueryAsync(Sp.ClientByLocation, r => new PeeiClientDto
        {
            ClientId = GetLong(r, "PK_ClientID"),
            GroupId = GetLong(r, "FK_GroupID"),
            ClientName = GetString(r, "ClientName")
        }, locationId, clientName);
        return rows.FirstOrDefault();
    }

    // =====================================================================
    //  SAVE  (one transaction: header + master + locations + claims + addons)
    //  Same order as saveData()/updateData() in the aspx.cs.
    // =====================================================================
    public async Task<(int QuotationId, long QuoteId)> SaveQuotationAsync(PeeiSavePackage k, PeeiCaller caller)
    {
        await using var con = await OpenAsync();
        await using var tx = (SqlTransaction)await con.BeginTransactionAsync();
        try
        {
            var q = k.Request;
            bool quoteStatus = caller.LoginType != 6;       // Marketing users (6) save as "not quoted yet"
            long quoteId;
            long quotationId = q.Id;

            if (q.Id <= 0)
            {
                quoteId = await InsertHeaderAsync(con, tx, k, caller, quoteStatus);
                quotationId = await InsertMasterAsync(con, tx, k, caller, quoteId, quoteStatus);
            }
            else
            {
                quoteId = await QuoteIdAsync(con, tx, q.Id);
                if (quoteId <= 0) throw new InvalidOperationException("Quotation " + q.Id + " was not found.");
                await UpdateHeaderAsync(con, tx, k, caller, quoteId, quoteStatus);
                await UpdateMasterAsync(con, tx, k, caller, quoteId, quotationId, quoteStatus);
            }

            await ReplaceLocationsAsync(con, tx, quotationId, quoteId, k.Locations);
            await ReplaceClaimsAsync(con, tx, quotationId, quoteId, k.Claims);
            await ReplaceAddonsAsync(con, tx, quotationId, k.Addons);

            await tx.CommitAsync();
            return ((int)quotationId, quoteId);
        }
        catch
        {
            try { await tx.RollbackAsync(); } catch { /* ignore rollback failure */ }
            throw;
        }
    }

    public async Task<long> GetQuoteIdAsync(int quotationId)
    {
        await using var con = await OpenAsync();
        return await QuoteIdAsync(con, null, quotationId);
    }

    private static async Task<long> QuoteIdAsync(SqlConnection con, SqlTransaction? tx, long quotationId)
    {
        await using var cmd = new SqlCommand($"SELECT TOP 1 PEEI_QuoteId FROM {Tbl.Quotation} WHERE PEEI_QuotationId = @Q", con, tx);
        cmd.Parameters.AddWithValue("@Q", quotationId);
        var o = await cmd.ExecuteScalarAsync();
        return o == null || o == DBNull.Value ? 0 : Convert.ToInt64(o, Inv);
    }

    // =====================================================================

    //  QUOTE NUMBER  (column PEEI_QuotationHeader_Master.QuoteNumber)

    // =====================================================================

    private static string? _headerIdColumn;



    /// <summary>Identity (primary key) column of the header table - looked up once, so no column name is guessed.</summary>

    private static async Task<string> HeaderIdColumnAsync(SqlConnection con, SqlTransaction? tx)

    {

        if (_headerIdColumn != null) return _headerIdColumn;

        await using var cmd = new SqlCommand("SELECT TOP 1 name FROM sys.identity_columns WHERE object_id = OBJECT_ID(@T)", con, tx);

        cmd.Parameters.AddWithValue("@T", Tbl.QuoteHeader);

        var o = await cmd.ExecuteScalarAsync();

        _headerIdColumn = o == null || o == DBNull.Value ? "PEEI_QuoteId" : Convert.ToString(o, Inv)!;

        return _headerIdColumn;

    }



    /// <summary>Saved quote number of one quote ("" when none).</summary>

    public async Task<string> GetQuoteNumberAsync(long quoteId)

    {

        await using var con = await OpenAsync();

        var col = await HeaderIdColumnAsync(con, null);

        await using var cmd = new SqlCommand($"SELECT TOP 1 QuoteNumber FROM {Tbl.QuoteHeader} WHERE [{col}] = @Q", con);

        cmd.Parameters.AddWithValue("@Q", quoteId);

        return Convert.ToString(await cmd.ExecuteScalarAsync(), Inv) ?? "";

    }



    /// <summary>QuoteId -> QuoteNumber for the quotation list page.</summary>

    public async Task<Dictionary<long, string>> GetQuoteNumbersAsync()

    {

        var map = new Dictionary<long, string>();

        await using var con = await OpenAsync();

        var col = await HeaderIdColumnAsync(con, null);

        await using var cmd = new SqlCommand($"SELECT [{col}], QuoteNumber FROM {Tbl.QuoteHeader} WHERE QuoteNumber IS NOT NULL AND QuoteNumber <> ''", con);

        await using var rd = await cmd.ExecuteReaderAsync();

        while (await rd.ReadAsync())

            map[Convert.ToInt64(rd.GetValue(0), Inv)] = Convert.ToString(rd.GetValue(1), Inv) ?? "";

        return map;

    }



    // ---------- header (positional LINQ-style procedures) ----------
    private async Task<long> InsertHeaderAsync(SqlConnection con, SqlTransaction tx, PeeiSavePackage k, PeeiCaller c, bool quoteStatus)
    {
        var q = k.Request;
        var now = DateTime.Now;
        await using var cmd = Spc(con, tx, Sp.HeaderInsert,
            now, "Corporate", k.EntityName, now, q.ClientAddress, "ARRON INSURANCE", "Select Plant", "",
            now, c.LoginId, quoteStatus, q.Mobile, q.Email, k.Client.ClientId, k.Client.GroupId, 0, c.ProductId, "", c.LocationId);
        var rv = cmd.Parameters.Add("@RETURN_VALUE", SqlDbType.Int);
        rv.Direction = ParameterDirection.ReturnValue;
        await cmd.ExecuteNonQueryAsync();
        var id = Convert.ToInt64(rv.Value, Inv);
        if (id <= 0) throw new InvalidOperationException("Quotation header was not created.");
        return id;
    }

    private async Task UpdateHeaderAsync(SqlConnection con, SqlTransaction tx, PeeiSavePackage k, PeeiCaller c, long quoteId, bool quoteStatus)
    {
        var q = k.Request;
        var now = DateTime.Now;
        await using var cmd = Spc(con, tx, Sp.HeaderUpdate,
            quoteId, "Corporate", k.EntityName, now, q.ClientAddress, "ARRON INSURANCE", "Select Plant", "",
            now, c.LoginId, quoteStatus, q.Mobile, q.Email, k.Client.ClientId, k.Client.GroupId, 0, c.ProductId, "");
        await cmd.ExecuteNonQueryAsync();
    }

    // ---------- PEEI_Quotation_master (named parameters, copied from the aspx.cs) ----------
    private async Task<long> InsertMasterAsync(SqlConnection con, SqlTransaction tx, PeeiSavePackage k, PeeiCaller c, long quoteId, bool status)
    {
        var q = k.Request; var t = k.Totals;
        var last = k.Locations.Last();                       // aspx used the LAST location for Occupancy/State/City/Zone
        await using var cmd = new SqlCommand(Sp.MasterInsert, con, tx) { CommandType = CommandType.StoredProcedure };

        void P(string n, object? v) => cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        void Nul(string n, SqlDbType type, int size = 0) { var p = size > 0 ? cmd.Parameters.Add(n, type, size) : cmd.Parameters.Add(n, type); p.Value = DBNull.Value; }

        P("@PEEI_QuoteId", quoteId);
        P("@PEEI_Cdate", DateTime.Now);
        P("@PEEI_PolicyType", q.PolicyType);
        P("@PEEI_Occupancy", string.IsNullOrWhiteSpace(last.Occupancy) ? null : last.Occupancy.Trim());
        P("@PEEI_ExpiringInsurer_Details", "test");
        P("@PEEI_Financier_Details", "test");
        P("@PEEI_OccupancyId", 0L);
        P("@PEEI_InsuranceCompany", long.TryParse(q.InsuranceCompanyId, out var ic) ? ic : 0L);
        P("@PEEI_previous_policy_Date", DateTime.Now);
        P("@PEEI_Hypotication", "");
        P("@PEEI_InceptionDate", k.Inception);
        P("@PEEI_ExpirtyDate", k.Expiry);
        P("@PEEI_ShortPeriodInsurance", 0);
        P("@PEEI_Country", 1);
        P("@PEEI_State", last.StateId);
        P("@PEEI_City", last.DistrictId);
        P("@PEEI_Zone", Left(last.EqZone, 10));

        P("@PEEI_TotalSumInsured", t.SumInsured);
        P("@PEEI_Risk_rate", t.FireRate);
        P("@PEEI_Risk_premium", t.FireGross);
        P("@PEEI_Discount", q.DiscFire);
        P("@PEEI_Discount_premium", t.FireDiscount);
        P("@PEEI_AfterDiscount_rate", 0m);
        P("@PEEI_AfterDiscount_premium", t.Fire);

        P("@PEEI_Earthquake_isDisc", q.Eq);
        P("@PEEI_Earthquake_amount", t.SumInsured);
        P("@PEEI_Earthquake_rate", t.EqRate);
        P("@PEEI_Earthquake_Premium", t.Eq);

        P("@PEEI_Stfi_isDisc", q.Stfi);
        P("@PEEI_Stfi_Amount", t.SumInsured);
        P("@PEEI_Stfi_rate", t.StfiRate);
        P("@PEEI_Stfi_premium", t.Stfi);

        Nul("@PEEI_flop_process", SqlDbType.NVarChar, 20);
        Nul("@PEEI_flop_period", SqlDbType.Int);
        Nul("@PEEI_flop_serviceTax", SqlDbType.Decimal);
        Nul("@PEEI_flop_GrossPremium", SqlDbType.Decimal);

        P("@PEEI_NetPremium", t.Net);
        P("@PEEI_ServiceTax_rate", t.GstPer);
        P("@PEEI_ServiceTax", t.Gst);
        P("@PEEI_KC_LoadRate", 4.00m);
        P("@PEEI_PayablePremium", t.Payable);

        P("@PEEI_Clauses", k.Clauses);
        P("@PEEI_Status", status);
        P("@Renew_Status", false);
        P("@Renew_Date", new DateTime(1800, 1, 1));
        P("@FK_LocationID", c.LocationId);

        P("@PEEI_SumInsuredSlab", "");
        P("@PEEI_CoverageDetails", "");
        P("@PEEI_EQ_Discount", q.DiscEq);
        P("@PEEI_Stfi_Discount", q.DiscStfi);
        Nul("@PrevPolFrom", SqlDbType.DateTime);
        Nul("@PrevPolTo", SqlDbType.DateTime);
        Nul("@PropPolFrom", SqlDbType.DateTime);
        Nul("@PropPolTo", SqlDbType.DateTime);
        P("@Subject_Matter_Insured", q.SubjectMatter);
        P("@Coverage", q.Coverage);
        P("@SpecialConditions", q.SpecialConditions);

        P("@PEEI_Entity", k.EntityId);
        P("@PEEI_Cocode_CoName", k.CompanyCodeNames);
        Nul("@PEEI_CompanyName", SqlDbType.NVarChar, -1);
        P("@PEEI_Terror_isDisc", q.Terror);
        P("@PEEI_Terror_rate", t.TerrorRate);
        P("@PEEI_Terror_premium", t.Terror);
        P("@PEEI_Terror_Discount", q.DiscTerror);

        P("@PEEI_InsuranceCompanyName", k.InsuranceCompanyName);
        P("@PEEI_Theft_Deductible", q.DeductibleTheft);
        P("@PEEI_OtherClaimsDeductible", q.DeductibleOther);
        P("@PEEI_Note", q.SpecialNote);

        var ret = new SqlParameter("@ReturnVal", SqlDbType.BigInt) { Direction = ParameterDirection.ReturnValue };
        cmd.Parameters.Add(ret);
        await cmd.ExecuteNonQueryAsync();

        var id = Convert.ToInt64(ret.Value, Inv);
        if (id <= 0) throw new InvalidOperationException("Quotation was not created.");
        return id;
    }

    private async Task UpdateMasterAsync(SqlConnection con, SqlTransaction tx, PeeiSavePackage k, PeeiCaller c, long quoteId, long quotationId, bool status)
    {
        var q = k.Request; var t = k.Totals;
        var last = k.Locations.Last();
        await using var cmd = new SqlCommand(Sp.MasterUpdate, con, tx) { CommandType = CommandType.StoredProcedure, CommandTimeout = 120 };

        void P(string n, object? v) => cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        void Nul(string n, SqlDbType type, int size = 0) { var p = size > 0 ? cmd.Parameters.Add(n, type, size) : cmd.Parameters.Add(n, type); p.Value = DBNull.Value; }

        P("@quotationId", quotationId);
        P("@PEEI_QuoteId", quoteId);
        P("@PEEI_Cdate", DateTime.Now);
        P("@PEEI_PolicyType", string.IsNullOrWhiteSpace(q.PolicyType) ? null : q.PolicyType.Trim());
        P("@PEEI_Occupancy", string.IsNullOrWhiteSpace(last.Occupancy) ? null : last.Occupancy.Trim());
        P("@PEEI_ExpiringInsurer_Details", "test");
        P("@PEEI_Financier_Details", "test");
        P("@PEEI_OccupancyId", 0L);
        P("@PEEI_InsuranceCompany", long.TryParse(q.InsuranceCompanyId, out var ic) ? ic : 0L);
        P("@PEEI_previous_policy", "");
        P("@PEEI_previous_policy_Date", DateTime.Now);
        P("@PEEI_Hypotication", "hypotication");
        P("@PEEI_InceptionDate", k.Inception);
        P("@PEEI_ExpirtyDate", k.Expiry);
        P("@PEEI_ShortPeriodInsurance", 0);
        P("@PEEI_Country", 1);
        P("@PEEI_State", last.StateId);
        P("@PEEI_City", last.DistrictId);
        P("@PEEI_Zone", Left(last.EqZone, 10));

        // location-wise amounts live in PEEI_Insured_Details_Location_Wise, master keeps the placeholders
        P("@PEEI_Building_desc", ""); P("@PEEI_Building_amount", 0m);
        P("@PEEI_PlantAndMachinery_desc", ""); P("@PEEI_PlantAndMachinery_amount", 0m);
        P("@PEEI_StockAndPocess_desc", ""); P("@PEEI_StockAndPocess_amount", 0m);
        P("@PEEI_Furniture_desc", ""); P("@PEEI_Furniture_amount", 0m);
        P("@PEEI_OtherContents", ""); P("@PEEI_OtherContents_amount", 0m);
        P("@PEEI_MBD_desc", "MBD"); P("@PEEI_MBD_amount", 0m);
        P("@PEEI_MLOP_desc", "MLOP"); P("@PEEI_MLOP_amount", 0m);

        P("@PEEI_TotalSumInsured", t.SumInsured);
        P("@PEEI_Risk_rate", t.FireRate);
        P("@PEEI_Risk_premium", t.FireGross);
        P("@PEEI_Discount", q.DiscFire);
        P("@PEEI_Discount_premium", t.FireDiscount);
        P("@PEEI_AfterDiscount_rate", 0m);
        P("@PEEI_AfterDiscount_premium", t.Fire);

        P("@PEEI_Earthquake_isDisc", q.Eq);
        P("@PEEI_Earthquake_amount", t.SumInsured);
        P("@PEEI_Earthquake_rate", t.EqRate);
        P("@PEEI_Earthquake_Premium", t.Eq);

        P("@PEEI_Stfi_isDisc", q.Stfi);
        P("@PEEI_Stfi_Amount", t.SumInsured);
        P("@PEEI_Stfi_rate", t.StfiRate);
        P("@PEEI_Stfi_premium", t.Stfi);

        P("@PEEI_MB_isDisc", false);
        Nul("@PEEI_MB_Amount", SqlDbType.Decimal); Nul("@PEEI_MB_rate", SqlDbType.Decimal); Nul("@PEEI_MB_premium", SqlDbType.Decimal);
        P("@PEEI_MBD_isDisc", false); P("@PEEI_MBD_rate", 0m); P("@PEEI_MBD_premium", 0m);
        P("@PEEI_MLOP_isDisc", false); P("@PEEI_MLOP_rate", 0m); P("@PEEI_MLOP_premium", 0m);

        P("@PEEI_flop_isDisc", false);
        Nul("@PEEI_flop_agp", SqlDbType.Decimal);
        Nul("@PEEI_flop_process", SqlDbType.NVarChar, 20);
        P("@PEEI_flop_period", 0);
        Nul("@PEEI_flop_rate", SqlDbType.Decimal);
        Nul("@PEEI_flop_premium", SqlDbType.Decimal);
        Nul("@PEEI_flop_serviceTax", SqlDbType.Decimal);
        Nul("@PEEI_flop_GrossPremium", SqlDbType.Decimal);

        P("@PEEI_NetPremium", t.Net);
        P("@PEEI_ServiceTax_rate", t.GstPer);
        P("@PEEI_ServiceTax", t.Gst);
        Nul("@PEEI_KC_LoadRate", SqlDbType.Decimal);
        Nul("@PEEI_KC_LoadPrem", SqlDbType.Decimal);
        P("@PEEI_PayablePremium", t.Payable);
        Nul("@PEEI_Short_Rate_Premium", SqlDbType.Decimal);
        Nul("@PEEI_Short_Rate_GST_Premium", SqlDbType.Decimal);
        Nul("@PEEI_sortPeriodPremium", SqlDbType.Decimal);

        P("@PEEI_Clauses", k.Clauses);
        P("@PEEI_Status", status);
        P("@Generate_Slip_Status", "");
        P("@Renew_Status", false);
        P("@Renew_Date", DateTime.Now);
        P("@FK_LocationID", c.LocationId);

        P("@PEEI_SumInsuredSlab", "");
        P("@PEEI_CoverageDetails", "");
        P("@PEEI_EQ_Discount", q.DiscEq);
        P("@PEEI_Stfi_Discount", q.DiscStfi);
        Nul("@PEEI_MBD_Discount", SqlDbType.Decimal);
        Nul("@PEEI_MLOP_Discount", SqlDbType.Decimal);
        Nul("@PEEI_FLOP_Desc", SqlDbType.NVarChar, -1);

        Nul("@PrevPolFrom", SqlDbType.DateTime);
        Nul("@PrevPolTo", SqlDbType.DateTime);
        Nul("@PropPolFrom", SqlDbType.DateTime);
        Nul("@PropPolTo", SqlDbType.DateTime);
        Nul("@PropPol_InceptionDate", SqlDbType.DateTime);
        Nul("@PropPol_ExpiryDate", SqlDbType.DateTime);

        P("@Subject_Matter_Insured", string.IsNullOrWhiteSpace(q.SubjectMatter) ? null : q.SubjectMatter.Trim());
        P("@Coverage", string.IsNullOrWhiteSpace(q.Coverage) ? null : q.Coverage.Trim());
        P("@SpecialConditions", string.IsNullOrWhiteSpace(q.SpecialConditions) ? null : q.SpecialConditions.Trim());

        P("@PEEI_Entity", k.EntityId);
        P("@PEEI_Cocode_CoName", k.CompanyCodeNames);
        Nul("@PEEI_CompanyName", SqlDbType.NVarChar, -1);
        P("@PEEI_Terror_isDisc", q.Terror);
        P("@PEEI_Terror_rate", t.TerrorRate);
        P("@PEEI_Terror_premium", t.Terror);
        P("@PEEI_Terror_Discount", q.DiscTerror);

        P("@PEEI_InsuranceCompanyName", k.InsuranceCompanyName);
        P("@PEEI_Theft_Deductible", q.DeductibleTheft);
        P("@PEEI_OtherClaimsDeductible", q.DeductibleOther);
        P("@PEEI_Note", q.SpecialNote);

        await cmd.ExecuteNonQueryAsync();
    }

    // ---------- locations: delete + re-insert, same as updateData() ----------
    private static async Task ReplaceLocationsAsync(SqlConnection con, SqlTransaction tx, long quotationId, long quoteId, List<PeeiLocationDto> list)
    {
        await using (var del = new SqlCommand($"DELETE FROM {Tbl.LocationWise} WHERE PEEI_QuotationId = @Q", con, tx))
        {
            del.Parameters.AddWithValue("@Q", quotationId);
            await del.ExecuteNonQueryAsync();
        }

        foreach (var l in list)
        {
            var annex = l.Annexure.Select(a => new AnnexJson
            {
                lidars = "",
                location = a.AssetLocation ?? "",
                suminsured = a.SumInsured.ToString("0.##", Inv),
                unitdetails = a.UnitDetails ?? "",
                installdate = a.InstallDate ?? "",
                serialno = a.SerialNo ?? "",
                manufyear = a.MfgYear ?? ""
            }).ToList();

            var cols = new Dictionary<string, object>
            {
                ["PEEI_QuotationId"] = quotationId,
                ["PEEI_QuoteId"] = quoteId,
                ["PEEI_Location"] = l.LocationNo,
                ["PEEI_Location_Name"] = l.CompanyName ?? "",
                ["PEEI_Insured_Name"] = l.InsuredName ?? "",
                ["Address"] = l.Address ?? "",
                ["PEEI_Occupancy"] = l.Occupancy ?? "",
                ["PEEI_OccupancyId"] = 0L,
                ["PEEI_Country"] = l.CountryId > 0 ? l.CountryId : 1,
                ["PEEI_State"] = l.StateId,
                ["PEEI_City"] = l.DistrictId,
                ["PEEI_Zone"] = l.EqZone ?? "",
                ["PEEI_Building_desc"] = "",
                ["PEEI_Building_amount"] = 0m,
                ["PEEI_PlantAndMachinery_desc"] = "",
                ["PEEI_PlantAndMachinery_amount"] = 0m,
                ["PEEI_StockAndPocess_desc"] = "",
                ["PEEI_StockAndPocess_amount"] = 0m,
                ["PEEI_Furniture_desc"] = "",
                ["PEEI_Furniture_amount"] = 0m,
                ["PEEI_OtherContents"] = "",
                ["PEEI_OtherContents_amount"] = 0m,
                ["PEEI_MLOP_desc"] = "",
                ["PEEI_MLOP_amount"] = 0m,
                ["PEEI_AnnexureSumInsured"] = l.TotalSumInsured,
                ["PEEI_AnnexureRowsJson"] = JsonSerializer.Serialize(annex),
                ["PEEI_PremiumDetailsJson"] = JsonSerializer.Serialize(l.Premium),
                // NOT NULL columns with no field on the page (same as extraColumns in InsertLocationRow)
                ["PEEI_MBD_desc"] = "",
                ["PEEI_MBD_amount"] = 0m,
                ["PEEI_FLOP_desc"] = "",
                ["PEEI_FLOP_amount"] = 0m,
            };

            var sql = $"INSERT INTO {Tbl.LocationWise} ({string.Join(", ", cols.Keys)}) VALUES ({string.Join(", ", cols.Keys.Select(x => "@" + x))});";
            await using var ins = new SqlCommand(sql, con, tx);
            foreach (var kv in cols) ins.Parameters.AddWithValue("@" + kv.Key, kv.Value);
            await ins.ExecuteNonQueryAsync();
        }
    }

    // ---------- claims: delete + re-insert ----------
    private static async Task ReplaceClaimsAsync(SqlConnection con, SqlTransaction tx, long quotationId, long quoteId, List<PeeiClaimDto> list)
    {
        await using (var del = new SqlCommand($"DELETE FROM {Tbl.ClaimExp} WHERE QuotationId = @Q AND QuoteId = @QT", con, tx))
        {
            del.Parameters.AddWithValue("@Q", quotationId);
            del.Parameters.AddWithValue("@QT", quoteId);
            await del.ExecuteNonQueryAsync();
        }

        foreach (var c in list)
        {
            await using var ins = new SqlCommand(
                $@"INSERT INTO {Tbl.ClaimExp} (QuotationId, QuoteId, Company_Name, [Year], Premium_In_Lakhs, ClaimsIn_Lakhs, Claims_Ratio, Remarks)
                   VALUES (@Q, @QT, @Co, @Yr, @Prem, @Clm, @Ratio, @Rem)", con, tx);
            ins.Parameters.AddWithValue("@Q", quotationId);
            ins.Parameters.AddWithValue("@QT", quoteId);
            ins.Parameters.AddWithValue("@Co", c.CompanyName);
            ins.Parameters.AddWithValue("@Yr", c.Year);
            ins.Parameters.AddWithValue("@Prem", c.Premium);
            ins.Parameters.AddWithValue("@Clm", c.Claim);
            ins.Parameters.AddWithValue("@Ratio", c.ClaimRatio);
            ins.Parameters.AddWithValue("@Rem", (c.LineOfBusiness ?? "").Replace(ClaimRemarksSeparator, ' ') + ClaimRemarksSeparator + (c.Incident ?? ""));
            await ins.ExecuteNonQueryAsync();
        }
    }

    // ---------- add-ons ----------
    private async Task ReplaceAddonsAsync(SqlConnection con, SqlTransaction tx, long quotationId, List<PeeiAddonSave> list)
    {
        await using (var del = Spc(con, tx, Sp.AddonDelete, quotationId))
            await del.ExecuteNonQueryAsync();

        foreach (var a in list)
        {
            await using var ins = Spc(con, tx, Sp.AddonInsert,
                quotationId, (long)a.AddonId, a.AddonType, DateTime.Now, a.Amount, a.Rate, a.Premium, string.IsNullOrWhiteSpace(a.Text) ? null : a.Text);
            await ins.ExecuteNonQueryAsync();
        }
    }

    // =====================================================================
    //  READ BACK (locations / claims of a saved quotation)
    // =====================================================================
    public async Task<List<PeeiLocationDto>> GetLocationsAsync(int quotationId)
    {
        if (quotationId <= 0) return new List<PeeiLocationDto>();

        var rows = await SqlAsync($@"
SELECT PEEI_Location_Wise_ID, PEEI_Location, PEEI_Location_Name, PEEI_Insured_Name, Address, PEEI_Occupancy,
       PEEI_Country, PEEI_State, PEEI_City, PEEI_Zone,
       PEEI_Building_amount, PEEI_PlantAndMachinery_amount, PEEI_Furniture_amount, PEEI_StockAndPocess_amount,
       PEEI_OtherContents_amount, PEEI_AnnexureSumInsured, PEEI_AnnexureRowsJson
FROM {Tbl.LocationWise} WHERE PEEI_QuotationId = @Q",
            c => c.Parameters.AddWithValue("@Q", quotationId),
            r =>
            {
                var id = GetInt(r, "PEEI_Location_Wise_ID");
                var no = int.TryParse(GetString(r, "PEEI_Location"), out var n) && n > 0 ? n : id;
                var annexSum = GetDecimal(r, "PEEI_AnnexureSumInsured");
                return new PeeiLocationDto
                {
                    Id = id,
                    QuotationId = quotationId,
                    LocationNo = no.ToString(Inv),
                    CompanyName = GetString(r, "PEEI_Location_Name"),
                    InsuredName = GetString(r, "PEEI_Insured_Name"),
                    Address = GetString(r, "Address"),
                    Occupancy = GetString(r, "PEEI_Occupancy"),
                    CountryId = GetInt(r, "PEEI_Country"),
                    StateId = GetInt(r, "PEEI_State"),
                    DistrictId = GetInt(r, "PEEI_City"),
                    EqZone = GetString(r, "PEEI_Zone"),
                    Annexure = ParseAnnexure(GetString(r, "PEEI_AnnexureRowsJson")),
                    TotalSumInsured = GetDecimal(r, "PEEI_Building_amount") + GetDecimal(r, "PEEI_PlantAndMachinery_amount")
                                    + GetDecimal(r, "PEEI_Furniture_amount") + GetDecimal(r, "PEEI_StockAndPocess_amount")
                                    + GetDecimal(r, "PEEI_OtherContents_amount") + annexSum
                };
            });
        return rows.OrderBy(x => int.TryParse(x.LocationNo, out var n) ? n : 0).ToList();
    }

    public async Task<List<PeeiClaimDto>> GetClaimsAsync(int quotationId)
    {
        if (quotationId <= 0) return new List<PeeiClaimDto>();

        return await SqlAsync($@"
SELECT PEEI_Claim_Exp_Id, Company_Name, [Year], Premium_In_Lakhs, ClaimsIn_Lakhs, Claims_Ratio, Remarks
FROM {Tbl.ClaimExp} WHERE QuotationId = @Q ORDER BY Company_Name, [Year]",
            c => c.Parameters.AddWithValue("@Q", quotationId),
            r =>
            {
                var stored = GetString(r, "Remarks");
                var sep = stored.IndexOf(ClaimRemarksSeparator);
                return new PeeiClaimDto
                {
                    Id = GetInt(r, "PEEI_Claim_Exp_Id"),
                    CompanyName = GetString(r, "Company_Name"),
                    Year = GetString(r, "Year"),
                    LineOfBusiness = sep >= 0 ? stored[..sep] : "",
                    Incident = sep >= 0 ? stored[(sep + 1)..] : stored,
                    Premium = GetDecimal(r, "Premium_In_Lakhs"),
                    Claim = GetDecimal(r, "ClaimsIn_Lakhs"),
                    ClaimRatio = GetDecimal(r, "Claims_Ratio")
                };
            });
    }

    // Annexure JSON written by the old aspx page: {lidars, location, suminsured, unitdetails, installdate, serialno, manufyear}
    private sealed class AnnexJson
    {
        public string? lidars { get; set; }
        public string? location { get; set; }
        public string? suminsured { get; set; }
        public string? unitdetails { get; set; }
        public string? installdate { get; set; }
        public string? serialno { get; set; }
        public string? manufyear { get; set; }
    }

    private static List<AnnexureRowDto> ParseAnnexure(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            var rows = JsonSerializer.Deserialize<List<AnnexJson>>(json, JsonRead) ?? new();
            return rows.Select(a => new AnnexureRowDto
            {
                AssetLocation = a.location ?? "",
                SumInsured = decimal.TryParse((a.suminsured ?? "").Replace(",", "").Trim(), NumberStyles.Any, Inv, out var v) ? v : 0m,
                UnitDetails = a.unitdetails ?? "",
                InstallDate = a.installdate ?? "",
                SerialNo = a.serialno ?? "",
                MfgYear = a.manufyear ?? ""
            }).ToList();
        }
        catch { return new(); }   // malformed JSON never blocks loading, same as SumAnnexureRows()
    }

    // =====================================================================
    //  VIEW PAGE  (View_PEEI_PremiumCalc_Detail)
    // =====================================================================
    public Task<List<PeeiQuoteListDto>> GetQuoteListAsync(long loginId) =>
        QueryAsync(Sp.QuoteList, r =>
        {
            var gen = GetString(r, "Generate_Slip_Status");   // bit/int from the proc, not a date: any non-zero = generated
            DateTime? Dt(string n) { var d = GetDate(r, n); return d == DateTime.MinValue ? null : d; }
            return new PeeiQuoteListDto
            {
                QuoteId = GetLong(r, "PEEI_QuoteId"),
                CreatedDate = Dt("PEEI_Cdate"),
                InceptionDate = Dt("PEEI_InceptionDate"),
                InsuredName = GetString(r, "PEEI_InsuredName"),
                PayablePremium = GetDecimal(r, "PEEI_PayablePremium"),
                CreatedByName = GetString(r, "CreatedByName"),
                SlipGenerated = !(gen == "" || gen == "0" || gen.Equals("false", StringComparison.OrdinalIgnoreCase))
            };
            //});
        }, loginId);   // bound to @LoginId of SP_GetAll_PEEI_Quotation_ForList (user-rights filter)

    /// <summary>QuoteId -> latest PEEI_QuotationId (sp_getAll_PEEI_New_Header(quoteId, null) in the old page).</summary>
    public async Task<long> GetQuotationIdByQuoteAsync(long quoteId)
    {
        var rows = await QueryAsync(Sp.NewHeader, r => GetLong(r, "PEEI_QuotationId"), quoteId, null);
        return rows.FirstOrDefault();
    }

    public async Task DeleteQuoteAsync(long quoteId)
    {
        await using var con = await OpenAsync();
        var sp = await ResolveSpAsync(con, Sp.DeleteQuotation);
        await using var cmd = Spc(con, null, sp, quoteId);
        await cmd.ExecuteNonQueryAsync();
    }

    // =====================================================================
    //  GENERATE SLIP PAGE  (PEEIGenerateSlip)
    // =====================================================================
    public async Task<PeeiSlipHeaderRaw?> GetSlipHeaderAsync(long quoteId, long quotationId)
    {
        var rows = await QueryAsync(Sp.QuotationByQuotationId, r => new PeeiSlipHeaderRaw
        {
            InsuredName = GetString(r, "PEEI_Cocode_CoName"),
            Occupancy = GetString(r, "PEEI_Occupancy"),
            PolicyType = GetString(r, "PEEI_PolicyType"),
            SubjectMatter = GetString(r, "Subject_Matter_Insured"),
            Coverage = GetString(r, "Coverage"),
            Inception = GetDate(r, "PEEI_InceptionDate"),
            Expiry = GetDate(r, "PEEI_ExpirtyDate"),
            TotalSumInsured = GetDecimal(r, "PEEI_TotalSumInsured"),
            Clauses = GetString(r, "PEEI_Clauses"),
            TheftDeductible = GetString(r, "PEEI_Theft_Deductible"),
            OtherDeductible = GetString(r, "PEEI_OtherClaimsDeductible"),
            SpecialConditions = GetStringAny(r, "PEEI_SpecialConditions", "SpecialConditions", "PEEI_Special_Conditions", "Special_Conditions"),
            Note = GetStringAny(r, "PEEI_Note", "PEEI_Notes", "Note", "Notes")
        }, quoteId, quotationId);
        return rows.FirstOrDefault();
    }

    public Task<List<PeeiSlipLocationRaw>> GetSlipLocationsAsync(long quotationId) =>
        SqlAsync($@"SELECT PEEI_Location_Name, PEEI_Insured_Name, Address, PEEI_Occupancy, PEEI_AnnexureRowsJson
FROM {Tbl.LocationWise} WHERE PEEI_QuotationId = @Q ORDER BY PEEI_Location_Wise_ID",
            c => c.Parameters.AddWithValue("@Q", quotationId),
            r => new PeeiSlipLocationRaw
            {
                // Annexure "Company Name" = the company saved with THIS location (PEEI_Location_Name);
                // only if that is empty (old records) fall back to the quotation's insured names.
                InsuredName = !string.IsNullOrWhiteSpace(GetString(r, "PEEI_Location_Name"))
                    ? GetString(r, "PEEI_Location_Name").Trim()
                    : GetString(r, "PEEI_Insured_Name"),
                Address = GetString(r, "Address"),
                Occupancy = GetString(r, "PEEI_Occupancy"),
                AnnexureJson = GetString(r, "PEEI_AnnexureRowsJson")
            });

    public Task<List<PeeiSlipAddonRaw>> GetQuotationAddonsAsync(long quotationId) =>
        QueryAsync(Sp.QuotationAddons, r => new PeeiSlipAddonRaw
        {
            AddonId = GetInt(r, "PEEI_AddonId"),
            Text = GetString(r, "PEEI_Addon_Text")
        }, quotationId);

    // =====================================================================
    //  ADD TO COMPARE PAGE  (insurer responses to the PEEI RFQ)
    //  Tables belong to the common insurance-company RFQ module (dbo schema):
    //  RFQ_InsuranceCompany_Assignment -> _Response -> _Response_Detail / _Response_Field.
    //  One entry per insurance company; when several recipients of one company were mailed,
    //  the answered assignment (latest response) is shown.
    // =====================================================================
    private sealed class RfqHeadRow
    {
        public long AssignmentId; public int CompanyId; public string Email = ""; public DateTime? SentDate;
        public string AssignmentStatus = ""; public long ResponseId; public string ResponseStatus = "";
        public DateTime? ResponseDate;
    }

    private static DateTime? GetDateOrNull(IDataRecord r, string n)
    {
        var i = Ord(r, n);
        return i < 0 || r.IsDBNull(i) ? null : Convert.ToDateTime(r.GetValue(i), Inv);
    }

    public async Task<List<PeeiRfqComparisonCompanyDto>> GetRfqComparisonAsync(long quoteId, long quotationId)
    {
        const string headSql = @"
SELECT a.AssignmentId, a.Ins_CompanyId, a.RecipientEmail, a.SentDate, a.Status AS AssignmentStatus,
       r.ResponseId, r.ResponseStatus, r.CreatedDate AS ResponseCreated, r.UpdatedDate AS ResponseUpdated
FROM dbo.RFQ_InsuranceCompany_Assignment a
LEFT JOIN dbo.RFQ_InsuranceCompany_Response r ON r.AssignmentId = a.AssignmentId
WHERE a.QuoteId = @Q AND a.QuotationId = @N AND a.ProductCode = 'PEEI'
ORDER BY a.Ins_CompanyId, a.SentDate DESC, a.AssignmentId DESC";

        var rows = await SqlAsync(headSql,
            c => { c.Parameters.AddWithValue("@Q", quoteId); c.Parameters.AddWithValue("@N", quotationId); },
            r => new RfqHeadRow
            {
                AssignmentId = GetLong(r, "AssignmentId"),
                CompanyId = GetInt(r, "Ins_CompanyId"),
                Email = GetString(r, "RecipientEmail"),
                SentDate = GetDateOrNull(r, "SentDate"),
                AssignmentStatus = GetString(r, "AssignmentStatus"),
                ResponseId = GetLong(r, "ResponseId"),
                ResponseStatus = GetString(r, "ResponseStatus"),
                ResponseDate = GetDateOrNull(r, "ResponseUpdated") ?? GetDateOrNull(r, "ResponseCreated")
            });

        var companies = new List<PeeiRfqComparisonCompanyDto>();
        foreach (var g in rows.GroupBy(x => x.CompanyId).OrderBy(x => x.Key))
        {
            var best = g.Where(x => x.ResponseId > 0).OrderByDescending(x => x.ResponseDate).FirstOrDefault() ?? g.First();
            companies.Add(new PeeiRfqComparisonCompanyDto
            {
                CompanyId = g.Key,
                AssignmentId = best.AssignmentId,
                ResponseId = best.ResponseId,
                ResponseStatus = best.ResponseId > 0 ? best.ResponseStatus : best.AssignmentStatus,
                SentDate = g.Min(x => x.SentDate),
                ResponseDate = best.ResponseId > 0 ? best.ResponseDate : null,
                RecipientEmails = string.Join(", ", g.Select(x => x.Email)
                    .Where(e => !string.IsNullOrWhiteSpace(e)).Distinct(StringComparer.OrdinalIgnoreCase))
            });
        }

        var ids = companies.Where(c => c.ResponseId > 0).Select(c => c.ResponseId).Distinct().ToList();
        if (ids.Count == 0) return companies;

        var inList = string.Join(",", ids.Select((_, i) => "@R" + i));
        void BindIds(SqlCommand c) { for (var i = 0; i < ids.Count; i++) c.Parameters.AddWithValue("@R" + i, ids[i]); }

        var details = await SqlAsync(
            $@"SELECT ResponseId, SectionCode, ItemKey, ItemDescription, Agreed, Remark
               FROM dbo.RFQ_InsuranceCompany_Response_Detail
               WHERE ResponseId IN ({inList}) ORDER BY ResponseDetailId",
            BindIds,
            r =>
            {
                var a = Ord(r, "Agreed");
                return (ResponseId: GetLong(r, "ResponseId"),
                        Item: new PeeiRfqComparisonDetailDto
                        {
                            SectionCode = GetString(r, "SectionCode"),
                            ItemKey = GetString(r, "ItemKey"),
                            ItemDescription = GetString(r, "ItemDescription"),
                            Agreed = a < 0 || r.IsDBNull(a) ? null : Convert.ToBoolean(r.GetValue(a)),
                            Remark = GetString(r, "Remark")
                        });
            });

        var fields = await SqlAsync(
            $@"SELECT ResponseId, FieldCode, FieldValue
               FROM dbo.RFQ_InsuranceCompany_Response_Field WHERE ResponseId IN ({inList})",
            BindIds,
            r => (ResponseId: GetLong(r, "ResponseId"),
                  Code: GetString(r, "FieldCode").ToUpperInvariant(),
                  Value: GetString(r, "FieldValue")));

        // The portal saves the Overall Remark on the response record itself (not as a response field).
        // Read whichever "...Remark..." column the response table has, preferring one named "overall".
        var headerRemarks = await SqlAsync(
            $@"SELECT * FROM dbo.RFQ_InsuranceCompany_Response WHERE ResponseId IN ({inList})",
            BindIds,
            r =>
            {
                string remark = "";
                for (var pass = 0; pass < 2 && remark == ""; pass++)
                    for (var i = 0; i < r.FieldCount && remark == ""; i++)
                    {
                        var name = r.GetName(i);
                        var match = pass == 0
                            ? name.IndexOf("overall", StringComparison.OrdinalIgnoreCase) >= 0 && name.IndexOf("remark", StringComparison.OrdinalIgnoreCase) >= 0
                            : name.IndexOf("remark", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (match && !r.IsDBNull(i)) remark = (Convert.ToString(r.GetValue(i)) ?? "").Trim();
                    }
                return (ResponseId: GetLong(r, "ResponseId"), Remark: remark);
            });

        foreach (var c in companies.Where(x => x.ResponseId > 0))
        {
            c.Details = details.Where(d => d.ResponseId == c.ResponseId).Select(d => d.Item).ToList();
            string Field(params string[] codes) =>
                fields.Where(f => f.ResponseId == c.ResponseId && codes.Contains(f.Code))
                      .Select(f => f.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";
            c.PremiumInclGst = Field("PREMIUM_INCL_GST");
            c.Capacity = Field("BAGIC_CAPACITY", "CAPACITY", "YOUR_CAPACITY");
            // Overall Remark is saved on the response header; the field table is only a fallback.
            var fieldRemark = Field("OVERALL_REMARK", "OVERALL_REMARKS");
            if (!string.IsNullOrWhiteSpace(fieldRemark)) c.OverallRemark = fieldRemark;
            if (string.IsNullOrWhiteSpace(c.OverallRemark))
                c.OverallRemark = headerRemarks.Where(h => h.ResponseId == c.ResponseId)
                                               .Select(h => h.Remark).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";
            // all saved fields (insurer discounts, net premium, GST ...) for the Premium Summary comparison
            c.Fields = fields.Where(f => f.ResponseId == c.ResponseId)
                .GroupBy(f => f.Code)
                .ToDictionary(g => g.Key,
                              g => g.Select(x => x.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "",
                              StringComparer.OrdinalIgnoreCase);
        }
        return companies;
    }

    // =====================================================================
    //  HELPERS
    // =====================================================================
    private async Task<SqlConnection> OpenAsync()
    {
        var con = new SqlConnection(ConnectionString);
        await con.OpenAsync();
        return con;
    }

    // Parameter names of the legacy LINQ procedures aren't visible from here, so they are
    // discovered once from SQL Server (DeriveParameters) and cached. Values are bound by position.
    private sealed record ParamInfo(string Name, SqlDbType Type, int Size, byte Precision, byte Scale);
    private static readonly ConcurrentDictionary<string, ParamInfo[]> ParamCache = new();

    private static ParamInfo[] Derive(SqlConnection con, SqlTransaction? tx, string sp) =>
        ParamCache.GetOrAdd(sp, _ =>
        {
            using var probe = new SqlCommand(sp, con, tx) { CommandType = CommandType.StoredProcedure };
            SqlCommandBuilder.DeriveParameters(probe);
            return probe.Parameters.Cast<SqlParameter>()
                .Where(p => p.Direction != ParameterDirection.ReturnValue)
                .Select(p => new ParamInfo(p.ParameterName, p.SqlDbType, p.Size, p.Precision, p.Scale))
                .ToArray();
        });

    private static bool IsText(SqlDbType t) =>
        t is SqlDbType.NVarChar or SqlDbType.VarChar or SqlDbType.Char or SqlDbType.NChar or SqlDbType.Text or SqlDbType.NText;

    /// <summary>
    /// Command for a legacy procedure. Values are matched to the procedure's parameters by POSITION when the types fit;
    /// otherwise by TYPE (text goes to a text parameter, numbers to numeric ones), so a procedure whose first parameter
    /// is a bigint never receives text ("Error converting data type nvarchar to bigint").
    /// Parameters that get no value are sent as NULL.
    /// </summary>
    private static SqlCommand Spc(SqlConnection con, SqlTransaction? tx, string sp, params object?[] values)
    {
        var info = Derive(con, tx, sp);
        var cmd = new SqlCommand(sp, con, tx) { CommandType = CommandType.StoredProcedure };

        // slot[i] = index of the procedure parameter that receives values[i] (-1 = none)
        var slot = new int[values.Length];
        var positionalOk = true;
        for (var i = 0; i < values.Length; i++)
        {
            slot[i] = i < info.Length ? i : -1;
            if (slot[i] >= 0 && values[i] is string && !IsText(info[i].Type)) positionalOk = false;
        }

        var remapped = !positionalOk && values.Length <= 3;
        if (remapped)   // only for lookup-style calls; big save procedures keep strict positional binding
        {
            var used = new bool[info.Length];
            for (var i = 0; i < values.Length; i++)
            {
                slot[i] = -1;
                var isString = values[i] is string;
                for (var j = 0; j < info.Length; j++)
                {
                    if (used[j] || IsText(info[j].Type) != isString) continue;
                    used[j] = true; slot[i] = j; break;
                }
            }
        }

        var value = new object?[info.Length];
        for (var i = 0; i < values.Length; i++) if (slot[i] >= 0) value[slot[i]] = values[i];

        // positional mode: only the supplied parameters (the rest keep their SQL defaults, as before); type mode: all of them
        var count = remapped ? info.Length : Math.Min(info.Length, values.Length);
        for (var j = 0; j < count; j++)
        {
            var pi = info[j];
            var p = cmd.Parameters.Add(pi.Name, pi.Type, pi.Size);
            if (pi.Type == SqlDbType.Decimal) { p.Precision = pi.Precision; p.Scale = pi.Scale; }
            p.Value = value[j] ?? DBNull.Value;
        }
        return cmd;
    }

    private async Task<List<T>> QueryAsync<T>(string sp, Func<IDataRecord, T> map, params object?[] values)
    {
        await using var con = await OpenAsync();
        sp = await ResolveSpAsync(con, sp);
        await using var cmd = Spc(con, null, sp, values);
        await using var rd = await cmd.ExecuteReaderAsync();
        var list = new List<T>();
        while (await rd.ReadAsync()) list.Add(map(rd));
        return list;
    }

    // The legacy LINQ procedures may live in a different schema (e.g. dbo). Find the real schema by procedure name.
    private static readonly ConcurrentDictionary<string, string> SpNameCache = new();

    private static async Task<string> ResolveSpAsync(SqlConnection con, string sp)
    {
        if (SpNameCache.TryGetValue(sp, out var known)) return known;

        var shortName = sp.Split('.').Last().Trim('[', ']');
        await using var cmd = new SqlCommand(
            @"SELECT TOP 1 '[' + SCHEMA_NAME(schema_id) + '].[' + name + ']'
              FROM sys.procedures WHERE name = @N
              ORDER BY CASE WHEN SCHEMA_NAME(schema_id) = @S THEN 0 ELSE 1 END", con);
        cmd.Parameters.AddWithValue("@N", shortName);
        cmd.Parameters.AddWithValue("@S", Schema);
        var found = await cmd.ExecuteScalarAsync() as string;

        var resolved = found ?? sp;           // not found anywhere: keep the original name so the real error shows
        SpNameCache[sp] = resolved;
        return resolved;
    }

    /// <summary>Finds the table that has both columns (no stored procedure needed) and reads id/name from it.</summary>
    private async Task<List<LookupDto>> LookupFromTableAsync(string idCol, string nameCol)
    {
        var find = await SqlAsync(
            @"SELECT TOP 1 TABLE_SCHEMA + '.' + TABLE_NAME AS FullName
              FROM INFORMATION_SCHEMA.COLUMNS
              WHERE COLUMN_NAME = @I
                AND TABLE_NAME IN (SELECT TABLE_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE COLUMN_NAME = @N)
              ORDER BY CASE WHEN TABLE_SCHEMA = @S THEN 0 ELSE 1 END, LEN(TABLE_NAME)",
            c => {
                c.Parameters.AddWithValue("@S", Schema);
                c.Parameters.AddWithValue("@I", idCol);
                c.Parameters.AddWithValue("@N", nameCol);
            },
            r => GetString(r, "FullName"));

        if (find.Count == 0)
            throw new InvalidOperationException($"No table has columns {idCol} and {nameCol}.");

        var parts = find[0].Split('.');
        var table = $"[{parts[0]}].[{parts[1]}]";
        return await SqlAsync($"SELECT [{idCol}], [{nameCol}] FROM {table} ORDER BY [{nameCol}]", null,
            r => ToLookup(r, idCol, nameCol));
    }

    private async Task<List<T>> SqlAsync<T>(string sql, Action<SqlCommand>? bind, Func<IDataRecord, T> map)
    {
        await using var con = await OpenAsync();
        await using var cmd = new SqlCommand(sql, con);
        bind?.Invoke(cmd);
        await using var rd = await cmd.ExecuteReaderAsync();
        var list = new List<T>();
        while (await rd.ReadAsync()) list.Add(map(rd));
        return list;
    }

    private static string Left(string? s, int n) { s = (s ?? "").Trim(); return s.Length > n ? s[..n] : s; }

    private static LookupDto ToLookup(IDataRecord r, string idCol, string nameCol)
    {
        var i = Ord(r, idCol); if (i < 0) i = 0;
        var n = Ord(r, nameCol); if (n < 0) n = Math.Min(1, r.FieldCount - 1);
        return new LookupDto
        {
            Id = r.IsDBNull(i) ? 0 : Convert.ToInt32(r.GetValue(i), Inv),
            Name = r.IsDBNull(n) ? "" : Convert.ToString(r.GetValue(n), Inv)!.Trim()
        };
    }

    private static int Ord(IDataRecord r, string name)
    {
        for (var i = 0; i < r.FieldCount; i++)
            if (string.Equals(r.GetName(i), name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
    private static string GetString(IDataRecord r, string n) { var i = Ord(r, n); return i < 0 || r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), Inv)!.Trim(); }
    private static int GetInt(IDataRecord r, string n) { var i = Ord(r, n); return i < 0 || r.IsDBNull(i) ? 0 : Convert.ToInt32(r.GetValue(i), Inv); }
    private static long GetLong(IDataRecord r, string n) { var i = Ord(r, n); return i < 0 || r.IsDBNull(i) ? 0L : Convert.ToInt64(r.GetValue(i), Inv); }
    private static decimal GetDecimal(IDataRecord r, string n) { var i = Ord(r, n); return i < 0 || r.IsDBNull(i) ? 0m : Convert.ToDecimal(r.GetValue(i), Inv); }
    private static DateTime GetDate(IDataRecord r, string n) { var i = Ord(r, n); return i < 0 || r.IsDBNull(i) ? DateTime.MinValue : Convert.ToDateTime(r.GetValue(i), Inv); }
    private static string GetStringAny(IDataRecord r, params string[] names) { foreach (var n in names) if (Ord(r, n) >= 0) return GetString(r, n); return ""; }
    private static decimal GetDecimalAny(IDataRecord r, params string[] names) { foreach (var n in names) if (Ord(r, n) >= 0) return GetDecimal(r, n); return 0m; }
}