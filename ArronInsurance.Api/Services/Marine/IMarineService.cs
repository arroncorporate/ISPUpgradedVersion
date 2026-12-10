using ArronInsurance.Api.DTOs;

namespace ArronInsurance.Api.Services;

public interface IMarineService
{
    Task<IReadOnlyList<MarinePolicyTypeDto>> GetPolicyTypesAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MarinePolicyTypeDto>> SearchPolicyTypesAsync(
        string searchTerm,
        CancellationToken cancellationToken = default);

    Task<MarineTaxRateDto?> GetTaxRateAsync(
        DateOnly effectiveDate,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MarineLookupItemDto>> GetLookupItemsAsync(
        string type,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MarineInsuranceCompanyDto>> GetInsuranceCompaniesAsync(
        DateOnly? policyStartDate,
        CancellationToken cancellationToken = default);

    Task<MarineQuoteListPageDto> GetQuotationsAsync(
        long loginId,
        int loginType,
        int locationId,
        MarineQuoteListQuery query,
        CancellationToken cancellationToken = default);

    Task<MarineQuoteResponse?> GetQuotationAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken = default);

    Task<MarineSlipResponse?> GetSlipAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken = default);

    Task<MarineQuoteResponse?> GetLatestQuotationAsync(
        long quoteId,
        bool status,
        CancellationToken cancellationToken = default);

    Task<bool> MarkSlipGeneratedAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken = default);

    Task<MarineQuoteSaveResponse> SaveQuotationAsync(
        MarineQuoteSaveRequest request,
        long loginId,
        int locationId,
        CancellationToken cancellationToken = default);

    // Add To Compare page: insurer responses of the Marine RFQ (one entry per insurance company)
    Task<IReadOnlyList<MarineRfqCompanyDto>> GetRfqComparisonAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteQuotationAsync(
        long quoteId,
        CancellationToken cancellationToken = default);
}