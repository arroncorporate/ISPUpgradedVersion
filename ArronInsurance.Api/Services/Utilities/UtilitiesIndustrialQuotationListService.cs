using IAR.MVC10.Models.Utilities;
using IAR.MVC10.Repositories.Utilities;

namespace IAR.MVC10.Services.Utilities;

public sealed class UtilitiesIndustrialQuotationListService : IUtilitiesIndustrialQuotationListService
{
    private readonly IUtilitiesIndustrialQuotationListRepository _repository;
    public UtilitiesIndustrialQuotationListService(IUtilitiesIndustrialQuotationListRepository repository) => _repository = repository;
    public Task<IReadOnlyList<UtilitiesIndustrialQuotationRow>> GetAllAsync(long loginId, int loginType, bool status, int locationId, CancellationToken ct) => _repository.GetAllAsync(loginId, loginType, status, locationId, ct);
    public Task<IReadOnlyList<UtilitiesIndustrialQuotationRow>> SearchAsync(UtilitiesIndustrialQuotationListViewModel model, long loginId, int loginType, bool status, CancellationToken ct) => _repository.SearchAsync(model, loginId, loginType, status, ct);
    public Task<IReadOnlyList<UtilitiesIndustrialQuotationDetailRow>> GetDetailsAsync(long quoteId, bool status, CancellationToken ct) => _repository.GetDetailsAsync(quoteId, status, ct);
    public Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct) => _repository.GetLatestQuotationIdAsync(quoteId, status, ct);
    public Task DeleteQuoteAsync(long quoteId, CancellationToken ct) => _repository.DeleteQuoteAsync(quoteId, ct);
    public Task DeleteDetailAsync(long quotationId, CancellationToken ct) => _repository.DeleteDetailAsync(quotationId, ct);
}
