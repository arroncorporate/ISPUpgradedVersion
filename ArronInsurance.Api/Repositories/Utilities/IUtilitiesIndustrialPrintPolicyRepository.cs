using IAR.MVC10.Models.Utilities;

namespace IAR.MVC10.Repositories.Utilities;

public interface IUtilitiesIndustrialPrintPolicyRepository
{
    Task<UtilitiesIndustrialPrintPolicyViewModel?> GetAsync(long quoteId, long quotationId, int productId, int locationId, CancellationToken ct);
}
