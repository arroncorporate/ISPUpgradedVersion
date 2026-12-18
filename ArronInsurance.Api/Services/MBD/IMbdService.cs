using ArronInsurance.Api.DTOs.MBD;

namespace ArronInsurance.Api.Services.MBD;

public interface IMbdService
{
    // ── Lookups ──────────────────────────────────────────────────────────
    Task<IReadOnlyList<MbdDescriptionDto>> GetDescriptionsAsync();
    Task<IReadOnlyList<MbdAddonDto>> GetAddonsAsync();
    Task<MbdServiceTaxDto> GetServiceTaxAsync(DateTime inceptionDate);

    // ── Excel template / upload ──────────────────────────────────────────
    Task<byte[]> BuildDescriptionTemplateAsync();
    Task<MbdUploadResultDto> ParseDescriptionUploadAsync(Stream excelStream);

    // ── Premium ──────────────────────────────────────────────────────────
    /// <summary>Old MBD.aspx.cs calculateNetPremium(), applied to the request's rows and add-ons.</summary>
    MbdPremiumSummaryDto CalculatePremium(IReadOnlyList<MbdRiskRowDto> rows,
                                          IReadOnlyList<MbdAddonSaveDto> addons,
                                          decimal discountPercent,
                                          decimal serviceTaxRate);

    // ── CRUD ─────────────────────────────────────────────────────────────
    Task<IReadOnlyList<MbdQuoteHeaderDto>> GetQuotesAsync(int locationId);
    Task<MbdQuotationDetailDto?> GetQuotationAsync(long quotationId);
    Task<MbdSaveResult> SaveQuotationAsync(SaveMbdQuotationRequest req, int locationId, long loginId);
    Task<MbdSaveResult> UpdateQuotationAsync(SaveMbdQuotationRequest req, long loginId);

    // ── Slip ─────────────────────────────────────────────────────────────
    Task MarkSlipGeneratedAsync(long quotationId);
}
