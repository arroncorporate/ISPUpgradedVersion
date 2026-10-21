using IAR.MVC10.Models.Engineering;

namespace IAR.MVC10.Services.Engineering;

public interface IEngineeringAboveRiskQuotationService
{
    Task<IReadOnlyList<EngineeringAboveRiskQuotationRow>> GetAllAsync(
        long loginId,
        int loginType,
        bool status,
        CancellationToken ct);

    Task<(bool Success, string Error, IReadOnlyList<EngineeringAboveRiskQuotationRow> Rows)> SearchAsync(
        EngineeringAboveRiskQuotationListViewModel model,
        long loginId,
        int loginType,
        bool status,
        CancellationToken ct);

    Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct);

    Task DeleteQuotationAsync(long quoteId, CancellationToken ct);
}
