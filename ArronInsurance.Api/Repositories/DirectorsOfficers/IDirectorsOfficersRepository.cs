using ArronInsurance.Api.DTOs.DirectorsOfficers;

namespace ArronInsurance.Api.Repositories.DirectorsOfficers;

public interface IDirectorsOfficersRepository
{
    Task<IReadOnlyList<DirectorsOfficersOptionDto>> GetOptionsAsync(CancellationToken cancellationToken);

    Task<DirectorsOfficersSaveResponse> CreateAsync(
        DirectorsOfficersQuoteSaveRequest request,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<DirectorsOfficersSaveResponse?> UpdateAsync(
        long quoteId,
        long quotationId,
        DirectorsOfficersQuoteSaveRequest request,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<DirectorsOfficersQuoteDetails?> GetAsync(
        long quoteId,
        DirectorsOfficersAccessContext accessContext,
        long? quotationId,
        CancellationToken cancellationToken);

    Task<DirectorsOfficersQuoteListPage> GetListAsync(
        int page,
        int pageSize,
        string? search,
        DateTime? generatedFrom,
        DateTime? generatedTo,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<bool> DeleteAsync(
        long quoteId,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<bool> MarkGeneratedAsync(
        long quoteId,
        long quotationId,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken);
}
