using IAR.MVC10.Models.Utilities;

namespace IAR.MVC10.Repositories.Utilities;

public interface IUtilitiesIndustrialRepository
{
    Task BindLookupsAsync(UtilitiesIndustrialPremiumCalcViewModel model, CancellationToken ct);
    Task<UtilitiesIndustrialPremiumCalcViewModel?> LoadAsync(long quotationId, long quoteId, CancellationToken ct);
    Task<long> SaveAsync(UtilitiesIndustrialPremiumCalcViewModel model, int loginId, int locationId, CancellationToken ct);
    Task UpdateAsync(UtilitiesIndustrialPremiumCalcViewModel model, int loginId, int locationId, CancellationToken ct);
    Task<IReadOnlyList<UtilitiesLookupItem>> GetDistrictsAsync(int stateId, CancellationToken ct);
    /// <summary>Risk rate (%) of an occupancy / risk description, or null when the SP returns no rate.</summary>
    Task<decimal?> GetBuildingRateAsync(long buildingTypeId, CancellationToken ct);
}
