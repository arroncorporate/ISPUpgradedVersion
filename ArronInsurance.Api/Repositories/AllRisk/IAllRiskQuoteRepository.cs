using ArronInsurance.Api.DTOs.AllRisk;

namespace ArronInsurance.Api.Repositories.AllRisk;

public interface IAllRiskQuoteRepository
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

    Task<(long QuoteId, long QuotationId, string QuoteNumber)> SaveQuoteAsync(
        AllRiskQuoteSaveRequest request,
        string insuredName,
        string quoteNumberEntityName,
        string companyCode,
        long actingUserId,
        int locationId,
        CancellationToken cancellationToken);

    Task<bool> MarkSlipGeneratedAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken);

    Task<bool> DeleteQuoteAsync(
        long quoteId,
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken);
}
