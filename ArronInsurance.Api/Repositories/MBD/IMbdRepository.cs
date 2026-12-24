using ArronInsurance.Api.DTOs.MBD;

namespace ArronInsurance.Api.Repositories.MBD;

public interface IMbdRepository
{
    // ── Lookups ──────────────────────────────────────────────────────────
    Task<IReadOnlyList<MbdDescriptionDto>> GetDescriptionsAsync();
    Task<IReadOnlyList<MbdAddonDto>> GetAddonsAsync();
    Task<decimal> GetServiceTaxRateAsync(DateTime inceptionDate);

    // ── Quote header ─────────────────────────────────────────────────────
    Task<string> GenerateUniqueQuoteNumberAsync(string entityName, string entityCode);
    Task<long> InsertQuoteHeaderAsync(SaveMbdQuotationRequest req, int locationId, long loginId);
    Task UpdateQuoteHeaderAsync(long quoteId, SaveMbdQuotationRequest req, long loginId);

    // ── Quotation master ─────────────────────────────────────────────────
    Task<long> InsertQuotationAsync(long quoteId, SaveMbdQuotationRequest req, MbdPremiumSummaryDto totals, int locationId);
    Task UpdateQuotationAsync(long quotationId, long quoteId, SaveMbdQuotationRequest req, MbdPremiumSummaryDto totals);

    // ── Child rows ───────────────────────────────────────────────────────
    Task<bool> SaveDescriptionFileAsync(long quotationId, string? path);
    Task ReplaceRiskRowsAsync(long quoteId, long quotationId, IReadOnlyList<MbdRiskRowDto> rows);
    Task ReplaceAddonsAsync(long quoteId, long quotationId, IReadOnlyList<MbdAddonSaveDto> addons);
    Task ReplaceClaimRecordsAsync(long quoteId, long quotationId, IReadOnlyList<MbdClaimRecordDto> records);
    Task<IReadOnlyList<MbdClaimRecordDto>> GetClaimRecordsAsync(long quotationId);

    // ── Read ─────────────────────────────────────────────────────────────
    Task<IReadOnlyList<MbdQuoteHeaderDto>> GetQuotesAsync(int locationId);
    Task<MbdQuotationDetailDto?> GetQuotationAsync(long quotationId);

    // ── Slip ─────────────────────────────────────────────────────────────
    Task MarkSlipGeneratedAsync(long quotationId);
}
