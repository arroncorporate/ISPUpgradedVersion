using ArronInsurance.Api.DTOs.Money;

namespace ArronInsurance.Api.Repositories.Money;

public interface IMoneyQuotationRepository
{
    Task<MoneyQuotationSaveResponse> CreateAsync(
        MoneyQuotationSaveRequest request,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<MoneyQuotationSaveResponse?> UpdateAsync(
        long quoteId,
        long quotationId,
        MoneyQuotationSaveRequest request,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<MoneyQuotationDetails?> GetAsync(
        long quoteId,
        long quotationId,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<MoneyQuotationListPage> GetListAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        DateOnly? generatedFrom,
        DateOnly? generatedTo,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<bool> ArchiveAsync(
        long quoteId,
        long quotationId,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<bool> MarkGeneratedAsync(
        long quoteId,
        long quotationId,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken);
}
