using ArronInsurance.Api.DTOs;

namespace ArronInsurance.Api.Repositories;

public interface IMarineQuoteRepository
{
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

    Task<bool> QuotationExistsAsync(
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
        string companyCode,
        CancellationToken cancellationToken = default);

    // Add To Compare page: insurer responses of the Marine RFQ (one entry per insurance company)
    Task<IReadOnlyList<MarineRfqCompanyDto>> GetRfqComparisonAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteQuoteAsync(
        long quoteId,
        CancellationToken cancellationToken = default);
}