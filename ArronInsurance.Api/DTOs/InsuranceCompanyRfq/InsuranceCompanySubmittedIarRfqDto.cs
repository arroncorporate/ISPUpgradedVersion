
namespace ArronInsurance.Api.DTOs.InsuranceCompanyRfq
{
    public class InsuranceCompanySubmittedIarRfqDto
    {
        public long AssignmentId { get; set; }
        public long ResponseId { get; set; }
        public long QuoteId { get; set; }
        public long QuotationId { get; set; }

        public string ProductCode { get; set; } = "IAR";
        public string? QuoteNumber { get; set; }
        public string? InsuredName { get; set; }
        public string? Period { get; set; }
        public string? SumInsured { get; set; }
        public DateTime? SubmittedDate { get; set; }
        public DateTime? SentDate { get; set; }
        public string ResponseStatus { get; set; } = "Submitted";
        public string? OverallRemark { get; set; }

        public List<InsuranceCompanyRfqResponseDetailDto>
            Details
        { get; set; } = new();

        public List<InsuranceCompanyRfqResponseFieldDto>
            Fields
        { get; set; } = new();
    }
}
