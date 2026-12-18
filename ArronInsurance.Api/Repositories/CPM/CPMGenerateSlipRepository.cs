using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ArronInsurance.Api.DTOs.CPM;
using ArronInsurance.Api.Models.Common;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace ArronInsurance.Api.Repositories.CPM;

/// <summary>Data access for CPM Generate Slip (mirrors EngineeringAboveGenerateSlipRepository).</summary>
public interface ICPMGenerateSlipRepository
{
    Task<CPMGenerateSlipDTO?> GetAsync(long quoteId, long quotationId, int productId, CancellationToken ct);
    Task MarkGeneratedAsync(long quotationId, CancellationToken ct);
    Task<IReadOnlyList<EmailRecipientViewModel>> SearchEmailRecipientsAsync(string searchTerm, CancellationToken ct);
}

public sealed class CPMGenerateSlipRepository : ICPMGenerateSlipRepository
{
    private const string Schema = "[C358413_imguru]";
    private readonly IConfiguration _configuration;

    public CPMGenerateSlipRepository(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private SqlConnection Connection => new(
        _configuration.GetConnectionString("InsuranceDb")
        ?? _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("InsuranceDb or DefaultConnection connection string is required."));

    // ════════════════════════════════════════════════════════════════════════
    //  Slip data
    // ════════════════════════════════════════════════════════════════════════
    public async Task<CPMGenerateSlipDTO?> GetAsync(long quoteId, long quotationId, int productId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        // 1. Header + quotation master (+ insurer name)
        object? headerRow = (await db.QueryAsync<dynamic>(new CommandDefinition(
            $"{Schema}.[sp_get_CPM_Quotation_forPrint]",
            new { quoteId, quotationId },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct))).FirstOrDefault();

        if (headerRow is null) return null;
        var h = AsDictionary(headerRow);

        var model = new CPMGenerateSlipDTO
        {
            QuoteId = quoteId,
            QuotationId = quotationId,
            ProductId = productId > 0 ? productId : GetInt(h, "ProductID"),
            QuoteNumber = GetString(h, "QuoteNumber").Trim(),
            EntityName = GetString(h, "Entity_Name").Trim(),
            InsuredName = GetString(h, "CPM_InsuredName").Trim(),
            Address = GetString(h, "CPM_Address").Trim(),
            AdditionalInsured = SplitList(GetString(h, "AdditionInssured"), '|'),
            InceptionDate = GetDate(h, "CPM_InceptionDate"),
            ExpiryDate = GetDate(h, "CPM_ExpirtyDate"),
            InsuranceCompanyName = GetString(h, "Ins_companyName").Trim(),
            PreviousPolicy = GetString(h, "CPM_previous_policy").Trim(),
            PreviousPolicyDate = ValidDate(GetDate(h, "CPM_previous_policy_Date")),
            Hypothecation = SplitList(GetString(h, "CPM_Hypotication"), ','),
            OtherDetail = GetString(h, "OtherDetail").Trim(),
            Notes = GetString(h, "Notes").Trim(),
            AnnexurePath = GetString(h, "AnnexurePath").Trim(),
            AnnexureFileName = GetString(h, "AnnexureFileName").Trim(),
            IntermediaryName = GetString(h, "CPM_IntermediatryName").Trim(),
            Premium = new CPMGenerateSlipPremiumDTO
            {
                TotalSumInsured = GetDecimal(h, "CPM_TotalSumInsured"),
                RiskRate = GetDecimal(h, "CPM_Risk_rate"),
                RiskPremium = GetDecimal(h, "CPM_Risk_premium"),
                DiscountPercent = GetDecimal(h, "CPM_Discount"),
                DiscountAmount = GetDecimal(h, "CPM_Discount_premium"),
                AfterDiscountPremium = GetDecimal(h, "CPM_AfterDiscount_premium"),
                EarthquakeIncluded = GetBool(h, "CPM_Earthquake_isDisc"),
                EarthquakeRate = GetDecimal(h, "CPM_Earthquake_rate"),
                EarthquakePremium = GetDecimal(h, "CPM_Earthquake_Premium"),
                StfiIncluded = GetBool(h, "CPM_Stfi_isDisc"),
                StfiRate = GetDecimal(h, "CPM_Stfi_rate"),
                StfiPremium = GetDecimal(h, "CPM_Stfi_premium"),
                FloaterIncluded = GetBool(h, "CPM_Floter_isDisc"),
                FloaterPercent = GetDecimal(h, "FloaterPercentage"),
                FloaterPremium = GetDecimal(h, "CPM_Floter_premium"),
                TotalPremium = GetDecimal(h, "CPM_Total_premium"),
                NetPremium = GetDecimal(h, "CPM_NetPremium"),
                GstRate = GetDecimal(h, "CPM_ServiceTax_rate"),
                GstAmount = GetDecimal(h, "CPM_ServiceTax"),
                PayablePremium = GetDecimal(h, "CPM_PayablePremium"),
                ShortPeriod = GetBool(h, "CPM_ShortPeriodInsurance"),
                ShortPeriodPremium = GetDecimal(h, "CPM_sortPeriodPremium"),
                ShortRateGstPremium = GetDecimal(h, "CPM_Short_Rate_GST_Premium")
            }
        };

        var clauseIds = ParseIds(GetString(h, "CPM_Clauses"));
        var excessIds = ParseIds(GetString(h, "Excess"));

        // 2. Selected add-ons with names
        var addonRows = (await db.QueryAsync<dynamic>(new CommandDefinition(
            $"{Schema}.[sp_get_CPM_Quotation_Addons_forPrint]",
            new { quotationId },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct))).Select(r => AsDictionary((object)r)).ToList();
        foreach (var d in addonRows)
        {
            var name = GetString(d, "CPM_AddonName").Trim();
            if (string.IsNullOrEmpty(name)) continue;
            model.Addons.Add(new CPMGenerateSlipAddonDTO
            {
                AddonId = GetLong(d, "CPM_AddonId"),
                Name = name,
                Value = GetDecimal(d, "CPM_Addon_Amount")
            });
        }
        model.Premium.AddonPremium = addonRows.Sum(d => GetDecimal(d, "CPM_Addon_premium"));

        // 3. Annexure — CPM_Quotation_RiskRows
        model.RiskRows = (await db.QueryAsync<CPMGenerateSlipRiskRowDTO>(new CommandDefinition(
            $@"SELECT RowId, FK_QuotationId AS QuotationId, CreatedDate, SrNo,
                      ISNULL(Location,'') AS Location, ISNULL(RiskDescription,'') AS RiskDescription,
                      ISNULL(RiskCode,'') AS RiskCode, ISNULL(RiskGroup,'') AS RiskGroup,
                      ISNULL(MachineDescription,'') AS MachineDescription,
                      ISNULL(CONVERT(nvarchar(10), [Year]),'') AS [Year],
                      ISNULL(Quantity,0) AS Quantity, ISNULL(SumInsured,0) AS SumInsured,
                      ISNULL(Rate,0) AS Rate, ISNULL(Premium,0) AS Premium
               FROM {Schema}.CPM_Quotation_RiskRows WITH (NOLOCK)
               WHERE FK_QuotationId = @quotationId
               ORDER BY SrNo, RowId",
            new { quotationId },
            cancellationToken: ct))).ToList();

        // 4. Clauses selected on the quotation
        if (clauseIds.Count > 0)
        {
            var clauses = await db.QueryAsync<CPMGenerateSlipClauseDTO>(new CommandDefinition(
                $@"SELECT CPM_ClauseId AS ClauseId, ISNULL(CPM_ClauseName,'') AS Name
                   FROM {Schema}.CPM_Clauses_master WITH (NOLOCK)
                   WHERE CPM_ClauseId IN @Ids",
                new { Ids = clauseIds },
                cancellationToken: ct));
            model.Clauses = OrderByIds(clauses, clauseIds, c => c.ClauseId);
        }

        // 5. Excess selected on the quotation
        if (excessIds.Count > 0)
        {
            var excess = await db.QueryAsync<CPMGenerateSlipExcessDTO>(new CommandDefinition(
                $@"SELECT ExcessId, ISNULL(ValueOfEquipments,'') AS ValueOfEquipments,
                          ISNULL(AOG_Perils,'') AS AogPerils, ISNULL(OtherThenAOG,'') AS OtherThanAog
                   FROM {Schema}.Excess_Master WITH (NOLOCK)
                   WHERE ExcessId IN @Ids",
                new { Ids = excessIds },
                cancellationToken: ct));
            model.Excess = OrderByIds(excess, excessIds, e => e.ExcessId);
        }

        // 6. Special conditions (shared table, ModuleName = 'CPM')
        var special = await db.QueryAsync<string>(new CommandDefinition(
            @"SELECT Special_Conditions
              FROM [dbo].[EAR_Special_Conditions_Data] WITH (NOLOCK)
              WHERE Above_QuotationID = @quotationId AND ModuleName = 'CPM'
                AND NULLIF(LTRIM(RTRIM(Special_Conditions)),'') IS NOT NULL
              ORDER BY ID",
            new { quotationId },
            cancellationToken: ct));
        model.SpecialConditions = special.Select(s => s.Trim()).ToList();

        // 7. Claim experience
        model.Claims = (await db.QueryAsync<CPMGenerateSlipClaimDTO>(new CommandDefinition(
            $@"SELECT ISNULL(Company_Name,'') AS CompanyName, ISNULL(Line_of_Business,'') AS LineOfBusiness,
                      ISNULL([Year],'') AS [Year], ISNULL(Premium_bef_GST,0) AS Premium,
                      ISNULL(Claim_Paid,0) AS ClaimPaid, ISNULL(Claim_Outstanding,0) AS ClaimOutstanding,
                      ISNULL(Incurred_Claims,0) AS IncurredClaims, ISNULL(Claims_Ratio,0) AS ClaimRatio,
                      ISNULL(Remarks,'') AS Remarks
               FROM {Schema}.CPM_Claim_Experience WITH (NOLOCK)
               WHERE QuotationId = @quotationId
               ORDER BY Company_Name, [Year]",
            new { quotationId },
            cancellationToken: ct))).ToList();

        return model;
    }

    // ════════════════════════════════════════════════════════════════════════
    //  Generate status — 'Yes' matches existing rows and the list badge check
    // ════════════════════════════════════════════════════════════════════════
    public async Task MarkGeneratedAsync(long quotationId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);
        await db.ExecuteAsync(new CommandDefinition(
            $@"UPDATE {Schema}.CPM_Quotation_master
               SET Generate_Slip_Status = 'Yes'
               WHERE CPM_QuotationId = @quotationId",
            new { quotationId },
            cancellationToken: ct));
    }

    // ════════════════════════════════════════════════════════════════════════
    //  Mail recipient autocomplete (same SP as Engineering)
    // ════════════════════════════════════════════════════════════════════════
    public async Task<IReadOnlyList<EmailRecipientViewModel>> SearchEmailRecipientsAsync(string searchTerm, CancellationToken ct)
    {
        searchTerm = (searchTerm ?? string.Empty).Trim();
        if (searchTerm.Length < 2) return Array.Empty<EmailRecipientViewModel>();

        await using var db = Connection;
        await db.OpenAsync(ct);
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

    // ════════════════════════════════════════════════════════════════════════
    //  Helpers
    // ════════════════════════════════════════════════════════════════════════
    private static List<int> ParseIds(string csv) =>
        (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                   .Select(s => int.TryParse(s, out var i) ? i : 0)
                   .Where(i => i > 0)
                   .Distinct()
                   .ToList();

    private static List<T> OrderByIds<T>(IEnumerable<T> items, List<int> ids, Func<T, int> key)
    {
        var lookup = items.GroupBy(key).ToDictionary(g => g.Key, g => g.First());
        return ids.Where(lookup.ContainsKey).Select(id => lookup[id]).ToList();
    }

    private static List<string> SplitList(string value, char separator) =>
        (value ?? "").Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static DateTime? ValidDate(DateTime? d) => d.HasValue && d.Value.Year > 1900 ? d : null;

    private static IDictionary<string, object?> AsDictionary(object row) => (IDictionary<string, object?>)row;

    private static string GetString(IDictionary<string, object?> row, string key, string fallback = "")
        => row.TryGetValue(key, out var value) && value != null && value != DBNull.Value
            ? Convert.ToString(value) ?? fallback
            : fallback;

    private static decimal GetDecimal(IDictionary<string, object?> row, string key)
    {
        if (!row.TryGetValue(key, out var value) || value == null || value == DBNull.Value) return 0m;
        return decimal.TryParse(Convert.ToString(value), out var d) ? d : 0m;
    }

    private static int GetInt(IDictionary<string, object?> row, string key)
    {
        if (!row.TryGetValue(key, out var value) || value == null || value == DBNull.Value) return 0;
        return int.TryParse(Convert.ToString(value), out var i) ? i : 0;
    }

    private static long GetLong(IDictionary<string, object?> row, string key)
    {
        if (!row.TryGetValue(key, out var value) || value == null || value == DBNull.Value) return 0;
        return long.TryParse(Convert.ToString(value), out var i) ? i : 0;
    }

    private static bool GetBool(IDictionary<string, object?> row, string key)
    {
        if (!row.TryGetValue(key, out var value) || value == null || value == DBNull.Value) return false;
        if (value is bool b) return b;
        var s = Convert.ToString(value)?.Trim() ?? "";
        return s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase) || s.Equals("yes", StringComparison.OrdinalIgnoreCase);
    }

    private static DateTime? GetDate(IDictionary<string, object?> row, string key)
    {
        if (!row.TryGetValue(key, out var value) || value == null || value == DBNull.Value) return null;
        if (value is DateTime dt) return dt;
        return DateTime.TryParse(Convert.ToString(value), out var d) ? d : null;
    }
}
