using IAR.MVC10.Models.Utilities;
using IAR.MVC10.Repositories.Utilities;

namespace IAR.MVC10.Services.Utilities;

public sealed class UtilitiesIndustrialPrintPolicyService : IUtilitiesIndustrialPrintPolicyService
{
    private readonly IUtilitiesIndustrialPrintPolicyRepository _repository;
    public UtilitiesIndustrialPrintPolicyService(IUtilitiesIndustrialPrintPolicyRepository repository) => _repository = repository;

    public Task<UtilitiesIndustrialPrintPolicyViewModel?> GetAsync(long quoteId, long quotationId, int productId, int locationId, CancellationToken ct)
    {
        if (quoteId <= 0 || quotationId <= 0)
            throw new ArgumentException("quoteId and quotationId must be greater than zero.");
        return _repository.GetAsync(quoteId, quotationId, productId, locationId, ct);
    }
}
