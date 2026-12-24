using IAR.MVC10.Models.CAR;

namespace IAR.MVC10.Services.CAR;

public interface ICarAboveRiskQuotationService
{
    /// <summary>Returns all CAR Above quotations visible to the given user (no server paging).</summary>
    Task<IReadOnlyList<CarAboveRiskQuotationRow>> GetAllAsync(
        long loginId,
        int loginType,
        bool status,
        CancellationToken ct);

    /// <summary>
    /// Applies the same Month / Name / Date (or combined) filters as the legacy ASPX search
    /// and returns the matching rows.
    /// </summary>
    Task<(bool Success, string Error, IReadOnlyList<CarAboveRiskQuotationRow> Rows)> SearchAsync(
        CarAboveRiskQuotationListViewModel model,
        long loginId,
        int loginType,
        bool status,
        CancellationToken ct);

    /// <summary>
    /// Returns the PK_Above_QuotationID of the most recent revision for the given QuoteID,
    /// or null if no detail record exists yet (the header was saved but no premium calc saved).
    /// </summary>
    Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct);

    /// <summary>Deletes the header record and all its quotation revisions.</summary>
    Task DeleteQuotationAsync(long quoteId, CancellationToken ct);
}
