using IAR.MVC10.Models.Engineering;
using IAR.MVC10.Repositories.Engineering;

namespace IAR.MVC10.Services.Engineering;

public sealed class EngineeringAboveRiskQuotationService : IEngineeringAboveRiskQuotationService
{
    private readonly IEngineeringAboveRiskQuotationRepository _repository;

    public EngineeringAboveRiskQuotationService(IEngineeringAboveRiskQuotationRepository repository)
    {
        _repository = repository;
    }

    public async Task<IReadOnlyList<EngineeringAboveRiskQuotationRow>> GetAllAsync(
        long loginId,
        int loginType,
        bool status,
        CancellationToken ct)
    {
        // Preserve the legacy SP call range: 1..100000, LocationID=0 (All Location).
        return await _repository.GetAllAsync(loginId, loginType, status, 1, 100000, ct);
    }

    public async Task<(bool Success, string Error, IReadOnlyList<EngineeringAboveRiskQuotationRow> Rows)> SearchAsync(
        EngineeringAboveRiskQuotationListViewModel model,
        long loginId,
        int loginType,
        bool status,
        CancellationToken ct)
    {
        var combine = model.CombineFilters;
        var useMonth = combine || string.Equals(model.SearchMode, "Month", StringComparison.OrdinalIgnoreCase);
        var useName = combine || string.Equals(model.SearchMode, "Name", StringComparison.OrdinalIgnoreCase);
        var useDate = combine || string.Equals(model.SearchMode, "Date", StringComparison.OrdinalIgnoreCase);

        if (!combine && !useMonth && !useName && !useDate)
            return (false, "Please select a filter option to search.", []);

        var rows = await GetAllAsync(loginId, loginType, status, ct);
        IEnumerable<EngineeringAboveRiskQuotationRow> filtered = rows;

        if (useMonth)
        {
            if (model.Month <= 0)
                return (false, "Please select a month.", []);

            filtered = filtered.Where(x =>
                x.Ear_Cdate.HasValue &&
                x.Ear_Cdate.Value.Month == model.Month &&
                x.Ear_Cdate.Value.Year == model.Year);
        }

        if (useName)
        {
            var name = (model.Name ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
                return (false, "Please enter a name to search.", []);

            filtered = filtered.Where(x =>
                (x.Ear_NameOfInsured ?? string.Empty)
                    .IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        if (useDate)
        {
            var date = EngineeringAboveRiskQuotationListViewModel.ParseLegacyDate(model.GenerateDate);
            if (!date.HasValue)
                return (false, "Please enter a valid date (dd/mm/yyyy).", []);

            filtered = filtered.Where(x =>
                x.Ear_Cdate.HasValue &&
                x.Ear_Cdate.Value.Date == date.Value.Date);
        }

        return (true, string.Empty, filtered.ToList());
    }

    public Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct) =>
        _repository.GetLatestQuotationIdAsync(quoteId, status, ct);

    public Task DeleteQuotationAsync(long quoteId, CancellationToken ct) =>
        _repository.DeleteQuotationAsync(quoteId, ct);
}
