using IAR.MVC10.Models.Utilities;

namespace IAR.MVC10.Services.Utilities;

public interface IUtilitiesIndustrialPrintPolicyService
{
    Task<UtilitiesIndustrialPrintPolicyViewModel?> GetAsync(long quoteId, long quotationId, int productId, int locationId, CancellationToken ct);
}
