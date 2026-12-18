using IAR.MVC10.Services.Engineering;
using IAR.MVC10.Models.CAR;

namespace IAR.MVC10.Services.CAR;

public interface ICARAboveRiskService
{
    Task<CARAboveRiskViewModel> LoadFormLookupsAsync(CancellationToken ct);
    Task<CARAboveRiskViewModel?> LoadAsync(long quoteId, long quotationId, int productId, CancellationToken ct);

    Task<IReadOnlyList<LookupItem>> GetEntitiesAsync(CancellationToken ct);
    Task<IReadOnlyList<LookupItem>> GetCompanyCodesAsync(int entityId, CancellationToken ct);
    Task<IReadOnlyList<LookupItem>> GetStatesAsync(CancellationToken ct);
    Task<IReadOnlyList<LookupItem>> GetDistrictsAsync(int stateId, CancellationToken ct);
    Task<IReadOnlyList<LookupItem>> GetDescriptionHeadersAsync(CancellationToken ct);
    Task<IReadOnlyList<LookupItem>> GetDescriptionsByHeaderAsync(long headerId, CancellationToken ct);

    Task<CARLocationRateResult> GetLocationRatesAsync(
        string occupancy, int stateId, int districtId,
        string? inceptionDate, int policyMonths, CancellationToken ct);

    CARLocationViewModel CalculateLocation(CARLocationViewModel location, int policyPeriod = 12);

    Task<CARSaveResult> SaveAsync(CARAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct);
    Task<CARSaveResult> UpdateAsync(CARAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct);
}