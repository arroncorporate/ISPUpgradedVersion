using ArronInsurance.Api.DTOs;

namespace ArronInsurance.Api.Services;

/// <summary>
/// Assembles the SAT "Generate Slip" view model (quotation + resolved clause names)
/// used by the export and email endpoints. Deliberately isolated from ISatService —
/// I did not have that interface's source file, so rather than risk a compile break
/// editing it blindly, this new service composes the slip purely from ISatService's
/// already-public GetQuotationAsync / GetClausesAsync methods.
/// </summary>
public interface ISatSlipService
{
    Task<SatSlipResponse?> GetSlipAsync(long quotationId);

    /// <summary>Add To Compare: insurer responses of the SAT RFQ (one entry per insurance company).</summary>
    Task<IReadOnlyList<SatRfqComparisonCompanyDto>> GetRfqComparisonAsync(long quotationId);
}