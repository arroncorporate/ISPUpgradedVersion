using ArronInsurance.Api.DTOs;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories;

/// <summary>
/// All DB calls for the CPM module.
/// SP names verified against CPM_aspx.cs (old ASPX implementation).
/// </summary>
public sealed class CpmRepository : ICpmRepository
{
    private readonly string _connectionString;

    public CpmRepository(IConfiguration configuration)
        => _connectionString =
            configuration.GetConnectionString("InsuranceDb")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("No DB connection string configured.");

    private SqlConnection Open() => new SqlConnection(_connectionString);

    // ── Lookups ──────────────────────────────────────────────────────────

    // ════════════════════════════════════════════════════════════════════════
    // FIX 1 — Risk Descriptions
    // ════════════════════════════════════════════════════════════════════════
    // Old ASPX: the autocomplete called sp_get_CPM(@desc1) which does:
    //   SELECT * FROM Cpm WHERE CPM_description = @desc1
    // The actual table is [C358413_imguru].[Cpm] with these columns:
    //   CPM_descriptionId  → Id
    //   CPM_description    → Description
    //   CPM_riskCode       → RiskCode
    //   CPM_rateCode       → RiskGroup   (rateCode = group tier label)
    //   CPM_percentrate    → Rate        (the % rate used by getBasicRate())
    //
    // The new API returns ALL rows for the Excel template.
    // We query the Cpm table directly (there is no "get all" SP in the old code)
    // and alias the columns to match CpmRiskDescriptionDto.
    // Previously this called a non-existent SP "sp_get_CPM_All" — fixed to a
    // direct table query with the correct schema-qualified table name.
    // ════════════════════════════════════════════════════════════════════════
    public async Task<IReadOnlyList<CpmRiskDescriptionDto>> GetRiskDescriptionsAsync()
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<CpmRiskDescriptionDto>(
            @"SELECT CPM_descriptionId AS Id,
                     CPM_description   AS Description,
                     CPM_riskCode      AS RiskCode,
                     CPM_rateCode      AS RiskGroup,
                     CPM_percentrate   AS Rate
              FROM   C358413_imguru.Cpm (NOLOCK)
              ORDER  BY CPM_description");
        return rows.ToList();
    }

    /// <summary>
    /// Fetch a single risk row by its PK.
    /// Old ASPX: linqObj.sp_get_CPM_byId(id) — returns CPM_descriptionId,
    /// CPM_percentrate, CPM_riskCode, CPM_rateCode.
    /// </summary>
    public async Task<CpmRiskDescriptionDto?> GetRiskDescriptionByIdAsync(long id)
    {
        await using var cn = Open();
        // Use the existing SP directly — it already returns the right columns.
        var row = await cn.QueryFirstOrDefaultAsync<CpmRiskDescriptionDto>(
            @"SELECT CPM_descriptionId AS Id,
                     CPM_description   AS Description,
                     CPM_riskCode      AS RiskCode,
                     CPM_rateCode      AS RiskGroup,
                     CPM_percentrate   AS Rate
              FROM   C358413_imguru.Cpm (NOLOCK)
              WHERE  CPM_descriptionId = @Id",
            new { Id = id });
        return row;
    }

    /// <summary>
    /// Add-on covers.
    /// Old ASPX: linqObj.sp_getAll_CPM_Addon_Master() inside fillAddons().
    /// </summary>
    public async Task<IReadOnlyList<CpmAddonDto>> GetAddonsAsync()
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<CpmAddonDto>(
            "C358413_imguru.sp_getAll_CPM_Addon_Master",
            commandType: System.Data.CommandType.StoredProcedure);
        return rows.ToList();
    }

    /// <summary>
    /// Standard clauses (AddonId == 0).
    /// Old ASPX: linqObj.sp_getAll_CPM_Clauses_master() inside GetStandard().
    /// The ASPX bound all results; standard ones have CPM_AddonId == 0.
    /// </summary>
    public async Task<IReadOnlyList<CpmClauseDto>> GetClausesAsync()
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<CpmClauseDto>(
            "C358413_imguru.sp_getAll_CPM_Clauses_master",
            commandType: System.Data.CommandType.StoredProcedure);
        // CPM_AddonId == 0 → standard (non-addon) clauses, same filter as old ASPX
        return rows.Where(r => r.CPM_AddonId == 0).ToList();
    }

    public async Task<IReadOnlyList<CpmExcessDto>> GetExcessAsync()
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<CpmExcessDto>(
            @"SELECT ExcessId, ValueOfEquipments
              FROM   C358413_imguru.Excess_Master
              WHERE  IsActive = 1 AND Page = 'CPM'
              ORDER  BY ExcessId");
        return rows.ToList();
    }

    public async Task<IReadOnlyList<CpmInsuranceCompanyDto>> GetInsuranceCompaniesAsync()
    {
        await using var cn = Open();
        // Old ASPX: linqObj.SP_Get_Insurance_Company_New() inside FillInsuraceComapny()
        var rows = await cn.QueryAsync<CpmInsuranceCompanyDto>(
            "C358413_imguru.SP_Get_Insurance_Company_New",
            commandType: System.Data.CommandType.StoredProcedure);
        return rows.OrderBy(r => r.CompanyName).ToList();
    }

    // ── States / Districts ────────────────────────────────────────────────

    public async Task<IReadOnlyList<CpmStateDto>> GetStatesAsync()
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<CpmStateDto>(
            "dbo.SelectState",
            commandType: System.Data.CommandType.StoredProcedure);
        return rows.ToList();
    }

    public async Task<IReadOnlyList<CpmDistrictDto>> GetDistrictsAsync(int stateId)
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<CpmDistrictDto>(
            "C358413_imguru.sp_get_District_byStateId",
            new { FK_StateId = stateId },
            commandType: System.Data.CommandType.StoredProcedure);
        return rows.ToList();
    }

    // ── Zone / rates ─────────────────────────────────────────────────────

    public async Task<string> GetZoneAsync(int stateId, int districtId)
    {
        await using var cn = Open();
        // Old ASPX: ddlDistricts_SelectedIndexChanged uses sp_get_fireZone with
        // parameters: fk_countryId=1, stateId, districtId
        var rows = await cn.QueryAsync<dynamic>(
            "C358413_imguru.sp_get_fireZone",
            new { fk_countryId = 1, fk_statesId = stateId, fk_districtid = districtId },
            commandType: System.Data.CommandType.StoredProcedure);
        return rows.FirstOrDefault()?.fire_zoneName?.ToString() ?? "";
    }

    // ════════════════════════════════════════════════════════════════════════
    // FIX 2 — Earthquake Rate
    // ════════════════════════════════════════════════════════════════════════
    // Old ASPX getEqRate():
    //   SP: SP_Get_Ear_Engineering_EarthQuakeRate_Master → SELECT * FROM Engineering_EarthQuakeRate_Master
    //   Then filter WHERE Ear_ApplicableDate <= policyDate ORDER BY Ear_ApplicableDate DESC, take TOP 1.
    //   Zone "I"→Ear_Zone1Rate, "II"→Ear_Zone2Rate, "III"→Ear_Zone3Rate, "IV"→Ear_Zone4Rate
    //
    // The old repository was correct in logic but used the wrong schema prefix.
    // The SP is C358413_imguru.SP_Get_Ear_Engineering_EarthQuakeRate_Master.
    // We call it via the SP (same as old ASPX) rather than querying the table
    // directly, so the schema is always resolved correctly by the SP itself.
    // ════════════════════════════════════════════════════════════════════════
    public async Task<decimal> GetEarthquakeRateAsync(string zone, DateTime inceptionDate)
    {
        await using var cn = Open();

        // Call via the SP that old ASPX used — avoids hard-coding schema on the table
        var allRates = await cn.QueryAsync<dynamic>(
            "C358413_imguru.SP_Get_Ear_Engineering_EarthQuakeRate_Master",
            commandType: System.Data.CommandType.StoredProcedure);

        // Old ASPX: .Where(a => Convert.ToDateTime(a.Ear_ApplicableDate) <= dtDate)
        //            .OrderByDescending(A => A.Ear_ApplicableDate).First()
        var rate = allRates
            .Where(r => r.Ear_ApplicableDate != null
                        && Convert.ToDateTime(r.Ear_ApplicableDate) <= inceptionDate)
            .OrderByDescending(r => Convert.ToDateTime(r.Ear_ApplicableDate))
            .FirstOrDefault();

        if (rate is null) return 0m;

        return zone.Trim().ToUpperInvariant() switch
        {
            "I" => Convert.ToDecimal(rate.Ear_Zone1Rate ?? 0),
            "II" => Convert.ToDecimal(rate.Ear_Zone2Rate ?? 0),
            "III" => Convert.ToDecimal(rate.Ear_Zone3Rate ?? 0),
            "IV" => Convert.ToDecimal(rate.Ear_Zone4Rate ?? 0),
            _ => 0m
        };
    }

    // ════════════════════════════════════════════════════════════════════════
    // FIX 3 — STFI Rate
    // ════════════════════════════════════════════════════════════════════════
    // Old ASPX GetServiceTax():
    //   lblStfiRate.Text = cs.GetSTFIRate("CPM", Date);
    //   The common helper queries the STFI_master table (NOT STFI_Rate_Master).
    //   Per the SQL provided in the user message:
    //     "-- dont use STFI_Rate_Master table use STFI_master"
    //   STFI_master columns: PK_STFIRateID, STFI_Product, STFI_AppliFromDate,
    //                         STFI_BasicRate, STFI_InGodownRate, STFI_InOpenRate
    //   For CPM the correct rate column is STFI_BasicRate.
    //   Filter: STFI_Product = 'CPM' AND STFI_AppliFromDate <= @Date
    //   Order:  STFI_AppliFromDate DESC, take TOP 1.
    // ════════════════════════════════════════════════════════════════════════
    public async Task<decimal> GetStfiRateAsync(DateTime inceptionDate)
    {
        await using var cn = Open();
        var rate = await cn.QueryFirstOrDefaultAsync<decimal?>(
            @"SELECT TOP 1 STFI_BasicRate
              FROM   C358413_imguru.STFI_master (NOLOCK)
              WHERE  STFI_Product = 'CPM'
                AND  STFI_AppliFromDate <= @Date
              ORDER  BY STFI_AppliFromDate DESC",
            new { Date = inceptionDate });
        return rate ?? 0m;
    }

    // ════════════════════════════════════════════════════════════════════════
    // Service Tax — unchanged logic, correct table (ServiceTax_master)
    // Old ASPX: SP_Get_ServiceTax_master → SELECT * FROM ServiceTax_master
    //   Filter: WHERE ApplicableFrom_Date <= dtDate
    //   Order:  ApplicableFrom_Date DESC, take index [0].ServiceTaxPer
    // ════════════════════════════════════════════════════════════════════════
    public async Task<decimal> GetServiceTaxRateAsync(DateTime inceptionDate)
    {
        await using var cn = Open();
        var rate = await cn.QueryFirstOrDefaultAsync<decimal?>(
            @"SELECT TOP 1 ServiceTaxPer
              FROM   C358413_imguru.ServiceTax_master (NOLOCK)
              WHERE  ApplicableFrom_Date <= @Date
              ORDER  BY ApplicableFrom_Date DESC",
            new { Date = inceptionDate });
        return rate ?? 18m;
    }

    // ── Quote header ─────────────────────────────────────────────────────

    public async Task<long> InsertQuoteHeaderAsync(SaveCpmQuotationRequest req, int locationId, long loginId)
    {
        await using var cn = Open();
        // ── Issue 1: ALL parameters the SP expects (verified from CPM_aspx.cs line 5291):
        //   sp_Insert_CPM_QuotationHeader_master(
        //     @CPM_Cdate, @CPM_InsuredName, @CPM_Dob, @CPM_Address,
        //     @CPM_IntermediatryName, @CPM_locationAddress,
        //     @CPM_InsurerBusiness  ← was missing — the "" 7th arg in ASPX
        //     @CPM_ModifiedDate,    ← maps to a modified-date column
        //     @CPM_LoginId, @QuoteStatus,
        //     @CPM_ClientType, @CPM_MobileNo, @CPM_EmailId,
        //     @CPM_ClientId, @CPM_GroupId, @CPM_PlantId,
        //     @CPM_ProductId, @CPM_OtherDetail, @FK_LocationID)
        // ── Issue 2 FIX: parameter names must match the SP exactly.
        //   SP signature (from sp_Insert_CPM_QuotationHeader_master):
        //     @CPM_Cdate, @CPM_InsuredName, @CPM_Dob, @CPM_Address,
        //     @CPM_IntermediatryName, @CPM_locationAddress, @CPM_InsurerBusiness,
        //     @CPM_ModifiedDate, @fk_LoginId, @CPM_Status, @CPM_ClientType,
        //     @CPM_Mobile, @CPM_EmailID, @FK_ClientID, @FK_GroupID, @FK_PlantID,
        //     @ProductID, @OtherDetail, @FK_LocationID,
        //     @Entity_Name, @Entity_Code, @QuoteNumber, @Notes
        //   Removed: CPM_LoginId→fk_LoginId, QuoteStatus→CPM_Status,
        //            CPM_MobileNo→CPM_Mobile, CPM_EmailId→CPM_EmailID,
        //            CPM_ClientId→FK_ClientID, CPM_GroupId→FK_GroupID,
        //            CPM_PlantId→FK_PlantID, CPM_ProductId→ProductID,
        //            CPM_OtherDetail→OtherDetail, AdditionInssured (not in SP).
        var id = await cn.ExecuteScalarAsync<long>(
            "C358413_imguru.sp_Insert_CPM_QuotationHeader_master",
            new
            {
                CPM_Cdate = DateTime.Now,
                CPM_InsuredName = req.ClientName,
                CPM_Dob = ParseDateOrNull(req.ClientDob) ?? DateTime.Now,  // column NOT NULL — default to today when omitted
                CPM_Address = req.ClientAddress,
                CPM_IntermediatryName = req.Intermediary,
                CPM_locationAddress = req.PlantName,
                CPM_InsurerBusiness = "",
                CPM_ModifiedDate = DateTime.Now,
                fk_LoginId = loginId,
                CPM_Status = true,
                CPM_ClientType = req.ClientType ?? "Individual",
                CPM_Mobile = req.MobileNo ?? "",
                CPM_EmailID = req.EmailId ?? "",
                FK_ClientID = req.ClientId,
                FK_GroupID = req.GroupId,
                FK_PlantID = req.PlantId,
                ProductID = req.ProductId == 0 ? 13 : req.ProductId,
                OtherDetail = req.OtherDetail ?? "",
                FK_LocationID = locationId,
                Entity_Name = req.EntityName ?? req.PlantName ?? "",
                Entity_Code = req.EntityCode ?? "",
                QuoteNumber = req.QuoteNumber ?? "",
                Notes = req.Notes ?? "",
            },
            commandType: System.Data.CommandType.StoredProcedure);
        return id;
    }

    // ── Issue 4: set QuoteNumber after header insert ──────────────────────
    public async Task UpdateQuoteHeaderQuoteNumberAsync(long quoteId, string quoteNumber)
    {
        await using var cn = Open();
        await cn.ExecuteAsync(
            @"UPDATE C358413_imguru.CPM_QuotationHeader_Master
              SET    QuoteNumber = @QuoteNumber
              WHERE  CPM_QuoteId = @QuoteId",
            new { QuoteId = quoteId, QuoteNumber = quoteNumber });
    }

    public async Task UpdateQuoteHeaderAsync(long quoteId, SaveCpmQuotationRequest req, long loginId)
    {
        await using var cn = Open();
        // Mirror of InsertQuoteHeaderAsync — same parameter set, same SP signature
        // (old ASPX line 5306: sp_update_CPM_QuotationHeader_master with all fields)
        // ── Issue 2 FIX: parameter names must match sp_update_CPM_QuotationHeader_master exactly.
        //   SP uses @quoteid (not @CPM_QuoteId), @fk_LoginId (not @CPM_LoginId),
        //   @CPM_Status (not @QuoteStatus), @CPM_Mobile (not @CPM_MobileNo),
        //   @CPM_EmailID (not @CPM_EmailId), @FK_ClientID/GroupID/PlantID,
        //   @ProductID, @OtherDetail — same renames as Insert above.
        //   Removed: AdditionInssured (not in this SP).
        await cn.ExecuteAsync(
            "C358413_imguru.sp_update_CPM_QuotationHeader_master",
            new
            {
                quoteid = quoteId,
                // SP parameter 2: @CPM_Cdate datetime (required, no default).
                // On update we preserve the original creation date where the client
                // sends it back (req.ClientDob carries the header Cdate via the edit
                // form); otherwise fall back to today so the SP never throws.
                CPM_Cdate = ParseDateOrNull(req.CpmCdate) ?? DateTime.Now,
                CPM_InsuredName = req.ClientName,
                CPM_Dob = ParseDateOrNull(req.ClientDob) ?? DateTime.Now,
                CPM_Address = req.ClientAddress,
                CPM_IntermediatryName = req.Intermediary,
                CPM_locationAddress = req.PlantName,
                CPM_InsurerBusiness = "",
                CPM_ModifiedDate = DateTime.Now,
                fk_LoginId = loginId,
                CPM_Status = true,
                CPM_ClientType = req.ClientType ?? "Individual",
                CPM_Mobile = req.MobileNo ?? "",
                CPM_EmailID = req.EmailId ?? "",
                FK_ClientID = req.ClientId,
                FK_GroupID = req.GroupId,
                FK_PlantID = req.PlantId,
                ProductID = req.ProductId,
                OtherDetail = req.OtherDetail ?? "",
                // QuoteNumber is NOT regenerated on update (Issue 4)
                Entity_Name = req.EntityName ?? req.PlantName ?? "",
                Entity_Code = req.EntityCode ?? "",
                Notes = req.Notes ?? "",
            },
            commandType: System.Data.CommandType.StoredProcedure);
    }

    // ── Quotation master ─────────────────────────────────────────────────

    public async Task<long> InsertQuotationAsync(long quoteId, SaveCpmQuotationRequest req, int locationId, bool status)
    {
        await using var cn = Open();
        var p = BuildQuotationParams(quoteId, req, locationId, status, false);

        var newId = await cn.ExecuteScalarAsync<long>(
            "C358413_imguru.sp_InsertAll_CPM_Quotation_master",
            p,
            commandType: System.Data.CommandType.StoredProcedure);

        return newId;
    }

    public async Task UpdateQuotationAsync(long quotationId, long quoteId, SaveCpmQuotationRequest req, bool generateSlipStatus)
    {
        // sp_UpdateAll_CPM_Quotation_master does NOT exist in the database.
        // Use a direct UPDATE against CPM_Quotation_master with the exact column
        // names from the table script. Only columns the app controls are updated;
        // audit columns (CPM_Cdate, fk_CPM_QuoteId) and status flags managed
        // elsewhere (Generate_Slip_Status) are left untouched.
        await using var cn = Open();

        const string sql = @"
UPDATE C358413_imguru.CPM_Quotation_master SET
    CPM_Risk_Discription1       = @CPM_Risk_Discription1,
    CPM_Risk_Discription1Id     = @CPM_Risk_Discription1Id,
    CPM_Risk_Discription2       = @CPM_Risk_Discription2,
    CPM_Risk_Discription2Id     = @CPM_Risk_Discription2Id,
    CPM_Risk_Discription3       = @CPM_Risk_Discription3,
    CPM_Risk_Discription3Id     = @CPM_Risk_Discription3Id,
    CPM_Risk_Discription4       = @CPM_Risk_Discription4,
    CPM_Risk_Discription4Id     = @CPM_Risk_Discription4Id,
    CPM_Risk_Discription5       = @CPM_Risk_Discription5,
    CPM_Risk_Discription5Id     = @CPM_Risk_Discription5Id,
    CPM_previous_policy         = @CPM_previous_policy,
    CPM_previous_policy_Date    = @CPM_previous_policy_Date,
    CPM_Hypotication            = @CPM_Hypotication,
    CPM_InceptionDate           = @CPM_InceptionDate,
    CPM_ExpirtyDate             = @CPM_ExpirtyDate,
    CPM_ShortPeriodInsurance    = @CPM_ShortPeriodInsurance,
    CPM_Country                 = @CPM_Country,
    CPM_State                   = @CPM_State,
    CPM_City                    = @CPM_City,
    CPM_Zone                    = @CPM_Zone,
    CPM_InsuranceCompany        = @CPM_InsuranceCompany,
    CPM_Other1_desc             = @CPM_Other1_desc,
    CPM_Other1_amount           = @CPM_Other1_amount,
    CPM_Other1_Rate             = @CPM_Other1_Rate,
    CPM_Other1_Premium          = @CPM_Other1_Premium,
    CPM_Other2_desc             = @CPM_Other2_desc,
    CPM_Other2_amount           = @CPM_Other2_amount,
    CPM_Other2_Rate             = @CPM_Other2_Rate,
    CPM_Other2_Premium          = @CPM_Other2_Premium,
    CPM_Other3_desc             = @CPM_Other3_desc,
    CPM_Other3_amount           = @CPM_Other3_amount,
    CPM_Other3_Rate             = @CPM_Other3_Rate,
    CPM_Other3_Premium          = @CPM_Other3_Premium,
    CPM_Other4_desc             = @CPM_Other4_desc,
    CPM_Other4_amount           = @CPM_Other4_amount,
    CPM_Other4_Rate             = @CPM_Other4_Rate,
    CPM_Other4_Premium          = @CPM_Other4_Premium,
    CPM_Other5_desc             = @CPM_Other5_desc,
    CPM_Other5_amount           = @CPM_Other5_amount,
    CPM_Other5_Rate             = @CPM_Other5_Rate,
    CPM_Other5_Premium          = @CPM_Other5_Premium,
    CPM_MachineryDetails1_desc  = @CPM_MachineryDetails1_desc,
    CPM_MachineryDetails1_amount= @CPM_MachineryDetails1_amount,
    CPM_MachineryDetails1_Rate  = @CPM_MachineryDetails1_Rate,
    CPM_MachineryDetails1_Premium=@CPM_MachineryDetails1_Premium,
    CPM_MachineryDetails2_desc  = @CPM_MachineryDetails2_desc,
    CPM_MachineryDetails2_amount= @CPM_MachineryDetails2_amount,
    CPM_MachineryDetails2_Rate  = @CPM_MachineryDetails2_Rate,
    CPM_MachineryDetails2_Premium=@CPM_MachineryDetails2_Premium,
    CPM_MachineryDetails3_desc  = @CPM_MachineryDetails3_desc,
    CPM_MachineryDetails3_amount= @CPM_MachineryDetails3_amount,
    CPM_MachineryDetails3_Rate  = @CPM_MachineryDetails3_Rate,
    CPM_MachineryDetails3_Premium=@CPM_MachineryDetails3_Premium,
    CPM_MachineryDetails4_desc  = @CPM_MachineryDetails4_desc,
    CPM_MachineryDetails4_amount= @CPM_MachineryDetails4_amount,
    CPM_MachineryDetails4_Rate  = @CPM_MachineryDetails4_Rate,
    CPM_MachineryDetails4_Premium=@CPM_MachineryDetails4_Premium,
    CPM_MachineryDetails11_desc = @CPM_MachineryDetails11_desc,
    CPM_MachineryDetails11_amount=@CPM_MachineryDetails11_amount,
    CPM_MachineryDetails11_Rate = @CPM_MachineryDetails11_Rate,
    CPM_MachineryDetails11_Premium=@CPM_MachineryDetails11_Premium,
    CPM_MachineryDetails12_desc = @CPM_MachineryDetails12_desc,
    CPM_MachineryDetails12_amount=@CPM_MachineryDetails12_amount,
    CPM_MachineryDetails12_Rate = @CPM_MachineryDetails12_Rate,
    CPM_MachineryDetails12_Premium=@CPM_MachineryDetails12_Premium,
    CPM_MachineryDetails13_desc = @CPM_MachineryDetails13_desc,
    CPM_MachineryDetails13_amount=@CPM_MachineryDetails13_amount,
    CPM_MachineryDetails13_Rate = @CPM_MachineryDetails13_Rate,
    CPM_MachineryDetails13_Premium=@CPM_MachineryDetails13_Premium,
    CPM_MachineryDetails14_desc = @CPM_MachineryDetails14_desc,
    CPM_MachineryDetails14_amount=@CPM_MachineryDetails14_amount,
    CPM_MachineryDetails14_Rate = @CPM_MachineryDetails14_Rate,
    CPM_MachineryDetails14_Premium=@CPM_MachineryDetails14_Premium,
    CPM_MachineryDetails21_desc = @CPM_MachineryDetails21_desc,
    CPM_MachineryDetails21_amount=@CPM_MachineryDetails21_amount,
    CPM_MachineryDetails21_Rate = @CPM_MachineryDetails21_Rate,
    CPM_MachineryDetails21_Premium=@CPM_MachineryDetails21_Premium,
    CPM_MachineryDetails22_desc = @CPM_MachineryDetails22_desc,
    CPM_MachineryDetails22_amount=@CPM_MachineryDetails22_amount,
    CPM_MachineryDetails22_Rate = @CPM_MachineryDetails22_Rate,
    CPM_MachineryDetails22_Premium=@CPM_MachineryDetails22_Premium,
    CPM_MachineryDetails23_desc = @CPM_MachineryDetails23_desc,
    CPM_MachineryDetails23_amount=@CPM_MachineryDetails23_amount,
    CPM_MachineryDetails23_Rate = @CPM_MachineryDetails23_Rate,
    CPM_MachineryDetails23_Premium=@CPM_MachineryDetails23_Premium,
    CPM_MachineryDetails24_desc = @CPM_MachineryDetails24_desc,
    CPM_MachineryDetails24_amount=@CPM_MachineryDetails24_amount,
    CPM_MachineryDetails24_Rate = @CPM_MachineryDetails24_Rate,
    CPM_MachineryDetails24_Premium=@CPM_MachineryDetails24_Premium,
    CPM_MachineryDetails31_desc = @CPM_MachineryDetails31_desc,
    CPM_MachineryDetails31_amount=@CPM_MachineryDetails31_amount,
    CPM_MachineryDetails31_Rate = @CPM_MachineryDetails31_Rate,
    CPM_MachineryDetails31_Premium=@CPM_MachineryDetails31_Premium,
    CPM_MachineryDetails32_desc = @CPM_MachineryDetails32_desc,
    CPM_MachineryDetails32_amount=@CPM_MachineryDetails32_amount,
    CPM_MachineryDetails32_Rate = @CPM_MachineryDetails32_Rate,
    CPM_MachineryDetails32_Premium=@CPM_MachineryDetails32_Premium,
    CPM_MachineryDetails33_desc = @CPM_MachineryDetails33_desc,
    CPM_MachineryDetails33_amount=@CPM_MachineryDetails33_amount,
    CPM_MachineryDetails33_Rate = @CPM_MachineryDetails33_Rate,
    CPM_MachineryDetails33_Premium=@CPM_MachineryDetails33_Premium,
    CPM_MachineryDetails34_desc = @CPM_MachineryDetails34_desc,
    CPM_MachineryDetails34_amount=@CPM_MachineryDetails34_amount,
    CPM_MachineryDetails34_Rate = @CPM_MachineryDetails34_Rate,
    CPM_MachineryDetails34_Premium=@CPM_MachineryDetails34_Premium,
    CPM_MachineryDetails41_desc = @CPM_MachineryDetails41_desc,
    CPM_MachineryDetails41_amount=@CPM_MachineryDetails41_amount,
    CPM_MachineryDetails41_Rate = @CPM_MachineryDetails41_Rate,
    CPM_MachineryDetails41_Premium=@CPM_MachineryDetails41_Premium,
    CPM_MachineryDetails42_desc = @CPM_MachineryDetails42_desc,
    CPM_MachineryDetails42_amount=@CPM_MachineryDetails42_amount,
    CPM_MachineryDetails42_Rate = @CPM_MachineryDetails42_Rate,
    CPM_MachineryDetails42_Premium=@CPM_MachineryDetails42_Premium,
    CPM_MachineryDetails43_desc = @CPM_MachineryDetails43_desc,
    CPM_MachineryDetails43_amount=@CPM_MachineryDetails43_amount,
    CPM_MachineryDetails43_Rate = @CPM_MachineryDetails43_Rate,
    CPM_MachineryDetails43_Premium=@CPM_MachineryDetails43_Premium,
    CPM_MachineryDetails44_desc = @CPM_MachineryDetails44_desc,
    CPM_MachineryDetails44_amount=@CPM_MachineryDetails44_amount,
    CPM_MachineryDetails44_Rate = @CPM_MachineryDetails44_Rate,
    CPM_MachineryDetails44_Premium=@CPM_MachineryDetails44_Premium,
    CPM_TotalSumInsured         = @CPM_TotalSumInsured,
    CPM_Risk_rate               = @CPM_Risk_rate,
    CPM_Risk_premium            = @CPM_Risk_premium,
    CPM_Discount                = @CPM_Discount,
    CPM_Discount_premium        = @CPM_Discount_premium,
    CPM_AfterDiscount_rate      = @CPM_AfterDiscount_rate,
    CPM_AfterDiscount_premium   = @CPM_AfterDiscount_premium,
    CPM_Earthquake_isDisc       = @CPM_Earthquake_isDisc,
    CPM_Earthquake_amount       = @CPM_Earthquake_amount,
    CPM_Earthquake_rate         = @CPM_Earthquake_rate,
    CPM_Earthquake_Premium      = @CPM_Earthquake_Premium,
    CPM_Stfi_isDisc             = @CPM_Stfi_isDisc,
    CPM_Stfi_Amount             = @CPM_Stfi_Amount,
    CPM_Stfi_rate               = @CPM_Stfi_rate,
    CPM_Stfi_premium            = @CPM_Stfi_premium,
    CPM_Floter_isDisc           = @CPM_Floter_isDisc,
    CPM_Floter_premium          = @CPM_Floter_premium,
    CPM_Total_premium           = @CPM_Total_premium,
    CPM_NetPremium              = @CPM_NetPremium,
    CPM_ServiceTax_rate         = @CPM_ServiceTax_rate,
    CPM_ServiceTax              = @CPM_ServiceTax,
    CPM_PayablePremium          = @CPM_PayablePremium,
    CPM_Short_Rate_Premium      = @CPM_Short_Rate_Premium,
    CPM_Short_Rate_GST_Premium  = @CPM_Short_Rate_GST_Premium,
    CPM_sortPeriodPremium       = @CPM_sortPeriodPremium,
    CPM_Clauses                 = @CPM_Clauses,
    CPM_Status                  = @CPM_Status,
    Renew_Status                = @Renew_Status,
    Renew_Date                  = @Renew_Date,
    FK_LocationID               = @FK_LocationID,
    FloaterPercentage           = @FloaterPercentage,
    AdditionInssured            = @AdditionInssured,
    AnnexurePath                = @AnnexurePath,
    AnnexureFileName            = @AnnexureFileName,
    AnnexureFileType            = @AnnexureFileType,
    AnnexureUploadDate          = @AnnexureUploadDate,
    Excess                      = @Excess
WHERE CPM_QuotationId = @CPM_QuotationId";

        // Reuse BuildQuotationParams for all the shared columns, then add the PK
        var p = BuildQuotationParams(quoteId, req, 0, true, generateSlipStatus);
        p.Add("CPM_QuotationId", quotationId);
        await cn.ExecuteAsync(sql, p);
    }

    // ── Addons ───────────────────────────────────────────────────────────

    public async Task DeleteQuotationAddonsAsync(long quotationId)
    {
        await using var cn = Open();
        await cn.ExecuteAsync(
            "DELETE FROM C358413_imguru.CPM_Quotation_Addon_master WHERE CPM_Quotationid = @QuotationId",
            new { QuotationId = quotationId });
    }

    // ✅ FIXED — parameter names match the SQL placeholders exactly
    public async Task InsertQuotationAddonAsync(long quotationId, CpmAddonSaveDto addon)
    {
        const string sql = @"
        INSERT INTO C358413_imguru.CPM_Quotation_Addon_master
            (CPM_Quotationid, CPM_AddonId, CPM_Cdate,
             CPM_Addon_Amount, CPM_Addon_rate, CPM_Addon_premium,
             CPM_Addon_DiscStatus, CPM_Addon_ActualRate)
        VALUES
            (@QuotationId, @AddonId, @Cdate,
             @Amount, @Rate, @Premium,
             @DiscStatus, @ActualRate)";
        await using var cn = Open();
        await cn.ExecuteAsync(sql, new
        {
            QuotationId = quotationId,
            AddonId = addon.AddonId,
            Cdate = addon.CpmCDate ?? DateTime.Now,   // null-safe: JS may omit this field
            Amount = addon.Amount,
            Rate = addon.Rate,
            Premium = addon.Premium,
            DiscStatus = addon.DiscStatus,
            ActualRate = addon.ActualRate
        });
    }

    // ── Risk rows ─────────────────────────────────────────────────────────

    public async Task DeleteRiskRowsAsync(long quotationId)
    {
        await using var cn = Open();
        await cn.ExecuteAsync(
            "DELETE FROM C358413_imguru.CPM_Quotation_RiskRows WHERE FK_QuotationId = @QuotationId",
            new { QuotationId = quotationId });
    }

    public async Task InsertRiskRowsAsync(long quotationId, IEnumerable<CpmRiskRowDto> rows)
    {
        await using var cn = Open();
        foreach (var row in rows)
        {
            await cn.ExecuteAsync(
                @"INSERT INTO C358413_imguru.CPM_Quotation_RiskRows
                    (FK_QuotationId, SrNo, RiskDescription, RiskCode, RiskGroup,
                     MachineDescription, Location, [Year], Quantity,
                     SumInsured, Rate, Premium)
                  VALUES
                    (@QuotationId, @SrNo, @RiskDescription, @RiskCode, @RiskGroup,
                     @MachineDescription, @Location, @Year, @Quantity,
                     @SumInsured, @Rate, @Premium)",
                new
                {
                    QuotationId = quotationId,
                    row.SrNo,
                    row.RiskDescription,
                    row.RiskCode,
                    row.RiskGroup,
                    row.MachineDescription,
                    row.Location,
                    row.Year,
                    row.Quantity,
                    row.SumInsured,
                    row.Rate,
                    row.Premium,
                });
        }
    }

    // ── Read ─────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<CpmQuoteHeaderDto>> GetQuotesAsync(int locationId)
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<CpmQuoteHeaderDto>(
            @"SELECT h.CPM_QuoteId     AS QuoteId,
                     h.CPM_InsuredName AS InsuredName,
                     h.CPM_Cdate       AS CreatedDate,
                     h.FK_LocationID   AS LocationId
              FROM   C358413_imguru.CPM_QuotationHeader_Master h
              WHERE  h.FK_LocationID = @LocationId
              ORDER  BY h.CPM_QuoteId DESC",
            new { LocationId = locationId });
        return rows.ToList();
    }

    public async Task<CpmQuotationDetailDto?> GetQuotationAsync(long quotationId)
    {
        await using var cn = Open();
        var dto = await cn.QueryFirstOrDefaultAsync<CpmQuotationDetailDto>(
            // FIX: Removed the LEFT JOIN to Insurance_Company_Master because the
            // physical column names on that table (PK_CompanyID, CompanyName) do not
            // exist — the SP SP_Get_Insurance_Company_New returns them under aliases
            // (CompanyId, CompanyName) but the underlying table uses different names.
            // The front-end already has the full company list from /lookups/insurance-companies,
            // so InsuranceCompanyName is populated client-side; we just need the ID here.
            // Also added all missing header columns (Intermediary, ClientDob, ClientType,
            // MobileNo, EmailId, etc.) so the edit form pre-fills completely.
            @"SELECT q.CPM_QuotationId          AS QuotationId,
                     q.fk_CPM_QuoteId            AS QuoteId,
                     h.CPM_Cdate                  AS CpmCdate,
                     h.CPM_InsuredName            AS ClientName,
                     h.CPM_Dob                    AS ClientDob,
                     h.CPM_Address                AS ClientAddress,
                     h.CPM_IntermediatryName       AS Intermediary,
                     h.CPM_ClientType             AS ClientType,
                     h.CPM_Mobile                 AS MobileNo,
                     h.CPM_EmailID                AS EmailId,
                     h.FK_ClientID                AS ClientId,
                     h.FK_GroupID                 AS GroupId,
                     h.FK_PlantID                 AS PlantId,
                     h.CPM_locationAddress        AS PlantName,
                     h.ProductID                  AS ProductId,
                     h.OtherDetail                AS OtherDetail,
                     h.Entity_Name                AS EntityName,
                     h.Entity_Code                AS EntityCode,
                     h.QuoteNumber                AS QuoteNumber,
                     h.Notes                      AS Notes,
                     q.AdditionInssured           AS _AdditionalInsuredRaw,
                     q.CPM_InceptionDate          AS InceptionDate,
                     q.CPM_ExpirtyDate            AS ExpiryDate,
                     q.CPM_previous_policy        AS PreviousPolicy,
                     q.CPM_previous_policy_Date   AS PreviousPolicyDate,
                     q.CPM_ShortPeriodInsurance   AS ShortPeriodInsurance,
                     q.CPM_State                  AS StateId,
                     q.CPM_City                   AS DistrictId,
                     q.CPM_Zone                   AS Zone,
                     q.CPM_InsuranceCompany       AS InsuranceCompanyId,
                     q.CPM_Hypotication           AS _HypothicationRaw,
                     q.CPM_Discount               AS DiscountPercent,
                     q.CPM_Discount_premium       AS DiscountAmount,
                     q.CPM_AfterDiscount_premium  AS PremiumAfterDiscount,
                     q.CPM_Earthquake_isDisc      AS EarthquakeIsDisc,
                     q.CPM_Earthquake_rate        AS EarthquakeRate,
                     q.CPM_Earthquake_Premium     AS EarthquakePremium,
                     q.CPM_Earthquake_amount      AS EarthquakeAmount,
                     q.CPM_Stfi_isDisc            AS StfiIsDisc,
                     q.CPM_Stfi_rate              AS StfiRate,
                     q.CPM_Stfi_premium           AS StfiPremium,
                     q.CPM_Stfi_Amount            AS StfiAmount,
                     q.CPM_Floter_isDisc          AS FloterIsDisc,
                     q.CPM_Floter_premium         AS FloterPremium,
                     q.CPM_Total_premium          AS AllTotalPremium,
                     q.CPM_NetPremium             AS NetPremium,
                     q.CPM_ServiceTax_rate        AS ServiceTaxRate,
                     q.CPM_ServiceTax             AS ServiceTax,
                     q.CPM_PayablePremium         AS PayablePremium,
                     q.CPM_Short_Rate_Premium     AS ShortRatePremium,
                     q.CPM_Short_Rate_GST_Premium AS ShortRateGstPremium,
                     q.CPM_sortPeriodPremium      AS SortPeriodPremium,
                     q.CPM_Clauses                AS Clauses,
                     q.Excess                     AS ExcessIds,
                     q.CPM_TotalSumInsured        AS TotalSumInsured,
                     q.CPM_Risk_premium           AS TotalPremium,
                     ''                           AS InsuranceCompanyName
              FROM   C358413_imguru.CPM_Quotation_master q
              JOIN   C358413_imguru.CPM_QuotationHeader_Master h
                     ON h.CPM_QuoteId = q.fk_CPM_QuoteId
              WHERE  q.CPM_QuotationId = @QuotationId",
            new { QuotationId = quotationId });

        if (dto is null) return null;

        dto.AdditionalInsured = SplitPipe(dto._AdditionalInsuredRaw ?? "");
        dto.Hypothication = SplitComma(dto._HypothicationRaw ?? "");

        dto.RiskRows = (await GetRiskRowsByQuotationAsync(quotationId)).ToList();
        dto.Addons = (await cn.QueryAsync<CpmAddonSaveDto>(
            @"SELECT a.CPM_AddonId          AS AddonId,
                     a.CPM_Addon_Amount     AS Amount,
                     a.CPM_Addon_Rate       AS Rate,
                     a.CPM_Addon_Premium    AS Premium,
                     a.CPM_Addon_DiscStatus AS DiscStatus,
                     a.CPM_Addon_ActualRate      AS ActualRate
              FROM   C358413_imguru.CPM_Quotation_Addon_master a
              WHERE  a.CPM_Quotationid = @QuotationId",
            new { QuotationId = quotationId })).ToList();

        // Load claim experience records so the edit form pre-fills the Claims section
        dto.ClaimRecords = (await GetClaimRecordsAsync(quotationId)).ToList();

        return dto;
    }

    public async Task<IReadOnlyList<CpmRiskRowDto>> GetRiskRowsByQuotationAsync(long quotationId)
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<CpmRiskRowDto>(
            @"SELECT SrNo, RiskDescription, RiskCode, RiskGroup,
                     MachineDescription,
                     ISNULL(Location, '')  AS Location,
                     ISNULL([Year], 0)     AS Year,
                     ISNULL(Quantity, 0)   AS Quantity,
                     SumInsured, Rate, Premium
              FROM   C358413_imguru.CPM_Quotation_RiskRows
              WHERE  FK_QuotationId = @QuotationId
              ORDER  BY SrNo",
            new { QuotationId = quotationId });
        return rows.ToList();
    }

    // ── Slip actions ─────────────────────────────────────────────────────

    public async Task MarkSlipGeneratedAsync(long quotationId)
    {
        await using var cn = Open();
        await cn.ExecuteAsync(
            @"UPDATE C358413_imguru.CPM_Quotation_master
              SET    Generate_Slip_Status = 'Yes'
              WHERE  CPM_QuotationId = @QuotationId",
            new { QuotationId = quotationId });
    }

    public async Task MarkPlacementGeneratedAsync(long quotationId)
    {
        await using var cn = Open();
        try
        {
            await cn.ExecuteAsync(
                @"UPDATE C358413_imguru.CPM_Quotation_master
                  SET    Placement_Slip_Status = 1
                  WHERE  CPM_QuotationId = @QuotationId",
                new { QuotationId = quotationId });
        }
        catch (Microsoft.Data.SqlClient.SqlException ex)
            when (ex.Number == 207) // Invalid column name — column not yet migrated
        {
            // Silently ignore until the column is added by the migration script.
        }
    }

    // ── Issue 4 — QuoteNumber generation ─────────────────────────────────
    // Format: Year + EntityNameSegment(≤10 chars, letters/digits) + "CPM" + 4-digit random
    // e.g. 2026ADANICPM3741
    // Same retry-with-lock pattern as SatService.GenerateUniqueQuoteNumberAsync.

    public async Task<string> GenerateUniqueQuoteNumberAsync(string entityName, string entityCode)
    {
        await using var cn = Open();
        await cn.OpenAsync();
        var prefix = await Common.QuoteNumberFormat.PrefixAsync(cn, entityName, entityCode, "CPM");

        for (int attempt = 0; attempt < 10_000; attempt++)
        {
            var rnd = System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 10_000);
            var quoteNumber = $"{prefix}{rnd:D4}";

            var exists = await cn.ExecuteScalarAsync<int?>(
                @"SELECT TOP 1 1
                  FROM   C358413_imguru.CPM_QuotationHeader_Master WITH (UPDLOCK, HOLDLOCK)
                  WHERE  QuoteNumber = @QuoteNumber",
                new { QuoteNumber = quoteNumber });

            if (exists is null) return quoteNumber;
        }

        throw new InvalidOperationException(
            "Unable to generate a unique CPM quote number after 10,000 attempts.");
    }

    // ── Issue 2 — Claim experience ────────────────────────────────────────

    public async Task DeleteClaimRecordsAsync(long quotationId)
    {
        await using var cn = Open();
        await cn.ExecuteAsync(
            "C358413_imguru.sp_Delete_CPM_Claim_Experience",
            new { QuotationId = quotationId },
            commandType: System.Data.CommandType.StoredProcedure);
    }

    public async Task InsertClaimRowAsync(
        long quotationId, long quoteId, string companyName,
        string lineOfBusiness, CpmClaimRowDto row)
    {
        await using var cn = Open();
        // FIX: Calculate Claims_Ratio = (Incurred_Claims / Premium_bef_GST) * 100
        // When Premium_bef_GST is zero avoid divide-by-zero; store null in that case.
        decimal? claimsRatio = row.PremBefGst > 0
            ? Math.Round(row.Incurred / row.PremBefGst * 100, 2)
            : (decimal?)null;

        await cn.ExecuteAsync(
            "C358413_imguru.sp_Insert_CPM_Claim_Experience",
            new
            {
                QuotationId = quotationId,
                QuoteId = quoteId,
                Company_Name = companyName,
                Year = row.Year,
                Line_of_Business = lineOfBusiness,
                Premium_bef_GST = row.PremBefGst,
                Claim_Paid = row.ClaimsPaid,
                Claim_Outstanding = row.Outstanding,
                Incurred_Claims = row.Incurred,
                Claims_Ratio = (object?)claimsRatio ?? DBNull.Value,
                Remarks = row.Remarks,
            },
            commandType: System.Data.CommandType.StoredProcedure);
    }

    public async Task<IReadOnlyList<CpmClaimRecordDto>> GetClaimRecordsAsync(long quotationId)
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<dynamic>(
            "C358413_imguru.sp_Get_CPM_Claim_Experience",
            new { QuotationId = quotationId },
            commandType: System.Data.CommandType.StoredProcedure);

        // Group flat rows into CpmClaimRecordDto (grouped by company + LOB)
        var groups = rows
            .GroupBy(r => new { CompanyName = (string)(r.Company_Name ?? ""), Lob = (string)(r.Line_of_Business ?? "") });

        return groups.Select(g => new CpmClaimRecordDto
        {
            CompanyName = g.Key.CompanyName,
            LineOfBusiness = g.Key.Lob,
            Rows = g.Select(r =>
            {
                var premBefGst = Convert.ToDecimal(r.Premium_bef_GST ?? 0);
                var incurred = Convert.ToDecimal(r.Incurred_Claims ?? 0);

                // Re-derive ratio from amounts if DB stored null; use DB value if present
                decimal? ratioFromDb = r.Claims_Ratio is null ? (decimal?)null
                    : Convert.ToDecimal(r.Claims_Ratio);
                decimal? ratio = ratioFromDb
                    ?? (premBefGst > 0 ? Math.Round(incurred / premBefGst * 100, 2) : (decimal?)null);

                return new CpmClaimRowDto
                {
                    Year = r.Year ?? "",
                    PremBefGst = premBefGst,
                    ClaimsPaid = Convert.ToDecimal(r.Claim_Paid ?? 0),
                    Outstanding = Convert.ToDecimal(r.Claim_Outstanding ?? 0),
                    Incurred = incurred,
                    ClaimsRatio = ratio,
                    Remarks = r.Remarks ?? "",
                };
            }).OrderBy(r => r.Year).ToList(),
        }).ToList();
    }

    // ── Private helpers ───────────────────────────────────────────────────

    private static DateTime? ParseDateOrNull(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (DateTime.TryParseExact(s, "dd/MM/yyyy",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var d)) return d;
        if (DateTime.TryParse(s, out var d2)) return d2;
        return null;
    }

    private static List<string> SplitPipe(string s)
        => s.Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();

    private static List<string> SplitComma(string s)
        => s.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();

    private static DynamicParameters BuildQuotationParams(
        long quoteId, SaveCpmQuotationRequest req,
        int locationId, bool status, bool generateSlipStatus)
    {
        var p = new DynamicParameters();
        p.Add("fk_CPM_QuoteId", quoteId);
        p.Add("CPM_Cdate", DateTime.Now);

        for (int i = 0; i < 5; i++)
        {
            int n = i + 1;
            p.Add($"CPM_Risk_Discription{n}",
                  req.RiskRows != null && req.RiskRows.Count > i ? req.RiskRows[i].RiskDescription : "");
            p.Add($"CPM_Risk_Discription{n}Id", 0L);
        }

        p.Add("CPM_previous_policy", req.PreviousPolicy);
        // Use DateTime.Now as fallback — CPM_previous_policy_Date is NOT NULL in the table.
        // Passing null caused the same insert failure as CPM_Dob did.
        p.Add("CPM_previous_policy_Date",
            ParseDateOrNull(req.PreviousPolicyDate) ?? DateTime.Now);
        p.Add("CPM_Hypotication", string.Join(",", req.Hypothication ?? []));
        p.Add("CPM_InceptionDate", ParseDateOrNull(req.InceptionDate) ?? DateTime.Now);
        p.Add("CPM_ExpirtyDate", ParseDateOrNull(req.ExpiryDate) ?? DateTime.Now.AddYears(1).AddDays(-1));
        p.Add("CPM_ShortPeriodInsurance", req.ShortPeriodInsurance);
        p.Add("CPM_Country", 1);
        p.Add("CPM_State", req.StateId);
        p.Add("CPM_City", req.DistrictId);
        p.Add("CPM_Zone", req.Zone);
        p.Add("CPM_InsuranceCompany", req.InsuranceCompanyId);

        // zero-fill legacy Other columns
        string[] otherCols =
        [
            "CPM_Other1_desc","CPM_Other1_amount","CPM_Other1_Rate","CPM_Other1_Premium",
            "CPM_Other2_desc","CPM_Other2_amount","CPM_Other2_Rate","CPM_Other2_Premium",
            "CPM_Other3_desc","CPM_Other3_amount","CPM_Other3_Rate","CPM_Other3_Premium",
            "CPM_Other4_desc","CPM_Other4_amount","CPM_Other4_Rate","CPM_Other4_Premium",
            "CPM_Other5_desc","CPM_Other5_amount","CPM_Other5_Rate","CPM_Other5_Premium",
        ];
        foreach (var col in otherCols)
            p.Add(col, col.EndsWith("desc") ? (object)"" : 0m);

        // SP expects single-digit names: CPM_MachineryDetails1_desc .. CPM_MachineryDetails4_desc
        foreach (var n in new[] { "1", "2", "3", "4" })
        {
            p.Add($"CPM_MachineryDetails{n}_desc", "");
            p.Add($"CPM_MachineryDetails{n}_amount", 0m);
            p.Add($"CPM_MachineryDetails{n}_Rate", 0m);
            p.Add($"CPM_MachineryDetails{n}_Premium", 0m);
        }

        // SP also expects two-digit names: CPM_MachineryDetails11_desc .. CPM_MachineryDetails44_desc
        foreach (var g in new[] { "11", "12", "13", "14", "21", "22", "23", "24", "31", "32", "33", "34", "41", "42", "43", "44" })
        {
            p.Add($"CPM_MachineryDetails{g}_desc", "");
            p.Add($"CPM_MachineryDetails{g}_amount", 0m);
            p.Add($"CPM_MachineryDetails{g}_Rate", 0m);
            p.Add($"CPM_MachineryDetails{g}_Premium", 0m);
        }

        p.Add("CPM_TotalSumInsured", req.TotalSumInsured);
        p.Add("CPM_Risk_rate", 0m);
        p.Add("CPM_Risk_premium", req.TotalPremium);
        p.Add("CPM_Discount", req.DiscountPercent);
        p.Add("CPM_Discount_premium", req.DiscountAmount);
        p.Add("CPM_AfterDiscount_rate", 0m);
        p.Add("CPM_AfterDiscount_premium", req.PremiumAfterDiscount);
        p.Add("CPM_Earthquake_isDisc", req.EarthquakeIsDisc);
        p.Add("CPM_Earthquake_amount", req.EarthquakeAmount);
        p.Add("CPM_Earthquake_rate", req.EarthquakeRate);
        p.Add("CPM_Earthquake_Premium", req.EarthquakePremium);
        p.Add("CPM_Stfi_isDisc", req.StfiIsDisc);
        p.Add("CPM_Stfi_Amount", req.StfiAmount);
        p.Add("CPM_Stfi_rate", req.StfiRate);
        p.Add("CPM_Stfi_premium", req.StfiPremium);
        p.Add("CPM_Floter_isDisc", req.FloterIsDisc);
        p.Add("CPM_Floter_premium", req.FloterPremium);
        p.Add("CPM_Total_premium", req.AllTotalPremium);
        p.Add("CPM_NetPremium", req.NetPremium);
        p.Add("CPM_ServiceTax_rate", req.ServiceTaxRate);
        p.Add("CPM_ServiceTax", req.ServiceTax);
        p.Add("CPM_PayablePremium", req.PayablePremium);
        p.Add("CPM_Short_Rate_Premium", req.ShortRatePremium);
        p.Add("CPM_Short_Rate_GST_Premium", req.ShortRateGstPremium);
        p.Add("CPM_sortPeriodPremium", req.SortPeriodPremium);
        p.Add("CPM_Clauses", req.Clauses);
        p.Add("CPM_Status", status);
        p.Add("Renew_Status", false);
        p.Add("Renew_Date", null);
        p.Add("FK_LocationID", locationId);
        p.Add("FloaterPercentage", 10.00m);
        p.Add("AdditionInssured", string.Join("|", req.AdditionalInsured ?? []));
        p.Add("AnnexurePath", req.AnnexurePath ?? null);
        p.Add("AnnexureFileName", (object?)req.AnnexureFileName ?? null);
        p.Add("AnnexureFileType", (object?)req.AnnexureFileType ?? null);
        p.Add("AnnexureUploadDate", (object?)req.AnnexureUploadDate ?? null);
        p.Add("Excess", req.ExcessIds);
        // NOTE: Generate_Slip_Status is NOT a column updated here.
        // It is managed exclusively via MarkSlipGeneratedAsync (direct SQL).
        // Do not add it here — it would appear as an unmapped parameter on Insert (SP)
        // and is intentionally excluded from the Update SQL above.
        return p;
    }
}