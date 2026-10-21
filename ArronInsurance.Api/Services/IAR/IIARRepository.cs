using IAR.MVC10.Models.IAR;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IAR.MVC10.Services.IAR;

public interface IIARRepository
{
    Task<IarPremiumCalcViewModel> LoadAsync(
        long quotationId,
        long quoteId,
        CancellationToken ct);

    Task BindLookupsAsync(
        IarPremiumCalcViewModel model,
        CancellationToken ct);

    Task<IarPremiumCalcViewModel> PreparePostbackModelAsync(
        IarPremiumCalcViewModel model,
        CancellationToken ct);

    Task LoadDistrictsAsync(
        IarPremiumCalcViewModel model,
        int stateId,
        CancellationToken ct);

    Task<IReadOnlyList<SelectListItem>> GetCompanyCodesAsync(
        int entityId,
        CancellationToken ct);

    Task<long> SaveAsync(
        IarPremiumCalcViewModel model,
        long loginId,
        int locationId,
        CancellationToken ct);

    Task<long> UpdateAsync(
        IarPremiumCalcViewModel model,
        long quoteId,
        long quotationId,
        long loginId,
        int locationId,
        CancellationToken ct);

    Task<object> GetLocationRatesAsync(
        string occupancyId,
        string inceptionDate,
        int countryId,
        int stateId,
        int districtId,
        CancellationToken ct);
}
