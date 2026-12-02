using ArronInsurance.Api.DTOs.AllRisk;

namespace ArronInsurance.Api.Services.AllRisk;

public interface IAllRiskQuoteService
{
    Task<IReadOnlyList<AllRiskQuoteListItem>> GetQuotesAsync(
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken);

    Task<AllRiskQuoteResponse?> GetQuoteAsync(
        long quoteId,
        long? quotationId,
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken);

    Task<AllRiskQuoteSaveResponse> SaveQuoteAsync(
        AllRiskQuoteSaveRequest request,
        long actingUserId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken);

    Task<AllRiskSlipResponse?> GetSlipAsync(
        long quoteId,
        long quotationId,
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken);

    Task<bool> MarkSlipGeneratedAsync(
        long quoteId,
        long quotationId,
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken);

    Task<bool> DeleteQuoteAsync(
        long quoteId,
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken);
}
