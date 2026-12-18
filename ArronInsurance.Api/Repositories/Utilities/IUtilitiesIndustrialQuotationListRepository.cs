using IAR.MVC10.Models.Utilities;

namespace IAR.MVC10.Repositories.Utilities;

public interface IUtilitiesIndustrialQuotationListRepository
{
    Task<IReadOnlyList<UtilitiesIndustrialQuotationRow>> GetAllAsync(long loginId, int loginType, bool status, int locationId, CancellationToken ct);
    Task<IReadOnlyList<UtilitiesIndustrialQuotationRow>> SearchAsync(UtilitiesIndustrialQuotationListViewModel model, long loginId, int loginType, bool status, CancellationToken ct);
    Task<IReadOnlyList<UtilitiesIndustrialQuotationDetailRow>> GetDetailsAsync(long quoteId, bool status, CancellationToken ct);
    Task DeleteQuoteAsync(long quoteId, CancellationToken ct);
    Task DeleteDetailAsync(long quotationId, CancellationToken ct);
    Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct);
}
