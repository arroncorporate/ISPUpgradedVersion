using System.Data;
using ArronInsurance.Api.DTOs.Boiler;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.Boiler;

/// <summary>
/// All DB calls for the Boiler &amp; Pressure Plant module.
/// Header / calc / category / add-on SPs are the same ones the old Boiler_Risk_Calc_Master.aspx.cs used
/// (header SPs altered by Database/Boiler/Boiler_Migration.sql to accept Entity_Name / Entity_Code / QuoteNumber).
/// </summary>
public sealed class BoilerRepository : IBoilerRepository
{
    private const string Schema = "C358413_imguru";
    private readonly string _connectionString;

    public BoilerRepository(IConfiguration configuration)
        => _connectionString =
            configuration.GetConnectionString("InsuranceDb")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("No DB connection string configured.");

    private SqlConnection Open() => new(_connectionString);

    /// <summary>Old ASPX getDatetime("") returned 01/01/1800 for blank dates (NOT NULL columns).</summary>
    private static readonly DateTime BlankDate = new(1800, 1, 1);

    // ── Lookups ──────────────────────────────────────────────────────────

    /// <summary>All active descriptions, for the "Project Description" auto-complete list.</summary>
    public async Task<IReadOnlyList<BoilerDescriptionDto>> GetDescriptionsAsync()
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<BoilerDescriptionDto>(
            $@"SELECT PK_Risk_DescID        AS Id,
                      Boiler_Descrition     AS Description,
                      Boiler_BasicRate      AS BasicRate,
                      Boiler_StipulatedRate AS StipulatedRate
               FROM   {Schema}.Boiler_Risk_Desc_Master (NOLOCK)
               WHERE  Boiler_Status = 1
               ORDER  BY PK_Risk_DescID");
        return rows.ToList();
    }

    /// <summary>
    /// Old TxtDescription_TextChanged: SP_Get_Boiler_Risk_Desc_Master_AutoComplete(@Description),
    /// first row's Boiler_BasicRate / Boiler_StipulatedRate.
    /// </summary>
    public async Task<BoilerDescriptionDto?> GetDescriptionRatesAsync(string description)
    {
        await using var cn = Open();
        var row = (await cn.QueryAsync(
            $"{Schema}.SP_Get_Boiler_Risk_Desc_Master_AutoComplete",
            new { Description = description.Trim() },
            commandType: CommandType.StoredProcedure)).FirstOrDefault();
        if (row is null) return null;
        var d = (IDictionary<string, object?>)row;
        return new BoilerDescriptionDto(
            Convert.ToInt64(d["PK_Risk_DescID"] ?? 0),
            Convert.ToString(d["Boiler_Descrition"]) ?? "",
            Convert.ToDecimal(d["Boiler_BasicRate"] ?? 0m),
            Convert.ToDecimal(d["Boiler_StipulatedRate"] ?? 0m));
    }

    /// <summary>Old ASPX fillAddons(): linqObj.SP_Get_Boiler_Risk_Desc_Addon_Master().</summary>
    public async Task<IReadOnlyList<BoilerAddonDto>> GetAddonsAsync()
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync(
            $"{Schema}.SP_Get_Boiler_Risk_Desc_Addon_Master",
            commandType: CommandType.StoredProcedure);
        return rows.Select(r =>
        {
            var d = (IDictionary<string, object?>)r;
            return new BoilerAddonDto
            {
                Boiler_AddonId = Convert.ToInt64(d["Boiler_AddonId"] ?? 0),
                Boiler_AddonName = Convert.ToString(d["Boiler_AddonName"]) ?? "",
                Boiler_Percentage = Convert.ToDecimal(d["Boiler_Percentage"] ?? 0m),
                Boiler_PerMille = Convert.ToDecimal(d["Boiler_PerMille"] ?? 0m),
                Boiler_SumInsured = d["Boiler_SumInsured"] is bool b && b,
                Boiler_PerMile_Percent = Convert.ToDecimal(d["Boiler_PerMile_Percent"] ?? 0m),
                Boiler_Factors = Convert.ToString(d["Boiler_Factors"]) ?? "",
                Boiler_Formula = Convert.ToString(d["Boiler_Formula"]) ?? "",
            };
        }).ToList();
    }

    /// <summary>Old GetServiceTax(): latest ServiceTax_master row with ApplicableFrom_Date &lt;= inception.</summary>
    public async Task<decimal> GetServiceTaxRateAsync(DateTime inceptionDate)
    {
        await using var cn = Open();
        var rate = await cn.QueryFirstOrDefaultAsync<decimal?>(
            $@"SELECT TOP 1 ServiceTaxPer
               FROM   {Schema}.ServiceTax_master (NOLOCK)
               WHERE  ApplicableFrom_Date <= @Date
               ORDER  BY ApplicableFrom_Date DESC",
            new { Date = inceptionDate });
        return rate ?? 18m;
    }

    // ── Duplicate check ──────────────────────────────────────────────────

    /// <summary>Old CheckDuplication(): SP_Check_Duplication_Boiler (inception ± 30 days).</summary>
    public async Task<IReadOnlyList<BoilerDuplicateRowDto>> CheckDuplicationAsync(
        string clientType, string name, long companyId, string previousPolicyNo, DateTime fromDate, DateTime toDate)
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync(
            $"{Schema}.SP_Check_Duplication_Boiler",
            new
            {
                ClientType = clientType,
                Name = name,
                CompanyID = companyId,
                PrePolicyNo = previousPolicyNo,
                FromDate = fromDate,
                ToDate = toDate
            },
            commandType: CommandType.StoredProcedure);

        return rows.Select(r =>
        {
            var d = (IDictionary<string, object?>)r;
            return new BoilerDuplicateRowDto
            {
                QuoteId = Convert.ToInt64(d["FK_QuoteID"] ?? 0),
                QuotationId = Convert.ToInt64(d["PK_QuotationID"] ?? 0),
                InsuredName = Convert.ToString(d["Boiler_InsuredName"]) ?? "",
                InsuranceCompany = Convert.ToString(d["ins_companysortName"]) ?? "",
                InceptionDate = d["Boiler_InceptionDate"] as DateTime?,
                PayablePremium = Convert.ToDecimal(d["Boiler_Payable_Premium"] ?? 0m),
            };
        }).ToList();
    }

    // ── Quote header ─────────────────────────────────────────────────────

    /// <summary>Same format as CPM / MBD: Year + EntitySegment(≤10) + "BOILER" + 4-digit random.</summary>
    public async Task<string> GenerateUniqueQuoteNumberAsync(string entityName, string entityCode)
    {
        await using var cn = Open();
        await cn.OpenAsync();
        var prefix = await Common.QuoteNumberFormat.PrefixAsync(cn, entityName, entityCode, "BOILER");

        for (int attempt = 0; attempt < 10_000; attempt++)
        {
            var rnd = System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 10_000);
            var quoteNumber = $"{prefix}{rnd:D4}";

            var exists = await cn.ExecuteScalarAsync<int?>(
                $@"SELECT TOP 1 1
                   FROM   {Schema}.Boiler_Risk_Desc_Header_Master WITH (UPDLOCK, HOLDLOCK)
                   WHERE  QuoteNumber = @QuoteNumber",
                new { QuoteNumber = quoteNumber });

            if (exists is null) return quoteNumber;
        }

        throw new InvalidOperationException("Unable to generate a unique Boiler quote number.");
    }

    public async Task<long> InsertQuoteHeaderAsync(SaveBoilerQuotationRequest req, int locationId, long loginId, bool status)
    {
        var p = HeaderParams(req, loginId, status);
        p.Add("Boiler_Cdate", DateTime.Now);
        p.Add("FK_LocationID", locationId);
        p.Add("QuoteNumber", req.QuoteNumber);
        p.Add("ReturnValue", dbType: DbType.Int32, direction: ParameterDirection.ReturnValue);

        await using var cn = Open();
        await cn.ExecuteAsync($"{Schema}.SP_Insert_Boiler_Risk_Desc_Header_Master", p,
            commandType: CommandType.StoredProcedure);

        // The SP ends with RETURN SCOPE_IDENTITY() (no result set).
        return p.Get<int>("ReturnValue");
    }

    public async Task UpdateQuoteHeaderAsync(long quoteId, SaveBoilerQuotationRequest req, long loginId, bool status)
    {
        var p = HeaderParams(req, loginId, status);
        p.Add("PK_QuoteId", quoteId);

        await using var cn = Open();
        await cn.ExecuteAsync($"{Schema}.SP_Update_Boiler_Risk_Desc_Header_Master", p,
            commandType: CommandType.StoredProcedure);
    }

    private static DynamicParameters HeaderParams(SaveBoilerQuotationRequest req, long loginId, bool status)
    {
        var p = new DynamicParameters();
        p.Add("Boiler_InsuredName", Trunc(req.ClientName, 400));
        p.Add("Boiler_Dob", BlankDate);                          // DOB is not captured in the CPM client flow
        p.Add("Boiler_Address", req.ClientAddress ?? "");
        p.Add("Boiler_IntermediatryName", req.Intermediary ?? "");
        p.Add("Boiler_locationAddress", req.EntityName ?? "");   // old ASPX stored the plant name here
        p.Add("Boiler_InsurerBusiness", "");
        p.Add("Boiler_ModifiedDate", DateTime.Now);
        p.Add("fk_LoginId", loginId);
        p.Add("Boiler_Status", status);
        p.Add("Boiler_ClientType", Trunc(string.IsNullOrWhiteSpace(req.ClientType) ? "Corporate" : req.ClientType, 50));
        p.Add("Boiler_Mobile", Trunc(req.MobileNo ?? "", 50));
        p.Add("Boiler_EmailID", Trunc(req.EmailId ?? "", 100));
        p.Add("FK_ClientID", req.ClientId);
        p.Add("FK_GroupID", req.GroupId);
        p.Add("FK_PlantID", req.PlantId);
        p.Add("ProductID", req.ProductId == 0 ? 12 : req.ProductId);
        p.Add("OtherDetail", req.OtherDetail ?? "");
        p.Add("Entity_Name", Trunc(req.EntityName ?? "", 500));
        p.Add("Entity_Code", Trunc(req.EntityCode ?? "", 500));
        return p;
    }

    // ── Calc (quotation) master ──────────────────────────────────────────

    public async Task<long> InsertQuotationAsync(long quoteId, SaveBoilerQuotationRequest req, BoilerPremiumSummaryDto t, int locationId, bool status)
    {
        var p = CalcParams(req, t, status);
        p.Add("FK_QuoteId", quoteId);
        p.Add("Renew_Status", false);
        p.Add("Renew_Date", BlankDate);
        p.Add("FK_LocationID", locationId);
        p.Add("ReturnValue", dbType: DbType.Int32, direction: ParameterDirection.ReturnValue);

        await using var cn = Open();
        await cn.ExecuteAsync($"{Schema}.SP_Insert_Boiler_Risk_Desc_Calc_Master", p,
            commandType: CommandType.StoredProcedure);
        return p.Get<int>("ReturnValue");
    }

    public async Task UpdateQuotationAsync(long quotationId, long quoteId, SaveBoilerQuotationRequest req, BoilerPremiumSummaryDto t, bool status)
    {
        await using var cn = Open();

        // Keep the stored slip status (old page passed hfConfirmResult; the page does not edit it).
        var slip = await cn.QueryFirstOrDefaultAsync<string?>(
            $@"SELECT Generate_Slip_Status
               FROM   {Schema}.Boiler_Risk_Desc_Calc_Master
               WHERE  PK_QuotationID = @Id",
            new { Id = quotationId });

        var p = CalcParams(req, t, status);
        p.Add("PK_QuotationID", quotationId);
        p.Add("FK_QuoteId", quoteId);
        p.Add("Generate_Slip_Status", Trunc(slip ?? "No", 10));

        await cn.ExecuteAsync($"{Schema}.SP_Update_Boiler_Risk_Desc_Calc_Master", p,
            commandType: CommandType.StoredProcedure);
    }

    private static DynamicParameters CalcParams(SaveBoilerQuotationRequest req, BoilerPremiumSummaryDto t, bool status)
    {
        var p = new DynamicParameters();
        p.Add("Boiler_CDate", DateTime.Now);
        p.Add("Boiler_PolicyNo", Trunc(req.PreviousPolicyNo ?? "", 200));
        p.Add("Boiler_PrePolicyExpDate", ParseDate(req.PreviousPolicyExpiryDate) ?? BlankDate);
        p.Add("Boiler_InceptionDate", ParseDate(req.InceptionDate) ?? DateTime.Today);
        p.Add("Boiler_ExpDate", ParseDate(req.ExpiryDate) ?? DateTime.Today.AddYears(1).AddDays(-1));
        p.Add("FK_InsuranceCompID", req.InsuranceCompanyId);
        p.Add("Boiler_CoverAt", req.CoverAt ?? "");
        p.Add("Boiler_Description", req.BoilerDescription ?? "");
        p.Add("Boiler_Boiler_Premium", t.BoilerPremium);
        p.Add("Boiler_Surr_Premium", t.SurrPremium);
        p.Add("Boiler_TPL_Premium", t.TplPremium);
        p.Add("Boiler_Total", t.Total);
        p.Add("Boiler_Discount", t.DiscountPercent);
        p.Add("Boiler_Dis_Premium", t.DiscountAmount);
        p.Add("Boiler_AftrDis_Premium", t.AfterDiscount);
        p.Add("Boiler_STax", t.ServiceTaxRate);
        p.Add("Boiler_STax_Premium", t.ServiceTax);
        p.Add("Boiler_Payable_Premium", t.PayablePremium);
        p.Add("Boiler_Status", status);
        return p;
    }

    // ── Child rows (old UpdateData: delete SPs, then insert SPs — one transaction here) ──

    public async Task ReplaceCategoriesAsync(long quoteId, long quotationId, IReadOnlyList<BoilerCategoryRowDto> rows)
    {
        await using var cn = Open();
        await cn.OpenAsync();
        await using var tx = await cn.BeginTransactionAsync();

        await cn.ExecuteAsync($"{Schema}.SP_Delete_Boiler_Risk_Desc_Category_Master",
            new { FK_QuoteId = quoteId, FK_QuotationID = quotationId }, tx,
            commandType: CommandType.StoredProcedure);

        await cn.ExecuteAsync($"{Schema}.SP_Insert_Boiler_Risk_Desc_Category_Master",
            rows.Select(r => new
            {
                FK_QuoteID = quoteId,
                FK_QuotationID = quotationId,
                Boiler_Cat_Description = r.Description ?? "",
                Boiler_Cat_RegiNo = Trunc(r.RegNo ?? "", 200),
                Boiler_Cat_MfgYear = r.MfgYear,
                Boiler_Boiler_SumInsured = r.BoilerSumInsured,
                Boiler_Boiler_Rate = r.BoilerRate,
                Boiler_Boiler_Pre = r.BoilerPremium,
                Boiler_Surr_SumInsured = r.SurrSumInsured,
                Boiler_Surr_Rate = r.SurrRate,
                Boiler_Surr_Pre = r.SurrPremium,
            }), tx, commandType: CommandType.StoredProcedure);

        await tx.CommitAsync();
    }

    public async Task ReplaceAddonsAsync(long quoteId, long quotationId, IReadOnlyList<BoilerAddonSaveDto> addons)
    {
        await using var cn = Open();
        await cn.OpenAsync();
        await using var tx = await cn.BeginTransactionAsync();

        await cn.ExecuteAsync($"{Schema}.SP_Delete_Boiler_Risk_Addon_Calc_Master",
            new { FK_QuoteId = quoteId, FK_QuotationID = quotationId }, tx,
            commandType: CommandType.StoredProcedure);

        // Old ASPX: SP_Insert_Boiler_Risk_Addon_Calc_Master per checked add-on.
        await cn.ExecuteAsync($"{Schema}.SP_Insert_Boiler_Risk_Addon_Calc_Master",
            addons.Select(a => new
            {
                FK_QuoteID = quoteId,
                FK_QuotationID = quotationId,
                FK_AddonId = a.AddonId,
                Boiler_SumInsured = a.Amount,
                Boiler_AddonRate = a.Rate,
                Boiler_Premium_Amt = a.Premium,
            }), tx, commandType: CommandType.StoredProcedure);

        await tx.CommitAsync();
    }

    // ── Read ─────────────────────────────────────────────────────────────

    public async Task<BoilerQuotationDetailDto?> GetQuotationAsync(long quotationId)
    {
        await using var cn = Open();
        var dto = await cn.QueryFirstOrDefaultAsync<BoilerQuotationDetailDto>(
            $@"SELECT q.PK_QuotationID                     AS QuotationId,
                      q.FK_QuoteId                         AS QuoteId,
                      h.Boiler_InsuredName                 AS ClientName,
                      ISNULL(h.Boiler_Address, '')         AS ClientAddress,
                      ISNULL(h.Boiler_Mobile, '')          AS MobileNo,
                      ISNULL(h.Boiler_EmailID, '')         AS EmailId,
                      ISNULL(h.Boiler_ClientType, '')      AS ClientType,
                      ISNULL(h.Boiler_IntermediatryName,'') AS Intermediary,
                      ISNULL(h.FK_ClientID, 0)             AS ClientId,
                      ISNULL(h.FK_GroupID, 0)              AS GroupId,
                      ISNULL(h.FK_PlantID, 0)              AS PlantId,
                      ISNULL(h.ProductID, 0)               AS ProductId,
                      ISNULL(h.Entity_Name, '')            AS EntityName,
                      ISNULL(h.Entity_Code, '')            AS EntityCode,
                      ISNULL(h.QuoteNumber, '')            AS QuoteNumber,
                      ISNULL(h.OtherDetail, '')            AS OtherDetail,
                      ISNULL(q.Boiler_PolicyNo, '')        AS PreviousPolicyNo,
                      CASE WHEN q.Boiler_PrePolicyExpDate < '19000101' THEN NULL
                           ELSE q.Boiler_PrePolicyExpDate END AS PreviousPolicyExpiryDate,
                      q.Boiler_InceptionDate               AS InceptionDate,
                      q.Boiler_ExpDate                     AS ExpiryDate,
                      q.FK_InsuranceCompID                 AS InsuranceCompanyId,
                      ISNULL(q.Boiler_CoverAt, '')         AS CoverAt,
                      ISNULL(q.Boiler_Description, '')     AS BoilerDescription,
                      ISNULL(q.Generate_Slip_Status, '')   AS GenerateSlipStatus,
                      q.Boiler_Boiler_Premium              AS BoilerPremium,
                      q.Boiler_Surr_Premium                AS SurrPremium,
                      q.Boiler_TPL_Premium                 AS TplPremium,
                      q.Boiler_Total                       AS Total,
                      q.Boiler_Discount                    AS DiscountPercent,
                      q.Boiler_Dis_Premium                 AS DiscountAmount,
                      q.Boiler_AftrDis_Premium             AS AfterDiscount,
                      q.Boiler_STax                        AS ServiceTaxRate,
                      q.Boiler_STax_Premium                AS ServiceTax,
                      q.Boiler_Payable_Premium             AS PayablePremium
               FROM   {Schema}.Boiler_Risk_Desc_Calc_Master q
               JOIN   {Schema}.Boiler_Risk_Desc_Header_Master h ON h.PK_QuoteId = q.FK_QuoteId
               WHERE  q.PK_QuotationID = @QuotationId",
            new { QuotationId = quotationId });

        if (dto is null) return null;

        // Same rows as SP_Get_Boiler_Risk_Desc_Category_Detail_ByQouteID_QuotationID (old FillDetail).
        dto.Categories = (await cn.QueryAsync<BoilerCategoryRowDto>(
            $@"SELECT ROW_NUMBER() OVER (ORDER BY PK_CategoryID) AS [Index],
                      ISNULL(Boiler_Cat_Description, '') AS Description,
                      ISNULL(Boiler_Cat_RegiNo, '')      AS RegNo,
                      ISNULL(Boiler_Cat_MfgYear, 0)      AS MfgYear,
                      ISNULL(Boiler_Boiler_SumInsured, 0) AS BoilerSumInsured,
                      ISNULL(Boiler_Boiler_Rate, 0)      AS BoilerRate,
                      ISNULL(Boiler_Boiler_Pre, 0)       AS BoilerPremium,
                      ISNULL(Boiler_Surr_SumInsured, 0)  AS SurrSumInsured,
                      ISNULL(Boiler_Surr_Rate, 0)        AS SurrRate,
                      ISNULL(Boiler_Surr_Pre, 0)         AS SurrPremium
               FROM   {Schema}.Boiler_Risk_Desc_Category_Master
               WHERE  FK_QuoteID = @QuoteId AND FK_QuotationID = @QuotationId
               ORDER  BY PK_CategoryID",
            new { dto.QuoteId, QuotationId = quotationId })).ToList();

        // Same rows as SP_Get_Boiler_Risk_Addon_Detail_ByQouteID_QuotationID.
        dto.Addons = (await cn.QueryAsync<BoilerAddonSaveDto>(
            $@"SELECT FK_AddonId                    AS AddonId,
                      ISNULL(Boiler_SumInsured, 0)  AS Amount,
                      ISNULL(Boiler_AddonRate, 0)   AS Rate,
                      ISNULL(Boiler_Premium_Amt, 0) AS Premium
               FROM   {Schema}.Boiler_Risk_Addon_Calc_Master
               WHERE  FK_QuoteID = @QuoteId AND FK_QuotationID = @QuotationId",
            new { dto.QuoteId, QuotationId = quotationId })).ToList();

        dto.ClaimRecords = (await GetClaimRecordsAsync(quotationId)).ToList();
        return dto;
    }

    // ── Claims Details (same SP pattern as MBD / CPM) ─────────────────────

    /// <summary>SQL Server error 2812: stored procedure not found (Boiler_Migration.sql section 4 not run yet).</summary>
    private static bool IsMissingProcedure(SqlException ex) => ex.Number == 2812;

    public async Task ReplaceClaimRecordsAsync(long quoteId, long quotationId, IReadOnlyList<BoilerClaimRecordDto> records)
    {
        var rows = records.SelectMany(rec => (rec.Rows ?? [])
            // Skip empty year rows (all zeros and no remarks), same as MBD / CPM.
            .Where(r => r.PremBefGst != 0 || r.ClaimsPaid != 0 || r.Outstanding != 0 || !string.IsNullOrWhiteSpace(r.Remarks))
            .Select(r => new
            {
                QuotationId = quotationId,
                QuoteId = quoteId,
                Company_Name = rec.CompanyName ?? "",
                Year = r.Year ?? "",
                Line_of_Business = rec.LineOfBusiness ?? "",
                Premium_bef_GST = r.PremBefGst,
                Claim_Paid = r.ClaimsPaid,
                Claim_Outstanding = r.Outstanding,
                Incurred_Claims = r.Incurred,
                Claims_Ratio = r.PremBefGst > 0 ? Math.Round(r.Incurred / r.PremBefGst * 100, 2) : (decimal?)null,
                Remarks = r.Remarks ?? "",
            }))
            .ToList();

        await using var cn = Open();
        await cn.OpenAsync();
        await using var tx = await cn.BeginTransactionAsync();
        try
        {
            await cn.ExecuteAsync($"{Schema}.sp_Delete_Boiler_Claim_Experience",
                new { QuotationId = quotationId }, tx, commandType: CommandType.StoredProcedure);
            if (rows.Count > 0)
                await cn.ExecuteAsync($"{Schema}.sp_Insert_Boiler_Claim_Experience", rows, tx,
                    commandType: CommandType.StoredProcedure);
            await tx.CommitAsync();
        }
        catch (SqlException ex) when (IsMissingProcedure(ex))
        {
            await tx.RollbackAsync();
            // Nothing to store: the quotation itself still saves before the claims script is run.
            if (rows.Count == 0) return;
            throw new InvalidOperationException(
                "Claims Details could not be saved: run Database/Boiler/Boiler_Migration.sql first.", ex);
        }
    }

    public async Task<IReadOnlyList<BoilerClaimRecordDto>> GetClaimRecordsAsync(long quotationId)
    {
        await using var cn = Open();
        IEnumerable<dynamic> rows;
        try
        {
            rows = await cn.QueryAsync<dynamic>($"{Schema}.sp_Get_Boiler_Claim_Experience",
                new { QuotationId = quotationId }, commandType: CommandType.StoredProcedure);
        }
        catch (SqlException ex) when (IsMissingProcedure(ex))
        {
            return [];
        }

        return rows
            .GroupBy(r => new { Company = (string)(r.Company_Name ?? ""), Lob = (string)(r.Line_of_Business ?? "") })
            .Select(g => new BoilerClaimRecordDto
            {
                CompanyName = g.Key.Company,
                LineOfBusiness = g.Key.Lob,
                Rows = g.Select(r => new BoilerClaimRowDto
                {
                    Year = (string)(r.Year ?? ""),
                    PremBefGst = (decimal)r.Premium_bef_GST,
                    ClaimsPaid = (decimal)r.Claim_Paid,
                    Outstanding = (decimal)r.Claim_Outstanding,
                    Incurred = (decimal)r.Incurred_Claims,
                    ClaimsRatio = (decimal?)r.Claims_Ratio,
                    Remarks = (string)(r.Remarks ?? ""),
                }).OrderBy(r => r.Year).ToList(),
            })
            .ToList();
    }

    // ── Slip ─────────────────────────────────────────────────────────────

    public async Task MarkSlipGeneratedAsync(long quotationId)
    {
        await using var cn = Open();
        await cn.ExecuteAsync(
            $@"UPDATE {Schema}.Boiler_Risk_Desc_Calc_Master
               SET    Generate_Slip_Status = 'Yes'
               WHERE  PK_QuotationID = @QuotationId",
            new { QuotationId = quotationId });
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private static DateTime? ParseDate(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        string[] formats = ["yyyy-MM-dd", "dd/MM/yyyy", "yyyy-MM-ddTHH:mm:ss"];
        if (DateTime.TryParseExact(s, formats, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var d)) return d;
        return DateTime.TryParse(s, out var d2) ? d2 : null;
    }

    private static string Trunc(string s, int max) => s.Length <= max ? s : s[..max];
}
