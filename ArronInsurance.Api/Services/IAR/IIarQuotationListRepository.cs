using IAR.MVC10.Models.IAR;

namespace IAR.MVC10.Services.IAR;

public interface IIarQuotationListRepository
{
    Task<IReadOnlyList<IarQuotationListRow>> GetAllAsync(
        long loginId, int loginType, bool status, int startRow, int endRow,
        int locationId, CancellationToken ct);

    Task<IReadOnlyList<IarQuotationListRow>> GetFilteredAsync(
        int flag, int month, int year, string name,
        DateTime fromDate, DateTime toDate,
        long loginId, int loginType, bool status,
        int startRow, int endRow, int locationId, CancellationToken ct);

    Task<IReadOnlyList<IarQuotationDetailRow>> GetDetailsAsync(
        long quoteId, bool status, CancellationToken ct);

    Task DeleteQuotationAsync(long quoteId, CancellationToken ct);
    Task DeleteQuotationDetailAsync(long quotationId, CancellationToken ct);
    Task<IReadOnlyList<SelectLocationRow>> GetLocationsAsync(CancellationToken ct);
}

public sealed class SelectLocationRow
{
    public int PK_LocatioID { get; set; }
    public string Location_Name { get; set; } = "";
}
