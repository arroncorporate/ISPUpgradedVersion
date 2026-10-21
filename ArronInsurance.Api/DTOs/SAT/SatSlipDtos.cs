using System.ComponentModel.DataAnnotations;

namespace ArronInsurance.Api.DTOs;

/// <summary>Saved SAT quotation data formatted for the Generate Slip page/export/email.</summary>
public sealed record SatSlipResponse(SatQuotationDetailDto Quote, IReadOnlyList<string> Clauses);

/// <summary>Request to email the Excel/PDF copy of a SAT slip.</summary>
public sealed record SatSlipEmailRequest
{
    [Required, StringLength(4000)]
    public required string To { get; init; }

    [StringLength(1000)]
    public string Cc { get; init; } = "";

    [StringLength(200)]
    public string? Subject { get; init; }

    [StringLength(10000)]
    public string? Message { get; init; }
}

/// <summary>Confirms successful delivery of a SAT slip email.</summary>
public sealed record SatSlipEmailResponse(string Message);

/// <summary>An active email recipient returned by the shared EmailMaster directory search.</summary>
public sealed record SatEmailRecipientDto(string EmailAddress, string GroupName, string DisplayName);