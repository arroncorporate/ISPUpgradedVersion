using ArronInsurance.Api.DTOs.SuretyBond;

namespace ArronInsurance.Api.Repositories.SuretyBond;

public interface ISuretyBondRepository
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
        string fileName,
        string storageKey,
        string contentType,
        long fileSize,
        long actorId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<SuretyBondDocumentDto>> GetDocumentsAsync(
        long quoteId,
        long actorId,
        CancellationToken cancellationToken);

    Task<SuretyBondDocumentMetadata?> GetDocumentAsync(
        long quoteId,
        long documentId,
        long actorId,
        CancellationToken cancellationToken);

    Task<bool> RemoveDocumentAsync(
        long quoteId,
        long documentId,
        long actorId,
        CancellationToken cancellationToken);
}
