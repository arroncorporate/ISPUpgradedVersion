using IAR.MVC10.Models.CAR;

namespace IAR.MVC10.Repositories.CAR;

public interface ICarAboveRiskQuotationRepository
{
    /// <summary>
    /// Fetches the full (unpaged) list of CAR Above quotations for the given user.
    /// Mirrors SP_Get_CAR_Above_Risk_Desc_Header_Master (paged 1..100000 = All).
    /// </summary>
    Task<IReadOnlyList<CarAboveRiskQuotationRow>> GetAllAsync(
        long loginId,
        int loginType,
        bool status,
        int startRow,
        int endRow,
        CancellationToken ct);

    /// <summary>
    /// Returns the latest (highest PK) QuotationID for the given QuoteID.
    /// Mirrors SP_Get_CAR_Above_Risk_Desc_Detail_ByQouteID.
    /// </summary>
    Task<long?> GetLatestQuotationIdAsync(
        long quoteId,
        bool status,
        CancellationToken ct);

    /// <summary>
    /// Hard-deletes the header record and all its quotation revisions.
    /// Mirrors SP_Delete_CAR_Above_Risk_Desc_Header_Master.
    /// </summary>
    Task DeleteQuotationAsync(long quoteId, CancellationToken ct);
}
