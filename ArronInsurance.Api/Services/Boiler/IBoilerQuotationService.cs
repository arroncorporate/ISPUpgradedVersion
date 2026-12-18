using ArronInsurance.Api.DTOs.Boiler;

namespace ArronInsurance.Api.Services.Boiler;

/// <summary>Boiler quotation list (old Boiler/View_Boiler_Risk_Calc.aspx) — mirrors ICpmQuotationService.</summary>
public interface IBoilerQuotationService
{
    Task<BoilerQuotationPagedDto> GetAllAsync(long loginId, int loginType, bool status, int page = 1, CancellationToken ct = default);

    Task<BoilerQuotationSearchResultDto> SearchAsync(
        BoilerQuotationSearchRequestDto req, long loginId, int loginType, bool status, CancellationToken ct = default);

    /// <summary>
    /// Detail rows for a header. As on the old page, a header with no remaining
    /// quotation rows is deleted (FillClientDetail → SP_Delete_Boiler_Risk_Desc_Header_Master).
    /// </summary>
    Task<List<BoilerQuotationDetailRowDto>> GetDetailByQuoteIdAsync(long quoteId, bool status, CancellationToken ct = default);

    Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct = default);

    Task DeleteHeaderAsync(long quoteId, CancellationToken ct = default);

    /// <summary>Deletes one quotation; the header is removed too when it was the last one.</summary>
    Task DeleteDetailAsync(long quotationId, long quoteId, bool status, CancellationToken ct = default);
}
