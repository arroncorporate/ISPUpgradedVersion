
using System.ComponentModel.DataAnnotations;

namespace ArronInsurance.Api.DTOs.InsuranceCompanyRfq;

public sealed class InsuranceCompanyRfqAssignmentRequest
{
    [Range(1, long.MaxValue)]
    public long QuoteId { get; set; }

    [Range(1, long.MaxValue)]
    public long QuotationId { get; set; }

    [Range(1, long.MaxValue)]
    public long CompanyId { get; set; }

    [Required]
    [RegularExpression("^(CGL|IAR|EAR|SAT|MARINE|PEEI)$")]
    public string ProductCode { get; set; } = string.Empty;

    [Required]
    [MinLength(1)]
    public List<long> RecipientLoginIds { get; set; } = new();
}
