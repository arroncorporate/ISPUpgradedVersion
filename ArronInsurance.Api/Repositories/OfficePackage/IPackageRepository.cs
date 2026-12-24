using ArronInsurance.Api.DTOs.OfficePackage;

namespace ArronInsurance.Api.Repositories.OfficePackage;

public interface IPackageRepository
{
    Task<PackageMastersDto> GetMastersAsync(CancellationToken ct);
    Task<int> InsertRiskAsync(PackageNewRiskRequest req, CancellationToken ct);

    Task<string> GetZoneAsync(int stateId, int districtId, CancellationToken ct);
    Task<decimal> GetEarthquakeRateAsync(string source, string zone, DateTime asOn, CancellationToken ct);
    Task<decimal> GetStfiRateAsync(int riskId, int stateId, int districtId, DateTime asOn, CancellationToken ct);

    Task<PackageSaveResult> SaveAsync(PackageSaveRequest req, long loginId, int locationId, decimal gstRate, CancellationToken ct);
    Task<PackageQuotationDto?> GetQuotationAsync(long quoteId, long? quotationId, CancellationToken ct);
    Task<List<PackageListDto>> GetListAsync(PackageListFilter filter, CancellationToken ct);
    Task DeleteHeaderAsync(long quoteId, CancellationToken ct);
    Task DeleteDetailAsync(long quotationId, CancellationToken ct);
    Task MarkAsync(long quoteId, long quotationId, string kind, CancellationToken ct);
}
