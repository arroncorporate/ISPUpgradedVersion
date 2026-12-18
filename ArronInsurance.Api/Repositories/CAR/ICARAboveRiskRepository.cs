using IAR.MVC10.Models.CAR;
using IAR.MVC10.Services.Engineering;

namespace IAR.MVC10.Repositories.CAR;

/// <summary>
/// Updated interface – adds CalculateLocation so the service layer can delegate
/// the server-side calculation (mirrors IEngineeringAboveRiskRepository.CalculateLocation).
/// </summary>
public interface ICARAboveRiskRepository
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

    /// <summary>Server-side calculation that mirrors the JS calc() function.</summary>
    CARLocationViewModel CalculateLocation(CARLocationViewModel location, int policyPeriod = 12);

    Task<CARSaveResult> SaveAsync(CARAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct);
    Task<CARSaveResult> UpdateAsync(CARAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct);
}