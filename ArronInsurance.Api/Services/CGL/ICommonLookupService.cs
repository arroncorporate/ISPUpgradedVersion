using ArronInsurance.Api.DTOs.Marine;

namespace ArronInsurance.Api.Services;

public interface ICommonLookupService
{
    Task<IReadOnlyList<CompanyLookupDto>> GetCompaniesAsync(
        long listedEntityId,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<InsuranceCompanyLookupDto>> GetInsuranceCompaniesAsync(
        CancellationToken cancellationToken = default);
}
