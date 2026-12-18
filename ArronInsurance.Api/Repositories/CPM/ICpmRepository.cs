using ArronInsurance.Api.DTOs;

namespace ArronInsurance.Api.Repositories;

public interface ICpmRepository
{
    // ── Lookups ──────────────────────────────────────────────────────────
    Task<IReadOnlyList<CpmRiskDescriptionDto>> GetRiskDescriptionsAsync();
    Task<CpmRiskDescriptionDto?> GetRiskDescriptionByIdAsync(long id);
    Task<IReadOnlyList<CpmAddonDto>> GetAddonsAsync();
    Task<IReadOnlyList<CpmClauseDto>> GetClausesAsync();
    Task<IReadOnlyList<CpmExcessDto>> GetExcessAsync();
    Task<IReadOnlyList<CpmInsuranceCompanyDto>> GetInsuranceCompaniesAsync();

    // ── States / Districts ────────────────────────────────────────────────
    Task<IReadOnlyList<CpmStateDto>> GetStatesAsync();
    Task<IReadOnlyList<CpmDistrictDto>> GetDistrictsAsync(int stateId);

    // ── Zone / rates ─────────────────────────────────────────────────────
    Task<string> GetZoneAsync(int stateId, int districtId);
    Task<decimal> GetEarthquakeRateAsync(string zone, DateTime inceptionDate);
    Task<decimal> GetStfiRateAsync(DateTime inceptionDate);
    Task<decimal> GetServiceTaxRateAsync(DateTime inceptionDate);

    // ── Quote header ─────────────────────────────────────────────────────
    Task<long> InsertQuoteHeaderAsync(SaveCpmQuotationRequest req, int locationId, long loginId);
    Task UpdateQuoteHeaderAsync(long quoteId, SaveCpmQuotationRequest req, long loginId);

    // ── Quotation master ─────────────────────────────────────────────────
    Task<long> InsertQuotationAsync(long quoteId, SaveCpmQuotationRequest req, int locationId, bool status);
    Task UpdateQuotationAsync(long quotationId, long quoteId, SaveCpmQuotationRequest req, bool generateSlipStatus);

    // ── Addons ───────────────────────────────────────────────────────────
    Task DeleteQuotationAddonsAsync(long quotationId);
    Task InsertQuotationAddonAsync(long quotationId, CpmAddonSaveDto addon);

    // ── Risk rows ─────────────────────────────────────────────────────────
    Task DeleteRiskRowsAsync(long quotationId);
    Task InsertRiskRowsAsync(long quotationId, IEnumerable<CpmRiskRowDto> rows);

    // ── Read ─────────────────────────────────────────────────────────────
    Task<IReadOnlyList<CpmQuoteHeaderDto>> GetQuotesAsync(int locationId);
    Task<CpmQuotationDetailDto?> GetQuotationAsync(long quotationId);
    Task<IReadOnlyList<CpmRiskRowDto>> GetRiskRowsByQuotationAsync(long quotationId);

    // ── Slip actions ──────────────────────────────────────────────────────
    Task MarkSlipGeneratedAsync(long quotationId);
    Task MarkPlacementGeneratedAsync(long quotationId);

    // ── Issue 4 — QuoteNumber generation ─────────────────────────────────
    /// <summary>
    /// Generates a unique QuoteNumber for CPM.
    /// Format: Year + EntityNameSegment + "CPM" + 4-digit random
    /// e.g. 2026ADANICPM1234
    /// Retries until a unique number is found (same approach as SAT).
    /// </summary>
    Task<string> GenerateUniqueQuoteNumberAsync(string entityName, string entityCode);
    Task UpdateQuoteHeaderQuoteNumberAsync(long quoteId, string quoteNumber);

    // ── Issue 2 — Claim experience ────────────────────────────────────────
    Task DeleteClaimRecordsAsync(long quotationId);
    Task InsertClaimRowAsync(long quotationId, long quoteId, string companyName,
                             string lineOfBusiness, CpmClaimRowDto row);
    Task<IReadOnlyList<CpmClaimRecordDto>> GetClaimRecordsAsync(long quotationId);
}