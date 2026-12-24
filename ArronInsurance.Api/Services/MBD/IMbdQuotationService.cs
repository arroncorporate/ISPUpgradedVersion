using ArronInsurance.Api.DTOs.MBD;

namespace ArronInsurance.Api.Services.MBD;

/// <summary>MBD quotation list (old MBD/View_MBD_Details.aspx) — mirrors ICpmQuotationService.</summary>
public interface IMbdQuotationService
{
    Task<MbdQuotationPagedDto> GetAllAsync(long loginId, int loginType, bool status, int page = 1, CancellationToken ct = default);

    Task<MbdQuotationSearchResultDto> SearchAsync(
        MbdQuotationSearchRequestDto req, long loginId, int loginType, bool status, CancellationToken ct = default);

    /// <summary>
    /// Detail rows for a header. As on the old page, a header with no remaining
    /// quotation rows is deleted (FillClientDetail → SP_Delete_MBD_QuotationHeader_Master).
    /// </summary>
    Task<List<MbdQuotationDetailRowDto>> GetDetailByQuoteIdAsync(long quoteId, bool status, CancellationToken ct = default);

    Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct = default);

    Task DeleteHeaderAsync(long quoteId, CancellationToken ct = default);

    /// <summary>Deletes one quotation; the header is removed too when it was the last one.</summary>
    Task DeleteDetailAsync(long quotationId, long quoteId, bool status, CancellationToken ct = default);
}
