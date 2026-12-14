using ArronInsurance.Api.DTOs.Cyber;

namespace ArronInsurance.Api.Repositories.Cyber;

public interface ICyberRepository
{
    Task<IReadOnlyList<CyberOptionDto>> GetOptionsAsync(CancellationToken cancellationToken);

    Task<CyberQuotationSaveResponse> CreateAsync(
        CyberQuotationSaveRequest request,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<CyberQuotationSaveResponse?> UpdateAsync(
        long quoteId,
        long quotationId,
        CyberQuotationSaveRequest request,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<CyberQuotationDetails?> GetAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<CyberQuotationListPage> GetListAsync(
        CyberQuotationListQuery query,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<bool> ArchiveAsync(long quoteId, CyberAccessContext accessContext, CancellationToken cancellationToken);
    Task<bool> MarkGeneratedAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<string?> SaveRevenueFileAsync(
        long quoteId,
        long quotationId,
        CyberRevenueFileResponse file,
        string storageKey,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<CyberRevenueFileMetadata?> GetRevenueFileAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<CyberRevenueFileMetadata?> DeleteRevenueFileAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken);
}
