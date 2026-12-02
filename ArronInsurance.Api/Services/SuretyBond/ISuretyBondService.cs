using ArronInsurance.Api.DTOs.SuretyBond;
using Microsoft.AspNetCore.Http;

namespace ArronInsurance.Api.Services.SuretyBond;

public interface ISuretyBondService
{
    Task<SuretyBondSaveResponse> CreateAsync(
        SuretyBondSaveRequest request,
        long actorId,
        CancellationToken cancellationToken);

    Task<SuretyBondSaveResponse?> UpdateAsync(
        long quoteId,
        SuretyBondSaveRequest request,
        long actorId,
        CancellationToken cancellationToken);

    Task<SuretyBondQuoteDetails?> GetAsync(
        long quoteId,
        long actorId,
        CancellationToken cancellationToken,
        long? quotationId = null);

    Task<SuretyBondQuoteListPage> GetListAsync(
        SuretyBondQuoteListQuery query,
        long actorId,
        CancellationToken cancellationToken);

    Task<bool> ArchiveAsync(long quoteId, long actorId, CancellationToken cancellationToken);
    Task<bool> MarkGeneratedAsync(long quoteId, long actorId, CancellationToken cancellationToken);

    Task<SuretyBondDocumentSaveResponse> AddDocumentAsync(
        long quoteId,
        string documentType,
        IFormFile file,
        long actorId,
        CancellationToken cancellationToken);

    Task<SuretyBondFileDownload?> GetDocumentAsync(
        long quoteId,
        long documentId,
        long actorId,
        CancellationToken cancellationToken);

    Task<bool> RemoveDocumentAsync(
        long quoteId,
        long documentId,
        long actorId,
        CancellationToken cancellationToken);

    Task<SuretyBondGeneratedFile?> ExportAsync(
        long quoteId,
        string format,
        long actorId,
        CancellationToken cancellationToken);

    Task SendEmailAsync(
        long quoteId,
        SuretyBondEmailRequest request,
        long actorId,
        CancellationToken cancellationToken);
}
