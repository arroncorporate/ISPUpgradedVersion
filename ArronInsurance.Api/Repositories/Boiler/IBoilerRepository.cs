using ArronInsurance.Api.DTOs.Boiler;

namespace ArronInsurance.Api.Repositories.Boiler;

public interface IBoilerRepository
{
    // ── Lookups ──────────────────────────────────────────────────────────
    Task<IReadOnlyList<BoilerDescriptionDto>> GetDescriptionsAsync();
    Task<BoilerDescriptionDto?> GetDescriptionRatesAsync(string description);
    Task<IReadOnlyList<BoilerAddonDto>> GetAddonsAsync();
    Task<decimal> GetServiceTaxRateAsync(DateTime inceptionDate);

    // ── Duplicate check ──────────────────────────────────────────────────
    Task<IReadOnlyList<BoilerDuplicateRowDto>> CheckDuplicationAsync(
        string clientType, string name, long companyId, string previousPolicyNo, DateTime fromDate, DateTime toDate);

    // ── Quote header ─────────────────────────────────────────────────────
    Task<string> GenerateUniqueQuoteNumberAsync(string entityName, string entityCode);
    Task<long> InsertQuoteHeaderAsync(SaveBoilerQuotationRequest req, int locationId, long loginId, bool status);
    Task UpdateQuoteHeaderAsync(long quoteId, SaveBoilerQuotationRequest req, long loginId, bool status);

    // ── Calc (quotation) master ──────────────────────────────────────────
    Task<long> InsertQuotationAsync(long quoteId, SaveBoilerQuotationRequest req, BoilerPremiumSummaryDto totals, int locationId, bool status);
    Task UpdateQuotationAsync(long quotationId, long quoteId, SaveBoilerQuotationRequest req, BoilerPremiumSummaryDto totals, bool status);

    // ── Child rows ───────────────────────────────────────────────────────
    Task ReplaceCategoriesAsync(long quoteId, long quotationId, IReadOnlyList<BoilerCategoryRowDto> rows);
    Task ReplaceAddonsAsync(long quoteId, long quotationId, IReadOnlyList<BoilerAddonSaveDto> addons);

    // ── Read ─────────────────────────────────────────────────────────────
    Task<BoilerQuotationDetailDto?> GetQuotationAsync(long quotationId);

    // Claims Details (Boiler_Claim_Experience — Database/Boiler/Boiler_Migration.sql, section 4)
    Task ReplaceClaimRecordsAsync(long quoteId, long quotationId, IReadOnlyList<BoilerClaimRecordDto> records);
    Task<IReadOnlyList<BoilerClaimRecordDto>> GetClaimRecordsAsync(long quotationId);

    // ── Slip ─────────────────────────────────────────────────────────────
    Task MarkSlipGeneratedAsync(long quotationId);
}
