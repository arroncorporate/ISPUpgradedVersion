using System.Data;
using ArronInsurance.Api.DTOs.MBD;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.MBD;

/// <summary>
/// All DB calls for the MBD (Machinery Breakdown) module.
/// Header / quotation SPs are the same ones the old MBD.aspx.cs used
/// (altered by Database/MBD/MBD_Migration.sql to accept Entity_Name / Entity_Code / QuoteNumber).
/// </summary>
public sealed class MbdRepository : IMbdRepository
{
    private const string Schema = "C358413_imguru";
    private readonly string _connectionString;

    public MbdRepository(IConfiguration configuration)
        => _connectionString =
            configuration.GetConnectionString("InsuranceDb")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("No DB connection string configured.");

    private SqlConnection Open() => new(_connectionString);

    /// <summary>Old ASPX getDatetime("") returned 01/01/1800 for blank dates (NOT NULL columns).</summary>
    private static readonly DateTime BlankDate = new(1800, 1, 1);

    // ── Section 3 Excel file (Database/MBD/MBD_DescriptionFile.sql) ──────
    // Dynamic SQL so that save / load keep working until the column has been added.

    public async Task<bool> SaveDescriptionFileAsync(long quotationId, string? path)
    {
        await using var cn = Open();
        return await cn.ExecuteScalarAsync<bool>(
            $@"IF COL_LENGTH('{Schema}.MBD_Quotation_master', 'mbd_DescriptionFile') IS NULL
                   SELECT CAST(0 AS BIT);
               ELSE
               BEGIN
                   EXEC sp_executesql
                        N'UPDATE {Schema}.MBD_Quotation_master SET mbd_DescriptionFile = @v WHERE mbd_QuotationId = @id',
                        N'@v NVARCHAR(500), @id BIGINT', @v = @Value, @id = @QuotationId;
                   SELECT CAST(1 AS BIT);
               END",
            new { QuotationId = quotationId, Value = path ?? "" });
    }

    private static async Task<string?> GetDescriptionFileAsync(SqlConnection cn, long quotationId)
        => await cn.ExecuteScalarAsync<string?>(
            $@"IF COL_LENGTH('{Schema}.MBD_Quotation_master', 'mbd_DescriptionFile') IS NOT NULL
                   EXEC sp_executesql
                        N'SELECT mbd_DescriptionFile FROM {Schema}.MBD_Quotation_master WHERE mbd_QuotationId = @id',
                        N'@id BIGINT', @id = @QuotationId;
               ELSE
                   SELECT CAST(NULL AS NVARCHAR(500));",
            new { QuotationId = quotationId });

    // ── Lookups ──────────────────────────────────────────────────────────

    /// <summary>
    /// All active descriptions. The old page looked them up one at a time with
    /// SP_Get_MBD_Desc_Master_BYDescription (same table / same Desc_Status = 1 filter).
    /// </summary>
    public async Task<IReadOnlyList<MbdDescriptionDto>> GetDescriptionsAsync()
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<MbdDescriptionDto>(
            $@"SELECT PK_DescriptionId AS Id,
                      Desc_Description AS Description,
                      Desc_RiskCode    AS RiskCode,
                      Desc_Rate        AS Rate
               FROM   {Schema}.MBD_Desc_Master (NOLOCK)
               WHERE  Desc_Status = 1
               ORDER  BY PK_DescriptionId");
        return rows.ToList();
    }

    /// <summary>Old ASPX fillAddons(): linqObj.SP_Get_MBD_Addon_master().</summary>
    public async Task<IReadOnlyList<MbdAddonDto>> GetAddonsAsync()
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<MbdAddonDto>(
            $"{Schema}.SP_Get_MBD_Addon_master",
            commandType: CommandType.StoredProcedure);
        return rows.ToList();
    }

    /// <summary>
    /// Old ASPX GetServiceTax(): SP_Get_ServiceTax_master filtered by ApplicableFrom_Date &lt;= inception,
    /// latest first. Same query the CPM module uses.
    /// </summary>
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

    // ── Quote header ─────────────────────────────────────────────────────

    /// <summary>Format: Year + EntitySegment(≤10) + "MBD" + 4-digit random, e.g. 2026ADANIMBD4821.</summary>
    public async Task<string> GenerateUniqueQuoteNumberAsync(string entityName, string entityCode)
    {
        await using var cn = Open();
        await cn.OpenAsync();
        var prefix = await Common.QuoteNumberFormat.PrefixAsync(cn, entityName, entityCode, "MBD");

        for (int attempt = 0; attempt < 10_000; attempt++)
        {
            var rnd = System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 10_000);
            var quoteNumber = $"{prefix}{rnd:D4}";

            var exists = await cn.ExecuteScalarAsync<int?>(
                $@"SELECT TOP 1 1
                   FROM   {Schema}.MBD_QuotationHeader_Master WITH (UPDLOCK, HOLDLOCK)
                   WHERE  QuoteNumber = @QuoteNumber",
                new { QuoteNumber = quoteNumber });

            if (exists is null) return quoteNumber;
        }

        throw new InvalidOperationException("Unable to generate a unique MBD quote number.");
    }

    public async Task<long> InsertQuoteHeaderAsync(SaveMbdQuotationRequest req, int locationId, long loginId)
    {
        var p = HeaderParams(req, loginId);
        p.Add("mbd_Cdate", DateTime.Now);
        p.Add("FK_LocationID", locationId);
        p.Add("QuoteNumber", req.QuoteNumber);
        p.Add("ReturnValue", dbType: DbType.Int32, direction: ParameterDirection.ReturnValue);

        await using var cn = Open();
        await cn.ExecuteAsync($"{Schema}.sp_insert_MBD_QuotationHeader_Master", p,
            commandType: CommandType.StoredProcedure);

        // The SP ends with RETURN SCOPE_IDENTITY() (no result set).
        return p.Get<int>("ReturnValue");
    }

    public async Task UpdateQuoteHeaderAsync(long quoteId, SaveMbdQuotationRequest req, long loginId)
    {
        var p = HeaderParams(req, loginId);
        p.Add("descId", quoteId);

        await using var cn = Open();
        await cn.ExecuteAsync($"{Schema}.sp_update_MBD_QuotationHeader_Master", p,
            commandType: CommandType.StoredProcedure);
    }

    private static DynamicParameters HeaderParams(SaveMbdQuotationRequest req, long loginId)
    {
        var p = new DynamicParameters();
        p.Add("mbd_InsuredName", Trunc(req.ClientName, 200));
        p.Add("mbd_Dob", DateTime.Now);                         // NOT NULL; DOB is not captured in the CPM client flow
        p.Add("mbd_Address", req.ClientAddress ?? "");
        p.Add("mbd_clientGroup", Trunc(req.ClientType ?? "Individual", 50));
        p.Add("mbd_IntermediatryName", Trunc(req.Intermediary ?? "", 200));
        p.Add("mbd_Location", req.EntityName ?? "");            // old ASPX stored the plant name here
        p.Add("mbd_InsurerBusiness", "");
        p.Add("mbd_ModifiedDate", DateTime.Now);
        p.Add("fk_LoginId", loginId);
        p.Add("mbd_Status", true);
        p.Add("mbd_Mobile", Trunc(req.MobileNo ?? "", 50));
        p.Add("mbd_EmailID", Trunc(req.EmailId ?? "", 100));
        p.Add("FK_ClientID", req.ClientId);
        p.Add("FK_GroupID", req.GroupId);
        p.Add("FK_PlantID", req.PlantId);
        p.Add("ProductID", req.ProductId == 0 ? 10 : req.ProductId);
        p.Add("OtherDetail", "");                               // field removed from the UI
        p.Add("Entity_Name", Trunc(req.EntityName ?? "", 500));
        p.Add("Entity_Code", Trunc(req.EntityCode ?? "", 500));
        return p;
    }

    // ── Quotation master ─────────────────────────────────────────────────

    public async Task<long> InsertQuotationAsync(long quoteId, SaveMbdQuotationRequest req, MbdPremiumSummaryDto t, int locationId)
    {
        var p = QuotationParams(req, t);
        p.Add("FK_QuoteId", quoteId);
        p.Add("mbd_Cdate", DateTime.Now);
        p.Add("Renew_Status", false);
        p.Add("Renew_Date", BlankDate);
        p.Add("FK_LocationID", locationId);
        p.Add("MBD_LocationFile", NullIfEmpty(req.AnnexurePath));
        p.Add("ReturnValue", dbType: DbType.Int32, direction: ParameterDirection.ReturnValue);

        await using var cn = Open();
        await cn.ExecuteAsync($"{Schema}.sp_insert_MBD_Quotation_master", p,
            commandType: CommandType.StoredProcedure);
        return p.Get<int>("ReturnValue");
    }

    public async Task UpdateQuotationAsync(long quotationId, long quoteId, SaveMbdQuotationRequest req, MbdPremiumSummaryDto t)
    {
        await using var cn = Open();

        // Keep values the page does not edit (slip status, location file) as stored.
        var current = await cn.QueryFirstOrDefaultAsync<(string? Slip, string? File)>(
            $@"SELECT Generate_Slip_Status, MBD_LocationFile
               FROM   {Schema}.MBD_Quotation_master
               WHERE  mbd_QuotationId = @Id",
            new { Id = quotationId });

        var p = QuotationParams(req, t);
        p.Add("quotetaionId", quotationId);
        p.Add("FK_QuoteId", quoteId);
        p.Add("Generate_Slip_Status", current.Slip ?? "No");
        // A newly uploaded expiry policy replaces the stored one; otherwise keep it.
        p.Add("MBD_LocationFile", NullIfEmpty(req.AnnexurePath) ?? current.File);

        await cn.ExecuteAsync($"{Schema}.sp_update_MBD_Quotation_master", p,
            commandType: CommandType.StoredProcedure);
    }

    private static DynamicParameters QuotationParams(SaveMbdQuotationRequest req, MbdPremiumSummaryDto t)
    {
        var p = new DynamicParameters();
        p.Add("mbd_InceptionDate", ParseDate(req.InceptionDate) ?? DateTime.Today);
        p.Add("mbd_ExpiryDate", ParseDate(req.ExpiryDate) ?? DateTime.Today.AddYears(1).AddDays(-1));
        p.Add("mbd_PreviousPolicyNo", "");                      // field removed from the UI
        p.Add("mbd_ExpiringYearPolicyNo", req.ExpiringYearPolicyNo ?? "");
        p.Add("mbd_PreviousPolicyExpiryDate", ParseDate(req.PreviousPolicyExpiryDate) ?? BlankDate);
        p.Add("mbd_LocationCover", req.LocationCover ?? "");
        p.Add("mbd_PolicyType", req.PolicyType ?? "");
        p.Add("mbd_ShortPeriodInsurance", req.ShortPeriodInsurance);
        p.Add("mbd_InsuranceCompany", req.InsuranceCompanyId);
        p.Add("mbd_TotalPremium", t.TotalPremium);
        p.Add("mbd_Discount", t.DiscountPercent);
        p.Add("mbd_DiscountAmount", t.DiscountAmount);
        p.Add("mbd_AfterDiscount_premium", t.NetPremium);
        p.Add("mbd_ServiceTax_rate", t.ServiceTaxRate);
        p.Add("mbd_ServiceTax_Amount", t.ServiceTax);
        p.Add("mbd_PayablePremium", t.PayablePremium);
        p.Add("mbd_Status", true);
        p.Add("mbd_Excess", Trunc(req.Excess ?? "", 200));
        p.Add("mbd_Hypothecation", Trunc(string.Join(",", req.Hypothecation ?? []), 500));
        p.Add("mbd_Coverage", req.Coverage ?? "");
        p.Add("mbd_OtherTerms", req.OtherTerms ?? "");
        return p;
    }

    // ── Child rows (delete + insert in one transaction) ───────────────────

    public async Task ReplaceRiskRowsAsync(long quoteId, long quotationId, IReadOnlyList<MbdRiskRowDto> rows)
    {
        await using var cn = Open();
        await cn.OpenAsync();
        await using var tx = await cn.BeginTransactionAsync();

        await cn.ExecuteAsync(
            $"DELETE FROM {Schema}.MBD_Quotation_RiskRows WHERE FK_QuotationId = @QuotationId",
            new { QuotationId = quotationId }, tx);

        await cn.ExecuteAsync(
            $@"INSERT INTO {Schema}.MBD_Quotation_RiskRows
                   (FK_QuoteID, FK_QuotationId, SrNo, FK_DescriptionId, Description,
                    Details, SumInsured, RiskCode, Rate, Premium)
               VALUES
                   (@QuoteId, @QuotationId, @SrNo, @DescriptionId, @Description,
                    @Details, @SumInsured, @RiskCode, @Rate, @Premium)",
            rows.Select(r => new
            {
                QuoteId = quoteId,
                QuotationId = quotationId,
                r.SrNo,
                r.DescriptionId,
                r.Description,
                r.Details,
                r.SumInsured,
                r.RiskCode,
                r.Rate,
                r.Premium,
            }), tx);

        await tx.CommitAsync();
    }

    public async Task ReplaceAddonsAsync(long quoteId, long quotationId, IReadOnlyList<MbdAddonSaveDto> addons)
    {
        await using var cn = Open();
        await cn.OpenAsync();
        await using var tx = await cn.BeginTransactionAsync();

        // Same table the old MBD.aspx used (old updateData() deleted then re-inserted).
        await cn.ExecuteAsync(
            $"DELETE FROM {Schema}.MBD_Quotation_Addon_Master WHERE FK_QuotationID = @QuotationId",
            new { QuotationId = quotationId }, tx);

        // Old ASPX: SP_Insert_MBD_Quotation_Addon_Master per checked add-on.
        await cn.ExecuteAsync(
            $"{Schema}.SP_Insert_MBD_Quotation_Addon_Master",
            addons.Select(a => new
            {
                FK_QuoteID = quoteId,
                FK_QuotationID = quotationId,
                FK_AddonId = a.AddonId,
                MBD_SumInsured = a.Amount,
                MBD_AddonRate = a.Rate,
                MBD_Premium_Amt = a.Premium,
            }), tx, commandType: CommandType.StoredProcedure);

        await tx.CommitAsync();
    }

    // ── Read ─────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<MbdQuoteHeaderDto>> GetQuotesAsync(int locationId)
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<MbdQuoteHeaderDto>(
            $@"SELECT h.mbd_QuoteId                 AS QuoteId,
                      q.mbd_QuotationId             AS QuotationId,
                      ISNULL(h.QuoteNumber, '')     AS QuoteNumber,
                      h.mbd_InsuredName             AS InsuredName,
                      ISNULL(h.Entity_Name, '')     AS EntityName,
                      h.mbd_Cdate                   AS CreatedDate,
                      q.mbd_InceptionDate           AS InceptionDate,
                      q.mbd_PayablePremium          AS PayablePremium
               FROM   {Schema}.MBD_QuotationHeader_Master h
               JOIN   {Schema}.MBD_Quotation_master q ON q.FK_QuoteId = h.mbd_QuoteId
               WHERE  h.FK_LocationID = @LocationId
               ORDER  BY q.mbd_QuotationId DESC",
            new { LocationId = locationId });
        return rows.ToList();
    }

    public async Task<MbdQuotationDetailDto?> GetQuotationAsync(long quotationId)
    {
        await using var cn = Open();
        var dto = await cn.QueryFirstOrDefaultAsync<MbdQuotationDetailDto>(
            $@"SELECT q.mbd_QuotationId                 AS QuotationId,
                      q.FK_QuoteId                      AS QuoteId,
                      h.mbd_InsuredName                 AS ClientName,
                      h.mbd_Address                     AS ClientAddress,
                      ISNULL(h.mbd_Mobile, '')          AS MobileNo,
                      ISNULL(h.mbd_EmailID, '')         AS EmailId,
                      h.mbd_clientGroup                 AS ClientType,
                      h.mbd_IntermediatryName           AS Intermediary,
                      ISNULL(h.FK_ClientID, 0)          AS ClientId,
                      ISNULL(h.FK_GroupID, 0)           AS GroupId,
                      ISNULL(h.FK_PlantID, 0)           AS PlantId,
                      ISNULL(h.ProductID, 0)            AS ProductId,
                      ISNULL(h.Entity_Name, '')         AS EntityName,
                      ISNULL(h.Entity_Code, '')         AS EntityCode,
                      ISNULL(h.QuoteNumber, '')         AS QuoteNumber,
                      q.mbd_InceptionDate               AS InceptionDate,
                      q.mbd_ExpiryDate                  AS ExpiryDate,
                      CASE WHEN q.mbd_PreviousPolicyExpiryDate < '19000101' THEN NULL
                           ELSE q.mbd_PreviousPolicyExpiryDate END AS PreviousPolicyExpiryDate,
                      q.mbd_ExpiringYearPolicyNo        AS ExpiringYearPolicyNo,
                      q.mbd_LocationCover               AS LocationCover,
                      q.mbd_PolicyType                  AS PolicyType,
                      q.mbd_ShortPeriodInsurance        AS ShortPeriodInsurance,
                      q.mbd_InsuranceCompany            AS InsuranceCompanyId,
                      ISNULL(q.mbd_Excess, '')          AS Excess,
                      q.mbd_Hypothecation               AS _HypothecationRaw,
                      ISNULL(q.Generate_Slip_Status,'') AS GenerateSlipStatus,
                      ISNULL(q.mbd_Coverage, '')        AS Coverage,
                      ISNULL(q.mbd_OtherTerms, '')      AS OtherTerms,
                      q.MBD_LocationFile                AS AnnexurePath,
                      q.mbd_TotalPremium                AS TotalPremium,
                      q.mbd_Discount                    AS DiscountPercent,
                      q.mbd_DiscountAmount              AS DiscountAmount,
                      q.mbd_AfterDiscount_premium       AS NetPremium,
                      q.mbd_ServiceTax_rate             AS ServiceTaxRate,
                      q.mbd_ServiceTax_Amount           AS ServiceTax,
                      q.mbd_PayablePremium              AS PayablePremium
               FROM   {Schema}.MBD_Quotation_master q
               JOIN   {Schema}.MBD_QuotationHeader_Master h ON h.mbd_QuoteId = q.FK_QuoteId
               WHERE  q.mbd_QuotationId = @QuotationId",
            new { QuotationId = quotationId });

        if (dto is null) return null;

        dto.DescriptionFilePath = await GetDescriptionFileAsync(cn, quotationId);
        if (!string.IsNullOrWhiteSpace(dto.DescriptionFilePath))
        {
            var file = Path.GetFileName(dto.DescriptionFilePath);
            var at = file.IndexOf("__", StringComparison.Ordinal);
            dto.DescriptionFileName = at >= 0 ? file[(at + 2)..] : file;
        }
        dto.Hypothecation = (dto._HypothecationRaw ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        dto.RiskRows = (await cn.QueryAsync<MbdRiskRowDto>(
            $@"SELECT SrNo, FK_DescriptionId AS DescriptionId, Description,
                      ISNULL(Details, '')  AS Details, SumInsured,
                      ISNULL(RiskCode, '') AS RiskCode, Rate, Premium
               FROM   {Schema}.MBD_Quotation_RiskRows
               WHERE  FK_QuotationId = @QuotationId
               ORDER  BY SrNo",
            new { QuotationId = quotationId })).ToList();

        dto.Addons = (await cn.QueryAsync<MbdAddonSaveDto>(
            $@"SELECT FK_AddonId      AS AddonId,
                      MBD_SumInsured  AS Amount,
                      MBD_AddonRate   AS Rate,
                      MBD_Premium_Amt AS Premium
               FROM   {Schema}.MBD_Quotation_Addon_Master
               WHERE  FK_QuotationID = @QuotationId",
            new { QuotationId = quotationId })).ToList();

        dto.ClaimRecords = (await GetClaimRecordsAsync(quotationId)).ToList();

        // Stored as /Uploads/MBD/ExpiryPolicy/{yyyyMMddHHmmss}_{guid}__{original name}
        if (!string.IsNullOrWhiteSpace(dto.AnnexurePath))
        {
            var stored = Path.GetFileName(dto.AnnexurePath);
            var sep = stored.IndexOf("__", StringComparison.Ordinal);
            dto.AnnexureFileName = sep >= 0 ? stored[(sep + 2)..] : stored;
        }

        return dto;
    }

    // ── Claim experience (same SP pattern as CPM) ─────────────────────────

    public async Task ReplaceClaimRecordsAsync(long quoteId, long quotationId, IReadOnlyList<MbdClaimRecordDto> records)
    {
        await using var cn = Open();
        await cn.OpenAsync();
        await using var tx = await cn.BeginTransactionAsync();

        await cn.ExecuteAsync($"{Schema}.sp_Delete_MBD_Claim_Experience",
            new { QuotationId = quotationId }, tx, commandType: CommandType.StoredProcedure);

        var rows = records.SelectMany(rec => (rec.Rows ?? [])
            // Skip empty year rows (all zeros and no remarks), same as CPM.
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
            }));

        await cn.ExecuteAsync($"{Schema}.sp_Insert_MBD_Claim_Experience", rows, tx,
            commandType: CommandType.StoredProcedure);

        await tx.CommitAsync();
    }

    public async Task<IReadOnlyList<MbdClaimRecordDto>> GetClaimRecordsAsync(long quotationId)
    {
        await using var cn = Open();
        var rows = await cn.QueryAsync<dynamic>($"{Schema}.sp_Get_MBD_Claim_Experience",
            new { QuotationId = quotationId }, commandType: CommandType.StoredProcedure);

        return rows
            .GroupBy(r => new { Company = (string)(r.Company_Name ?? ""), Lob = (string)(r.Line_of_Business ?? "") })
            .Select(g => new MbdClaimRecordDto
            {
                CompanyName = g.Key.Company,
                LineOfBusiness = g.Key.Lob,
                Rows = g.Select(r => new MbdClaimRowDto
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
            $@"UPDATE {Schema}.MBD_Quotation_master
               SET    Generate_Slip_Status = 'Yes'
               WHERE  mbd_QuotationId = @QuotationId",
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

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
