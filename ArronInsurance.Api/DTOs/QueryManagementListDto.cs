namespace ArronInsurance.Api.DTOs.InsuranceCompanyRfq;

public sealed class QueryManagementListDto
{
    public long QueryId { get; set; }
    public long AssignmentId { get; set; }
    public long ResponseId { get; set; }
    public string ProductCode { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Status { get; set; } = "";
    public int CreatedByLoginId { get; set; }
    public string CreatedByType { get; set; } = "";
    public DateTime CreatedDate { get; set; }
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public int InsuranceCompanyId { get; set; }
    public string InsuranceCompanyName { get; set; } = "";
    public string RfqNumber { get; set; } = "";
}
