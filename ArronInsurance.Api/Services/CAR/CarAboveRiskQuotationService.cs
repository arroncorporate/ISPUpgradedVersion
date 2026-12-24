using IAR.MVC10.Models.CAR;
using IAR.MVC10.Repositories.CAR;

namespace IAR.MVC10.Services.CAR;

public sealed class CarAboveRiskQuotationService : ICarAboveRiskQuotationService
{
    private readonly ICarAboveRiskQuotationRepository _repository;

    public CarAboveRiskQuotationService(ICarAboveRiskQuotationRepository repository)
    {
        _repository = repository;
    }

    // ── List ─────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<CarAboveRiskQuotationRow>> GetAllAsync(
        long loginId,
        int loginType,
        bool status,
        CancellationToken ct)
    {
        // Pull 1..100000 (effectively all) with LocationID=0 (All Locations),
        // matching the legacy ASPX default that shows every record for the user.
        return await _repository.GetAllAsync(loginId, loginType, status, 1, 100000, ct);
    }

    // ── Search ────────────────────────────────────────────────────────────────

    public async Task<(bool Success, string Error, IReadOnlyList<CarAboveRiskQuotationRow> Rows)> SearchAsync(
        CarAboveRiskQuotationListViewModel model,
        long loginId,
        int loginType,
        bool status,
        CancellationToken ct)
    {
        var combine = model.CombineFilters;
        var useMonth = combine || string.Equals(model.SearchMode, "Month", StringComparison.OrdinalIgnoreCase);
        var useName  = combine || string.Equals(model.SearchMode, "Name",  StringComparison.OrdinalIgnoreCase);
        var useDate  = combine || string.Equals(model.SearchMode, "Date",  StringComparison.OrdinalIgnoreCase);

        if (!combine && !useMonth && !useName && !useDate)
            return (false, "Please select a filter option to search.", []);

        // Validate inputs before hitting the DB.
        if (useMonth && model.Month <= 0)
            return (false, "Please select a month.", []);

        if (useName && string.IsNullOrWhiteSpace(model.Name))
            return (false, "Please enter a name to search.", []);

        if (useDate)
        {
            var date = CarAboveRiskQuotationListViewModel.ParseLegacyDate(model.GenerateDate);
            if (!date.HasValue)
                return (false, "Please enter a valid date (dd/mm/yyyy).", []);
        }

        // Fetch all rows then filter in-memory (same approach as EAR; CAR has no dedicated
        // filter SP in the MVC migration — the legacy sp_get_Filtered_CAR_Above is replaced
        // by in-memory filtering on the full dataset, identical to EAR's SearchAsync).
        var rows = await GetAllAsync(loginId, loginType, status, ct);
        IEnumerable<CarAboveRiskQuotationRow> filtered = rows;

        if (useMonth)
        {
            filtered = filtered.Where(x =>
                x.Car_Cdate.HasValue &&
                x.Car_Cdate.Value.Month == model.Month &&
                x.Car_Cdate.Value.Year  == model.Year);
        }

        if (useName)
        {
            var name = model.Name.Trim();
            filtered = filtered.Where(x =>
                (x.CAR_NameofInsured ?? string.Empty)
                    .IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        if (useDate)
        {
            var date = CarAboveRiskQuotationListViewModel.ParseLegacyDate(model.GenerateDate)!.Value;
            filtered = filtered.Where(x =>
                x.Car_Cdate.HasValue &&
                x.Car_Cdate.Value.Date == date.Date);
        }

        return (true, string.Empty, filtered.ToList());
    }

    // ── Latest QuotationID ────────────────────────────────────────────────────

    public Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct) =>
        _repository.GetLatestQuotationIdAsync(quoteId, status, ct);

    // ── Delete ────────────────────────────────────────────────────────────────

    public Task DeleteQuotationAsync(long quoteId, CancellationToken ct) =>
        _repository.DeleteQuotationAsync(quoteId, ct);
}
