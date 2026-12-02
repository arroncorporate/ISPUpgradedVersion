using ArronInsurance.Api.DTOs.AllRisk;

namespace ArronInsurance.Api.Services.AllRisk;

public interface IAllRiskLookupService
{
    Task<IReadOnlyList<AllRiskProductLookupDto>> GetProductsAsync(CancellationToken cancellationToken);
}
