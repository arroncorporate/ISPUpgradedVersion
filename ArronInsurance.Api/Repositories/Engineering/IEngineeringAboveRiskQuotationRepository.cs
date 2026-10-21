using IAR.MVC10.Models.Engineering;

namespace IAR.MVC10.Repositories.Engineering;

public interface IEngineeringAboveRiskQuotationRepository
{
    Task<IReadOnlyList<EngineeringAboveRiskQuotationRow>> GetAllAsync(
        long loginId,
        int loginType,
        bool status,
        int startRow,
        int endRow,
        CancellationToken ct);

    Task<long?> GetLatestQuotationIdAsync(
        long quoteId,
        bool status,
        CancellationToken ct);

    Task DeleteQuotationAsync(long quoteId, CancellationToken ct);
}
