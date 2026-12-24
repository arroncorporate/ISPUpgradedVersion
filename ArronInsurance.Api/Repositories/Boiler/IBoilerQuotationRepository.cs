using ArronInsurance.Api.DTOs.Boiler;

namespace ArronInsurance.Api.Repositories.Boiler;

/// <summary>Data access for the Boiler quotation list (old Boiler/View_Boiler_Risk_Calc.aspx).</summary>
public interface IBoilerQuotationRepository
{
    /// <summary>SP_Get_Boiler_Risk_Desc_Header_Master.</summary>
    Task<List<BoilerQuotationHeaderDto>> GetAllAsync(
        long loginId, int loginType, bool status, int startRow, int endRow, CancellationToken ct = default);

    /// <summary>sp_get_Filtered_Boiler.</summary>
    Task<List<BoilerQuotationHeaderDto>> GetFilteredAsync(
        int flag, int month, int year, string name, DateTime fromDate, DateTime toDate,
        long loginId, int loginType, bool status, int startRow, int endRow, CancellationToken ct = default);

    /// <summary>SP_Get_Boiler_Risk_Desc_Detail_ByQouteID.</summary>
    Task<List<BoilerQuotationDetailRowDto>> GetDetailByQuoteIdAsync(long quoteId, bool status, CancellationToken ct = default);

    Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct = default);

    /// <summary>SP_Delete_Boiler_Risk_Desc_Header_Master (soft delete, status = false).</summary>
    Task DeleteHeaderAsync(long quoteId, CancellationToken ct = default);

    /// <summary>SP_Delete_Boiler_Risk_Desc_Calc_Master (soft delete, status = false).</summary>
    Task DeleteDetailAsync(long quotationId, CancellationToken ct = default);
}
