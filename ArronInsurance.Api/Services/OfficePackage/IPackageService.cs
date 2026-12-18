using ArronInsurance.Api.DTOs.OfficePackage;

namespace ArronInsurance.Api.Services.OfficePackage;

public interface IPackageService
{
    Task<PackageMastersDto> GetMastersAsync(CancellationToken ct);
    Task<int> AddRiskAsync(PackageNewRiskRequest req, CancellationToken ct);
    Task<PackageLocationRateDto?> GetLocationRatesAsync(int riskId, int stateId, int districtId, DateTime asOn, CancellationToken ct);

    Task<PackageSaveResult> SaveAsync(PackageSaveRequest req, long loginId, int locationId, CancellationToken ct);
    Task<PackageQuotationDto?> GetQuotationAsync(long quoteId, long? quotationId, CancellationToken ct);
    Task<List<PackageListDto>> GetListAsync(PackageListFilter filter, CancellationToken ct);
    Task DeleteQuoteAsync(long quoteId, CancellationToken ct);
    Task DeleteQuotationAsync(long quoteId, long quotationId, CancellationToken ct);
    Task MarkAsync(long quoteId, long quotationId, string kind, CancellationToken ct);

    Task<PackageFileDto> SaveFileAsync(IFormFile file, CancellationToken ct);
    string? FindFile(string storedName);

    string SignFileLink(string storedName, string fileName);
    bool IsValidFileLink(string storedName, string fileName, long expires, string signature);
}
