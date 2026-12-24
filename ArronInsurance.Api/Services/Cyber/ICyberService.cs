using ArronInsurance.Api.DTOs.Cyber;
using Microsoft.AspNetCore.Http;

namespace ArronInsurance.Api.Services.Cyber;

public interface ICyberService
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

    Task<CyberRevenueFileResponse> UploadRevenueFileAsync(
        long quoteId,
        long quotationId,
        IFormFile file,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<CyberFileDownload?> DownloadRevenueFileAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<bool> DeleteRevenueFileAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken);
}
