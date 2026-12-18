// Services/CPM/ICpmQuotationService.cs
using IAR.MVC10.DTOs.CPM;

namespace IAR.MVC10.Services.CPM;

/// <summary>
/// Business-logic contract for the CPM quotation list page.
/// </summary>
public interface ICpmQuotationService
{
    /// <summary>
    /// Loads one page of CPM quotation headers for the logged-in user.
    /// Equivalent to the old GetAllDetail() on first page load / reset.
    /// </summary>
    Task<CpmQuotationPagedDto> GetAllAsync(
        long loginId,
        int loginType,
        bool status,
        int page = 1,
        CancellationToken ct = default);

    /// <summary>
    /// Applies search filters and returns one page of matching header rows.
    /// Validates the request and resolves the correct SP flag value.
    /// </summary>
    Task<CpmQuotationSearchResultDto> SearchAsync(
        CpmQuotationSearchRequestDto request,
        long loginId,
        int loginType,
        bool status,
        CancellationToken ct = default);

    /// <summary>
    /// Returns the sub-detail rows for a given header quote id.
    /// </summary>
    Task<List<CpmQuotationDetailDto>> GetDetailByQuoteIdAsync(
        long quoteId,
        bool status,
        CancellationToken ct = default);

    /// <summary>
    /// Returns the most recent CPM_QuotationId for edit / print / slip redirects.
    /// </summary>
    Task<long?> GetLatestQuotationIdAsync(
        long quoteId,
        bool status,
        CancellationToken ct = default);

    /// <summary>Soft-deletes a CPM header record.</summary>
    Task DeleteHeaderAsync(long quoteId, CancellationToken ct = default);

    /// <summary>
    /// Soft-deletes one detail row; cascades to the orphaned header when no
    /// details remain (mirrors the ASPX btnDeleteDetail_Click logic).
    /// </summary>
    Task DeleteDetailAsync(
        long quotationId,
        long quoteId,
        bool status,
        CancellationToken ct = default);
}