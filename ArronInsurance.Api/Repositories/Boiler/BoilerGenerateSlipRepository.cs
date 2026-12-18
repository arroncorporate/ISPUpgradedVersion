using System.Data;
using ArronInsurance.Api.DTOs.Boiler;
using ArronInsurance.Api.Models.Common;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.Boiler;

/// <summary>Data access for Boiler Generate Slip (old Boiler/Print_Boiler_Risk_Calc_Master.aspx) — mirrors CPMGenerateSlipRepository.</summary>
public interface IBoilerGenerateSlipRepository
{
    Task<BoilerGenerateSlipDTO?> GetAsync(long quoteId, long quotationId, int productId, int locationId, CancellationToken ct);
    Task MarkGeneratedAsync(long quotationId, CancellationToken ct);
    Task<IReadOnlyList<EmailRecipientViewModel>> SearchEmailRecipientsAsync(string searchTerm, CancellationToken ct);
}

public sealed class BoilerGenerateSlipRepository : IBoilerGenerateSlipRepository
{
    private const string Schema = "[C358413_imguru]";
    private readonly IConfiguration _configuration;
    private readonly ILogger<BoilerGenerateSlipRepository> _logger;

    public BoilerGenerateSlipRepository(IConfiguration configuration, ILogger<BoilerGenerateSlipRepository> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    private SqlConnection Connection => new(
        _configuration.GetConnectionString("InsuranceDb")
        ?? _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("InsuranceDb or DefaultConnection connection string is required."));

    public async Task<BoilerGenerateSlipDTO?> GetAsync(
        long quoteId, long quotationId, int productId, int locationId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        // 1. Header + calc + insurer — same SP as the old print page (Fill Detail).
        object? headerRow = (await db.QueryAsync<dynamic>(new CommandDefinition(
            $"{Schema}.[SP_Get_Boiler_Risk_Desc_Detail_ByQouteID_QuotationID]",
            new { FK_QuoteID = quoteId, PK_QuotationID = quotationId },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct))).FirstOrDefault();
        if (headerRow is null) return null;
        var h = AsDictionary(headerRow);

        var insuredName = GetString(h, "Boiler_InsuredName").Trim();
        var model = new BoilerGenerateSlipDTO
        {
            QuoteId = quoteId,
            QuotationId = quotationId,
            ProductId = productId > 0 ? productId : GetInt(h, "ProductID"),
            InsuredName = insuredName,
            Address = GetString(h, "Boiler_Address").Trim(),
            OtherDetail = GetString(h, "OtherDetail").Trim(),
            InceptionDate = GetDate(h, "Boiler_InceptionDate"),
            ExpiryDate = GetDate(h, "Boiler_ExpDate"),
            PreviousPolicyNo = GetString(h, "Boiler_PolicyNo").Trim(),
            PreviousPolicyExpiryDate = ValidDate(GetDate(h, "Boiler_PrePolicyExpDate")),
            CoverAt = GetString(h, "Boiler_CoverAt").Trim(),
            BoilerDescription = GetString(h, "Boiler_Description").Trim(),
            InsuranceCompanyName = GetString(h, "Ins_companyName").Trim(),
            IntermediaryName = GetString(h, "Boiler_IntermediatryName").Trim(),
            Premium = new BoilerGenerateSlipPremiumDTO
            {
                BoilerPremium = GetDecimal(h, "Boiler_Boiler_Premium"),
                SurrPremium = GetDecimal(h, "Boiler_Surr_Premium"),
                TplPremium = GetDecimal(h, "Boiler_TPL_Premium"),
                TotalPremium = GetDecimal(h, "Boiler_Total"),
                DiscountPercent = GetDecimal(h, "Boiler_Discount"),
                DiscountAmount = GetDecimal(h, "Boiler_Dis_Premium"),
                AfterDiscountPremium = GetDecimal(h, "Boiler_AftrDis_Premium"),
                GstRate = GetDecimal(h, "Boiler_STax"),
                GstAmount = GetDecimal(h, "Boiler_STax_Premium"),
                PayablePremium = GetDecimal(h, "Boiler_Payable_Premium")
            }
        };

        // 2. New columns (QuoteNumber, Entity_Name) — not returned by the old SP.
        var extra = await db.QueryFirstOrDefaultAsync<(string? QuoteNumber, string? EntityName, int? LocationId)>(
            new CommandDefinition(
                $@"SELECT h.QuoteNumber, h.Entity_Name, h.FK_LocationID
                   FROM   {Schema}.Boiler_Risk_Desc_Header_Master h WITH (NOLOCK)
                   WHERE  h.PK_QuoteId = @quoteId",
                new { quoteId }, cancellationToken: ct));
        model.QuoteNumber = extra.QuoteNumber?.Trim() ?? "";
        model.EntityName = extra.EntityName?.Trim() ?? "";

        // 3. Old page: registered client (by location + name) overrides name / address and gives the GST No.
        //    (only when ProductID <> 0, as in Print_Boiler_Risk_Calc_Master.aspx.cs).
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
                    model.GstNo = GetString(c, "ClientGSTNo").Trim();
                }
            }
            catch (SqlException ex)
            {
                _logger.LogWarning(ex, "Boiler slip: client detail lookup failed for quotation {QuotationId}", quotationId);
            }
        }

        // 4. Category rows — same SP as the old print page (Fill Category).
        var cats = await db.QueryAsync<dynamic>(new CommandDefinition(
            $"{Schema}.[SP_Get_Boiler_Risk_Desc_Category_Detail_ByQouteID_QuotationID]",
            new { FK_QuoteID = quoteId, PK_QuotationID = quotationId },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct));
        int sr = 1;
        model.Categories = cats.Select(r => AsDictionary((object)r))
            .OrderBy(d => GetLong(d, "PK_CategoryID"))
            .Select(d => new BoilerGenerateSlipCategoryDTO
            {
                SrNo = sr++,
                Description = GetString(d, "Boiler_Cat_Description").Trim(),
                RegNo = GetString(d, "Boiler_Cat_RegiNo").Trim(),
                MfgYear = GetInt(d, "Boiler_Cat_MfgYear"),
                BoilerSumInsured = GetDecimal(d, "Boiler_Boiler_SumInsured"),
                BoilerRate = GetDecimal(d, "Boiler_Boiler_Rate"),
                BoilerPremium = GetDecimal(d, "Boiler_Boiler_Pre"),
                SurrSumInsured = GetDecimal(d, "Boiler_Surr_SumInsured"),
                SurrRate = GetDecimal(d, "Boiler_Surr_Rate"),
                SurrPremium = GetDecimal(d, "Boiler_Surr_Pre")
            }).ToList();

        // 5. Add-on covers — same SP as the old print page (gives the add-on names).
        var addons = await db.QueryAsync<dynamic>(new CommandDefinition(
            $"{Schema}.[SP_Get_Boiler_Risk_Addon_Detail_ByQouteID_QuotationID]",
            new { FK_QuoteID = quoteId, FK_QuotationID = quotationId },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct));
        model.Addons = addons.Select(r => AsDictionary((object)r)).Select(d => new BoilerGenerateSlipAddonDTO
        {
            AddonId = GetLong(d, "FK_AddonID"),
            Name = GetString(d, "Boiler_AddonName").Trim(),
            SumInsured = GetDecimal(d, "Boiler_SumInsured"),
            Rate = GetDecimal(d, "Boiler_AddonRate"),
            Premium = GetDecimal(d, "Boiler_Premium_Amt")
        }).ToList();

        // 6. Claims Details (same as MBD / CPM). Empty until Database/Boiler/Boiler_Migration.sql (section 4) has been run.
        IEnumerable<dynamic> claims;
        try
        {
            claims = await db.QueryAsync<dynamic>(new CommandDefinition(
                $"{Schema}.[sp_Get_Boiler_Claim_Experience]",
                new { QuotationId = quotationId },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));
        }
        catch (SqlException ex) when (ex.Number == 2812)   // stored procedure not found
        {
            claims = [];
        }
        model.Claims = claims.Select(r => AsDictionary((object)r)).Select(d => new BoilerGenerateSlipClaimDTO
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
            $@"UPDATE {Schema}.Boiler_Risk_Desc_Calc_Master
               SET    Generate_Slip_Status = 'Yes'
               WHERE  PK_QuotationID = @quotationId",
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

    private static DateTime? ValidDate(DateTime? d) => d.HasValue && d.Value.Year > 1900 ? d : null;

    /// <summary>
    /// Case-insensitive copy of a Dapper row. The old SPs use "SELECT *" over header + calc, so a name can
    /// appear twice (e.g. Boiler_Cdate / Boiler_CDate, FK_LocationID): the first column wins.
    /// </summary>
    private static IDictionary<string, object?> AsDictionary(object row)
    {
        var d = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in (IDictionary<string, object?>)row) d.TryAdd(kv.Key, kv.Value);
        return d;
    }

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
}
