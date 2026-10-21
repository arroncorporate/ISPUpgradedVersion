using IAR.MVC10.Models.Engineering;
using IAR.MVC10.Services.Engineering;
using IAR.MVC10.Repositories.Engineering;

namespace IAR.MVC10.Repositories.Engineering;

public interface IEngineeringAboveRiskRepository
{
    Task<EngineeringAboveRiskViewModel?> LoadAsync(long quoteId, long quotationId, int productId, CancellationToken ct);
    Task<IReadOnlyList<LookupItem>> GetEntitiesAsync(CancellationToken ct);
    Task<IReadOnlyList<LookupItem>> GetCompanyCodesAsync(int entityId, CancellationToken ct);
    Task<IReadOnlyList<LookupItem>> GetStatesAsync(CancellationToken ct);
    Task<IReadOnlyList<LookupItem>> GetDistrictsAsync(int stateId, CancellationToken ct);
    Task<EARLocationRateResult> GetLocationRatesAsync(string occupancy, int stateId, int districtId, string? inceptionDate, int policyMonths, CancellationToken ct);
    Task<SaveResult> SaveAsync(EngineeringAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct);
    Task<SaveResult> UpdateAsync(EngineeringAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct);

    Task<EngineeringAboveRiskViewModel> LoadFormLookupsAsync(
    CancellationToken ct);
}
