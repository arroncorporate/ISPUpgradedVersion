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


/// <summary>One item-wise answer of an insurance company (clause / term) in the comparison page.</summary>
public sealed class SatRfqComparisonDetailDto
{
    public string SectionCode { get; set; } = "";      // SAT_CLAUSE ...
    public string ItemKey { get; set; } = "";          // CLAUSE_1, CLAUSE_2 ...
    public string ItemDescription { get; set; } = "";
    public bool? Agreed { get; set; }                  // null = not answered
    public string Remark { get; set; } = "";
}

/// <summary>One insurance company column of the SAT comparison page (Add To Compare).</summary>
public sealed class SatRfqComparisonCompanyDto
{
    public int CompanyId { get; set; }                 // Ins_CompanyId (name is resolved by the page from /api/insurance-company-rfq/companies)
    public string CompanyName { get; set; } = "";
    public long AssignmentId { get; set; }
    public long ResponseId { get; set; }               // 0 = no response yet
    public string ResponseStatus { get; set; } = "";
    public DateTime? SentDate { get; set; }
    public DateTime? ResponseDate { get; set; }
    public string RecipientEmails { get; set; } = "";
    public string PremiumInclGst { get; set; } = "";
    public string Capacity { get; set; } = "";
    public string OverallRemark { get; set; } = "";
    public Dictionary<string, string> Fields { get; set; } = new(StringComparer.OrdinalIgnoreCase);   // every saved response field
    public List<SatRfqComparisonDetailDto> Details { get; set; } = new();
}