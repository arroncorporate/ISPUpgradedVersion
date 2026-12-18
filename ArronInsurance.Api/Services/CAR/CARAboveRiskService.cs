using IAR.MVC10.Services.Engineering;
using IAR.MVC10.Models.CAR;
using IAR.MVC10.Repositories.CAR;

namespace IAR.MVC10.Services.CAR;

/// <summary>
/// Thin service layer: validates, then delegates to the repository.
/// Keeps all database logic in the repository (mirrors EAR pattern).
/// </summary>
public sealed class CARAboveRiskService : ICARAboveRiskService
{
    private readonly ICARAboveRiskRepository _repo;

    public CARAboveRiskService(ICARAboveRiskRepository repo) => _repo = repo;

    public Task<CARAboveRiskViewModel> LoadFormLookupsAsync(CancellationToken ct)
        => _repo.LoadFormLookupsAsync(ct);

    public Task<CARAboveRiskViewModel?> LoadAsync(long quoteId, long quotationId, int productId, CancellationToken ct)
        => _repo.LoadAsync(quoteId, quotationId, productId, ct);

    public Task<IReadOnlyList<LookupItem>> GetEntitiesAsync(CancellationToken ct)
        => _repo.GetEntitiesAsync(ct);

    public Task<IReadOnlyList<LookupItem>> GetCompanyCodesAsync(int entityId, CancellationToken ct)
        => _repo.GetCompanyCodesAsync(entityId, ct);

    public Task<IReadOnlyList<LookupItem>> GetStatesAsync(CancellationToken ct)
        => _repo.GetStatesAsync(ct);

    public Task<IReadOnlyList<LookupItem>> GetDistrictsAsync(int stateId, CancellationToken ct)
        => _repo.GetDistrictsAsync(stateId, ct);

    public Task<IReadOnlyList<LookupItem>> GetDescriptionHeadersAsync(CancellationToken ct)
        => _repo.GetDescriptionHeadersAsync(ct);

    public Task<IReadOnlyList<LookupItem>> GetDescriptionsByHeaderAsync(long headerId, CancellationToken ct)
        => _repo.GetDescriptionsByHeaderAsync(headerId, ct);

    public Task<CARLocationRateResult> GetLocationRatesAsync(
        string occupancy, int stateId, int districtId,
        string? inceptionDate, int policyMonths, CancellationToken ct)
        => _repo.GetLocationRatesAsync(occupancy, stateId, districtId, inceptionDate, policyMonths, ct);

    public CARLocationViewModel CalculateLocation(CARLocationViewModel location, int policyPeriod = 12)
        => _repo.CalculateLocation(location, policyPeriod);

    public async Task<CARSaveResult> SaveAsync(
        CARAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct)
    {
        var err = Validate(model);
        if (err != null) return new CARSaveResult { Success = false, Message = err };
        return await _repo.SaveAsync(model, loginId, locationId, ct);
    }

    public async Task<CARSaveResult> UpdateAsync(
        CARAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct)
    {
        if (model.QuoteId <= 0 || model.QuotationId <= 0)
            return new CARSaveResult { Success = false, Message = "QuoteId and QuotationId are required for update." };
        var err = Validate(model);
        if (err != null) return new CARSaveResult { Success = false, Message = err };
        return await _repo.UpdateAsync(model, loginId, locationId, ct);
    }

    private static string? Validate(CARAboveRiskViewModel m)
    {
        if (string.IsNullOrWhiteSpace(m.InsuredName))
            return "Insured Name is required.";
        if (m.InsuranceCompanyId <= 0)
            return "Insurance Company is required.";
        if (m.Locations.Count == 0)
            return "At least one location must be added before saving.";
        return null;
    }
}