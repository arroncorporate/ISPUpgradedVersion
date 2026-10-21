using ArronInsurance.Api.DTOs.CGL;

namespace ArronInsurance.Api.Services;

public interface ICglService
{
    Task<IReadOnlyList<CglClauseDto>> GetClausesAsync(
        string itemType,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CglEmailRecipientDto>> SearchEmailRecipientsAsync(
        string searchTerm,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CglQuoteListItemDto>> GetQuotesAsync(
        CancellationToken cancellationToken = default);
    Task<CglQuoteResponse?> GetQuoteAsync(
        int quoteId,
        int? quotationId,
        CancellationToken cancellationToken = default);
    Task<bool> DeleteQuoteAsync(int quoteId, CancellationToken cancellationToken = default);
    Task<CglQuoteSaveResponse> SaveQuoteAsync(
        CglQuoteSaveRequest request,
        string actingUser,
        CancellationToken cancellationToken = default);
    Task<CglSlipResponse?> GetSlipAsync(
        int quoteId,
        int quotationId,
        CancellationToken cancellationToken = default);
    Task<bool> MarkSlipGeneratedAsync(
        int quoteId,
        int quotationId,
        CancellationToken cancellationToken = default);
}
