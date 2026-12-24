using System.Data;
using ArronInsurance.Api.DTOs.MBD;
using ArronInsurance.Api.Models.Common;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.MBD;

/// <summary>Data access for MBD Generate Slip (old MBD/MBD_print_policy.aspx) — mirrors CPMGenerateSlipRepository.</summary>
public interface IMbdGenerateSlipRepository
{
    Task<MbdGenerateSlipDTO?> GetAsync(long quoteId, long quotationId, int productId, int locationId, CancellationToken ct);
    Task MarkGeneratedAsync(long quotationId, CancellationToken ct);
    Task<IReadOnlyList<EmailRecipientViewModel>> SearchEmailRecipientsAsync(string searchTerm, CancellationToken ct);
}

public sealed class MbdGenerateSlipRepository : IMbdGenerateSlipRepository
{
    private const string Schema = "[C358413_imguru]";
    private readonly IConfiguration _configuration;
    private readonly ILogger<MbdGenerateSlipRepository> _logger;

    public MbdGenerateSlipRepository(IConfiguration configuration, ILogger<MbdGenerateSlipRepository> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    private SqlConnection Connection => new(
        _configuration.GetConnectionString("InsuranceDb")
        ?? _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("InsuranceDb or DefaultConnection connection string is required."));

    public async Task<MbdGenerateSlipDTO?> GetAsync(
        long quoteId, long quotationId, int productId, int locationId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        // 1. Header + quotation + insurer — same SP as the old print page.
        object? headerRow = (await db.QueryAsync<dynamic>(new CommandDefinition(
            $"{Schema}.[sp_get_MBD_Quotation_forPrint]",
            new { quoteId, quotationId },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct))).FirstOrDefault();
        if (headerRow is null) return null;
        var h = AsDictionary(headerRow);

        var insuredName = GetString(h, "mbd_InsuredName").Trim();
        var model = new MbdGenerateSlipDTO
        {
            QuoteId = quoteId,
            QuotationId = quotationId,
            ProductId = productId > 0 ? productId : GetInt(h, "ProductID"),
            InsuredName = insuredName.ToUpperInvariant(),
            Address = GetString(h, "mbd_Address").Trim(),
            OtherDetail = GetString(h, "OtherDetail").Trim(),
            InceptionDate = GetDate(h, "mbd_InceptionDate"),
            ExpiryDate = GetDate(h, "mbd_ExpiryDate"),
            ExpiringYearPolicyNo = GetString(h, "mbd_ExpiringYearPolicyNo").Trim(),
            PreviousPolicyExpiryDate = ValidDate(GetDate(h, "mbd_PreviousPolicyExpiryDate")),
            LocationCover = GetString(h, "mbd_LocationCover").Trim(),
            PolicyType = GetString(h, "mbd_PolicyType").Trim(),
            InsuranceCompanyName = GetString(h, "Ins_companyName").Trim(),
            IntermediaryName = GetString(h, "mbd_IntermediatryName").Trim(),
            ShortPeriodInsurance = GetInt(h, "mbd_ShortPeriodInsurance"),
            Hypothecation = SplitList(GetString(h, "mbd_Hypothecation"), ','),
            Excess = GetString(h, "mbd_Excess").Trim(),
            AnnexurePath = GetString(h, "MBD_LocationFile").Trim(),
            Premium = new MbdGenerateSlipPremiumDTO
            {
                TotalPremium = GetDecimal(h, "mbd_TotalPremium"),
                DiscountPercent = GetDecimal(h, "mbd_Discount"),
                DiscountAmount = GetDecimal(h, "mbd_DiscountAmount"),
                AfterDiscountPremium = GetDecimal(h, "mbd_AfterDiscount_premium"),
                GstRate = GetDecimal(h, "mbd_ServiceTax_rate"),
                GstAmount = GetDecimal(h, "mbd_ServiceTax_Amount"),
                PayablePremium = GetDecimal(h, "mbd_PayablePremium")
            }
        };
        if (string.IsNullOrWhiteSpace(model.PolicyType)) model.PolicyType = "Machinery Breakdown";

        // Annexure file name: stored as {stamp}_{guid}__{original name}.
        if (!string.IsNullOrWhiteSpace(model.AnnexurePath))
        {
            var stored = Path.GetFileName(model.AnnexurePath);
            var sep = stored.IndexOf("__", StringComparison.Ordinal);
            model.AnnexureFileName = sep >= 0 ? stored[(sep + 2)..] : stored;
        }

        // 2. New columns (QuoteNumber, Entity_Name, coverage, other terms) — not returned by the old SP.
        var extra = await db.QueryFirstOrDefaultAsync<(string? QuoteNumber, string? EntityName, string? Coverage, string? OtherTerms, int? LocationId, long? InsuranceCompanyId)>(
            new CommandDefinition(
                $@"SELECT h.QuoteNumber, h.Entity_Name, q.mbd_Coverage, q.mbd_OtherTerms, h.FK_LocationID,
                          CAST(q.mbd_InsuranceCompany AS BIGINT)
                   FROM   {Schema}.MBD_Quotation_master q WITH (NOLOCK)
                   JOIN   {Schema}.MBD_QuotationHeader_Master h WITH (NOLOCK) ON h.mbd_QuoteId = q.FK_QuoteId
                   WHERE  q.mbd_QuotationId = @quotationId",
                new { quotationId }, cancellationToken: ct));
        model.QuoteNumber = extra.QuoteNumber?.Trim() ?? "";
        model.EntityName = extra.EntityName?.Trim() ?? "";
        model.Coverage = extra.Coverage?.Trim() ?? "";
        model.OtherTerms = extra.OtherTerms?.Trim() ?? "";

        // Uploaded Excel file (column added by Database/MBD/MBD_DescriptionFile.sql).
        var descriptionFile = await db.ExecuteScalarAsync<string?>(new CommandDefinition(
            $@"IF COL_LENGTH('{Schema}.MBD_Quotation_master', 'mbd_DescriptionFile') IS NOT NULL
                   EXEC sp_executesql
                        N'SELECT mbd_DescriptionFile FROM {Schema}.MBD_Quotation_master WHERE mbd_QuotationId = @id',
                        N'@id BIGINT', @id = @quotationId",
            new { quotationId }, cancellationToken: ct));
        if (!string.IsNullOrWhiteSpace(descriptionFile))
        {
            model.DescriptionFilePath = descriptionFile.Trim();
            // Stored as {stamp}_{guid}__{original name}.
            var stored = Path.GetFileName(model.DescriptionFilePath);
            var at = stored.IndexOf("__", StringComparison.Ordinal);
            model.DescriptionFileName = at >= 0 ? stored[(at + 2)..] : stored;
        }

        // Full insurance company name (the print SP returns the short name, e.g. "BAJAJ GI").
        // Same list as the premium calculator / CPM company dropdown.
        if (extra.InsuranceCompanyId is > 0)
        {
            try
            {
                var companies = await db.QueryAsync<CompanyRaw>(new CommandDefinition(
                    $"{Schema}.SP_Get_Insurance_Company_New",
                    commandType: CommandType.StoredProcedure, cancellationToken: ct));
                var full = companies.FirstOrDefault(c => c.PK_CompanyID == extra.InsuranceCompanyId)?.CompanyName?.Trim();
                if (!string.IsNullOrEmpty(full)) model.InsuranceCompanyName = full;
            }
            catch (SqlException ex)
            {
                _logger.LogWarning(ex, "MBD slip: full insurance company name lookup failed for quotation {QuotationId}", quotationId);
            }
        }

        // 3. Old page: registered client (by location + name) overrides name / address.
        if (GetInt(h, "ProductID") != 0 && insuredName.Length > 0)
        {
            int loc = locationId > 0 ? locationId : extra.LocationId ?? GetInt(h, "FK_LocationID");
            try
            {
                object? client = (await db.QueryAsync<dynamic>(new CommandDefinition(
                    $"{Schema}.[SP_Get_Premium_Registration_Master_ClientDetail_ByLocation]",
                    new { LocationID = loc, ClientName = insuredName },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: ct))).FirstOrDefault();
                if (client is not null)
                {
                    var c = AsDictionary(client);
                    var name = GetString(c, "ClientName").Trim();
                    if (name.Length > 0) model.InsuredName = name;
                    var addr = GetString(c, "ClientAddress").Trim();
                    if (addr.Length > 0) model.Address = addr;
                }
            }
            catch (SqlException ex)
            {
                _logger.LogWarning(ex, "MBD slip: client detail lookup failed for quotation {QuotationId}", quotationId);
            }
        }

        // 4. Category rows — MBD_Quotation_RiskRows (new page), or the old description table.
        model.RiskRows = (await db.QueryAsync<MbdGenerateSlipRiskRowDTO>(new CommandDefinition(
            $@"SELECT CONVERT(nvarchar(20), SrNo) AS SrNo, ISNULL(Description,'') AS Description,
                      ISNULL(Details,'') AS Details, ISNULL(SumInsured,0) AS SumInsured,
                      ISNULL(RiskCode,'') AS RiskCode, ISNULL(Rate,0) AS Rate, ISNULL(Premium,0) AS Premium
               FROM   {Schema}.MBD_Quotation_RiskRows WITH (NOLOCK)
               WHERE  FK_QuotationId = @quotationId
               ORDER  BY SrNo, PK_RiskRowId",
            new { quotationId }, cancellationToken: ct))).ToList();

        if (model.RiskRows.Count == 0)
        {
            var legacy = await db.QueryAsync<dynamic>(new CommandDefinition(
                $"{Schema}.[sp_get_MBD_Quotation_DescriptionDetail_BYQuotationID]",
                new { MBD_QuotationID = quotationId },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));
            model.RiskRows = legacy.Select(r => AsDictionary((object)r)).Select(d => new MbdGenerateSlipRiskRowDTO
            {
                SrNo = GetString(d, "mbd_srNo").Trim(),
                Description = GetString(d, "mbd_Description").Trim(),
                Details = GetString(d, "mbd_details").Trim(),
                SumInsured = GetDecimal(d, "mbd_Value"),
                Rate = GetDecimal(d, "mbd_Rate"),
                Premium = GetDecimal(d, "mbd_Premium")
            }).ToList();
        }

        // 5. Add-on covers — same SP as the old print page (gives the add-on names).
        var addons = await db.QueryAsync<dynamic>(new CommandDefinition(
            $"{Schema}.[sp_get_MBD_Quotation_AddonDetail_BYQuoteID_QuotationID]",
            new { FK_QuoteID = quoteId, FK_QuotationID = quotationId },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct));
        model.Addons = addons.Select(r => AsDictionary((object)r)).Select(d => new MbdGenerateSlipAddonDTO
        {
            AddonId = GetLong(d, "FK_AddonID"),
            Name = GetString(d, "MBD_AddonName").Trim(),
            SumInsured = GetDecimal(d, "MBD_SumInsured"),
            Rate = GetDecimal(d, "MBD_AddonRate"),
            Premium = GetDecimal(d, "MBD_Premium_Amt")
        }).ToList();

        // 6. Claim experience.
        var claims = await db.QueryAsync<dynamic>(new CommandDefinition(
            $"{Schema}.[sp_Get_MBD_Claim_Experience]",
            new { QuotationId = quotationId },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct));
        model.Claims = claims.Select(r => AsDictionary((object)r)).Select(d => new MbdGenerateSlipClaimDTO
        {
            CompanyName = GetString(d, "Company_Name").Trim(),
            LineOfBusiness = GetString(d, "Line_of_Business").Trim(),
            Year = GetString(d, "Year").Trim(),
            Premium = GetDecimal(d, "Premium_bef_GST"),
            ClaimPaid = GetDecimal(d, "Claim_Paid"),
            ClaimOutstanding = GetDecimal(d, "Claim_Outstanding"),
            IncurredClaims = GetDecimal(d, "Incurred_Claims"),
            ClaimRatio = GetDecimal(d, "Claims_Ratio"),
            Remarks = GetString(d, "Remarks").Trim()
        }).ToList();

        return model;
    }

    public async Task MarkGeneratedAsync(long quotationId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.ExecuteAsync(new CommandDefinition(
            $@"UPDATE {Schema}.MBD_Quotation_master
               SET    Generate_Slip_Status = 'Yes'
               WHERE  mbd_QuotationId = @quotationId",
            new { quotationId }, cancellationToken: ct));
    }

    /// <summary>Mail recipient autocomplete — same SP as Engineering / CPM.</summary>
    public async Task<IReadOnlyList<EmailRecipientViewModel>> SearchEmailRecipientsAsync(string searchTerm, CancellationToken ct)
    {
        searchTerm = (searchTerm ?? string.Empty).Trim();
        if (searchTerm.Length < 2) return Array.Empty<EmailRecipientViewModel>();

        await using var db = Connection;
        var rows = await db.QueryAsync<dynamic>(new CommandDefinition(
            "[dbo].SP_Search_EmailMaster",
            new { SearchTerm = searchTerm },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct));

        var result = new List<EmailRecipientViewModel>();
        foreach (object row in rows)
        {
            var d = AsDictionary(row);
            var email = GetString(d, "EmailAddress");
            if (string.IsNullOrWhiteSpace(email)) continue;
            result.Add(new EmailRecipientViewModel(email, GetString(d, "GroupName"), GetString(d, "DisplayName")));
        }
        return result;
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private static List<string> SplitList(string value, char separator) =>
        (value ?? "").Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static DateTime? ValidDate(DateTime? d) => d.HasValue && d.Value.Year > 1900 ? d : null;

    private static IDictionary<string, object?> AsDictionary(object row) => (IDictionary<string, object?>)row;

    private static string GetString(IDictionary<string, object?> row, string key)
        => row.TryGetValue(key, out var v) && v is not null && v != DBNull.Value ? Convert.ToString(v) ?? "" : "";

    private static decimal GetDecimal(IDictionary<string, object?> row, string key)
        => row.TryGetValue(key, out var v) && v is not null && v != DBNull.Value
           && decimal.TryParse(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture),
                System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0m;

    private static int GetInt(IDictionary<string, object?> row, string key)
        => row.TryGetValue(key, out var v) && v is not null && v != DBNull.Value && int.TryParse(Convert.ToString(v), out var i) ? i : 0;

    private static long GetLong(IDictionary<string, object?> row, string key)
        => row.TryGetValue(key, out var v) && v is not null && v != DBNull.Value && long.TryParse(Convert.ToString(v), out var i) ? i : 0;

    private static DateTime? GetDate(IDictionary<string, object?> row, string key)
    {
        if (!row.TryGetValue(key, out var v) || v is null || v == DBNull.Value) return null;
        if (v is DateTime dt) return dt;
        return DateTime.TryParse(Convert.ToString(v), out var d) ? d : null;
    }

    private sealed class CompanyRaw
    {
        public long PK_CompanyID { get; set; }   // column name returned by SP_Get_Insurance_Company_New
        public string? CompanyName { get; set; }
    }
}
