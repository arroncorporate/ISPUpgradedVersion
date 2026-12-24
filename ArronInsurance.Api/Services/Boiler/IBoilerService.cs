using ArronInsurance.Api.DTOs.Boiler;

namespace ArronInsurance.Api.Services.Boiler;

public interface IBoilerService
{
    // ── Lookups ──────────────────────────────────────────────────────────
    Task<IReadOnlyList<BoilerDescriptionDto>> GetDescriptionsAsync();
    Task<BoilerDescriptionDto?> GetDescriptionRatesAsync(string description);
    Task<IReadOnlyList<BoilerAddonDto>> GetAddonsAsync();
    Task<BoilerServiceTaxDto> GetServiceTaxAsync(DateTime inceptionDate);

    // ── Premium ──────────────────────────────────────────────────────────
    /// <summary>
    /// Old Boiler_Risk_Calc_Master.aspx.cs calculation, applied to the given rows:
    /// category premiums, add-on rates / premiums (calculateAddonPremium) and PremiumCalculation().
    /// The lists are updated in place with the computed rates and premiums.
    /// </summary>
    Task<BoilerPremiumSummaryDto> CalculateAsync(List<BoilerCategoryRowDto> categories,
                                                 List<BoilerAddonSaveDto> addons,
                                                 decimal discountPercent,
                                                 decimal serviceTaxRate);

    // ── Duplicate check ──────────────────────────────────────────────────
    Task<IReadOnlyList<BoilerDuplicateRowDto>> CheckDuplicationAsync(BoilerDuplicateCheckRequest req);

    // ── CRUD ─────────────────────────────────────────────────────────────
    Task<BoilerQuotationDetailDto?> GetQuotationAsync(long quotationId);
    Task<BoilerSaveResult> SaveQuotationAsync(SaveBoilerQuotationRequest req, int locationId, long loginId, int loginType);
    Task<BoilerSaveResult> UpdateQuotationAsync(SaveBoilerQuotationRequest req, long loginId, int loginType);

    // ── Slip ─────────────────────────────────────────────────────────────
    Task MarkSlipGeneratedAsync(long quotationId);
}
