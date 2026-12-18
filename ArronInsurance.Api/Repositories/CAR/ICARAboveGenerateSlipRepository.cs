using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ArronInsurance.Api.Models.CAR;
using ArronInsurance.Api.Models.Common;

namespace ArronInsurance.Api.Repositories.CAR;

/// <summary>
/// Repository interface for the CAR (Contractors All Risk) Above Risk Generate Slip page.
/// Mirrors IEngineeringAboveGenerateSlipRepository but is kept separate so EAR data
/// access is never affected by CAR changes.
/// </summary>
public interface ICARAboveGenerateSlipRepository
{
    /// <summary>Loads the full slip view-model for the given CAR quotation.</summary>
    Task<CARAboveGenerateSlipViewModel?> GetAsync(
        long quoteId,
        long quotationId,
        int  productId,
        CancellationToken ct);

    /// <summary>Marks the CAR quotation's Generate-Slip as generated.</summary>
    Task MarkGeneratedAsync(long quoteId, long quotationId, CancellationToken ct);

    /// <summary>Returns a {StateId → StateName} lookup for all states.</summary>
    Task<IReadOnlyDictionary<int, string>> GetStateNamesAsync(CancellationToken ct);

    /// <summary>Auto-complete search for email recipients (shared SP).</summary>
    Task<IReadOnlyList<EmailRecipientViewModel>> SearchEmailRecipientsAsync(
        string searchTerm,
        CancellationToken ct);
}
