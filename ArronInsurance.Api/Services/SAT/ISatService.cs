using ArronInsurance.Api.DTOs;

namespace ArronInsurance.Api.Services;

/// <summary>
/// Defines all operations for the Stand-Alone Terrorism (SAT)
/// premium-calculation module.
/// Follows the same interface pattern as <see cref="ICommonLookupService"/>.
/// </summary>
public interface ISatService
{
    // ── Look-ups (SAT-specific only; shared lookups go via ICommonLookupService) ──

    /// <summary>Returns all ListedEntityMaster rows ordered by name.</summary>
    Task<IReadOnlyList<EntityMasterDto>> GetEntityMastersAsync();

    /// <summary>Returns company codes that belong to a given entity.</summary>
    Task<IReadOnlyList<CompanyCodeDto>> GetCompanyCodesAsync(int entityId);

    /// <summary>
    /// Resolves selected co-codes to a combined insured name and the list of
    /// distinct insured names used to populate the Annexure insured dropdown.
    /// </summary>
    Task<(string InsuredName, IReadOnlyList<string> InsuredNames)>
        ResolveInsuredNamesAsync(int entityId, IReadOnlyList<string> coCodes);

    /// <summary>
    /// Returns insurance companies filtered by the exclusion list defined in
    /// the legacy ASPX (life, adani, health, uiic, united india, hdfc general,
    /// testing company), ordered by name.
    /// NOTE: prefer <see cref="ICommonLookupService.GetInsuranceCompaniesAsync"/>
    /// for the shared lookup; this method applies the SAT-specific filter on top.
    /// </summary>
    Task<IReadOnlyList<InsuranceCompanyDto>> GetInsuranceCompaniesAsync();

    /// <summary>Returns all SAT clauses for the checkbox list.</summary>
    Task<IReadOnlyList<SatClauseDto>> GetClausesAsync();

    // ── Quotation ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// Returns all SAT quotation header rows for the View SAT Quotations
    /// list/search page. Filtering (by month, insured name, created date) is
    /// applied client-side, matching the CGL list page pattern.
    /// </summary>
    Task<IReadOnlyList<SatQuoteListItemDto>> GetQuotesAsync(long loginId);

    /// <summary>
    /// Loads an existing SAT quotation (master + annexure rows).
    /// Returns <see langword="null"/> when the quotation does not exist.
    /// </summary>
    Task<SatQuotationDetailDto?> GetQuotationAsync(long quotationId);

    /// <summary>
    /// Deletes a SAT quotation. Returns <see langword="false"/> when the
    /// quotation does not exist.
    /// </summary>
    Task<bool> DeleteQuoteAsync(long quotationId);

    /// <summary>
    /// Creates or updates a SAT quotation together with its full set of
    /// annexure rows (delete-all + re-insert, matching the legacy ASPX pattern).
    /// </summary>
    Task<SaveSatQuotationResponse> SaveQuotationAsync(
        SaveSatQuotationRequest request,
        long? locationId,
        long? loginId,
        string? loginName);

    // ── Document generation markers ────────────────────────────────────────────────

    /// <summary>Stamps SAT_Quotation_Master.SlipGeneratedOn.</summary>
    Task MarkSlipGeneratedAsync(long quotationId);

    /// <summary>Stamps SAT_Quotation_Master.PlacementGeneratedOn.</summary>
    Task MarkPlacementGeneratedAsync(long quotationId);
}
