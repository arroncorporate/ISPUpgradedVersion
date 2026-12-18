using ArronInsurance.Api.DTOs.MBD;

namespace ArronInsurance.Api.Repositories.MBD;

/// <summary>Data access for the MBD quotation list (old MBD/View_MBD_Details.aspx).</summary>
public interface IMbdQuotationRepository
{
    /// <summary>SP_Get_MBD_Quotaqtion_Header_Master.</summary>
    Task<List<MbdQuotationHeaderDto>> GetAllAsync(
        long loginId, int loginType, bool status, int startRow, int endRow, CancellationToken ct = default);

    /// <summary>sp_get_Filtered_MBD.</summary>
    Task<List<MbdQuotationHeaderDto>> GetFilteredAsync(
        int flag, int month, int year, string name, DateTime fromDate, DateTime toDate,
        long loginId, int loginType, bool status, int startRow, int endRow, CancellationToken ct = default);

    /// <summary>sp_get_MBD_Quotation_ForCompare.</summary>
    Task<List<MbdQuotationDetailRowDto>> GetDetailByQuoteIdAsync(long quoteId, bool status, CancellationToken ct = default);

    Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct = default);

    /// <summary>SP_Delete_MBD_QuotationHeader_Master (soft delete, status = false).</summary>
    Task DeleteHeaderAsync(long quoteId, CancellationToken ct = default);

    /// <summary>SP_Delete_MBD_Quotation_master (soft delete, status = false).</summary>
    Task DeleteDetailAsync(long quotationId, CancellationToken ct = default);
}
