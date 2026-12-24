// Repositories/CPM/ICpmQuotationRepository.cs
using IAR.MVC10.DTOs.CPM;

namespace IAR.MVC10.Repositories.CPM;

/// <summary>
/// Data-access contract for CPM quotation list operations.
/// Thin wrapper around the existing stored procedures; no business logic here.
/// </summary>
public interface ICpmQuotationRepository
{
    /// <summary>
    /// Calls sp_getAll_CPM_QuotationHeader.
    /// @StartRow / @EndRow drive server-side pagination.
    /// LocationID is always 0 (location filter removed per requirements).
    /// </summary>
    Task<List<CpmQuotationHeaderDto>> GetAllAsync(
        long loginId,
        int loginType,
        bool status,
        int startRow,
        int endRow,
        CancellationToken ct = default);

    /// <summary>
    /// Calls sp_get_Filtered_CPM.
    /// <para>flag: 1=Month+Year, 2=Name, 3=Date, 4=Combined, 5=YearOnly</para>
    /// LocationID is always 0 (location filter removed per requirements).
    /// </summary>
    Task<List<CpmQuotationHeaderDto>> GetFilteredAsync(
        int flag,
        int month,
        int year,
        string name,
        DateTime fromDate,
        DateTime toDate,
        long loginId,
        int loginType,
        bool status,
        int startRow,
        int endRow,
        CancellationToken ct = default);

    /// <summary>
    /// Calls sp_get_CPM_Quotation_master_byQuoteId.
    /// Returns the detail rows for a single header quote.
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

    /// <summary>
    /// Calls SP_Delete_CPM_QuotationHeader_Master (soft-delete header).
    /// </summary>
    Task DeleteHeaderAsync(long quoteId, CancellationToken ct = default);

    /// <summary>
    /// Calls SP_Delete_CPM_Quotation_Master (soft-delete detail row).
    /// </summary>
    Task DeleteDetailAsync(long quotationId, CancellationToken ct = default);
}