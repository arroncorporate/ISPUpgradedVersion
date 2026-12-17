
namespace ArronInsurance.Api.DTOs.InsuranceCompanyRfq
{
    //public class InsuranceCompanyRfqDto
    //{
    //    public long AssignmentId { get; init; }

    //    public long QuoteId { get; init; }

    //    public long QuotationId { get; init; }

    //    public string ProductCode { get; init; } = "";

    //    public DateTime? SentDate { get; init; }

    //    public string Status { get; init; } = "Sent";
    //}


        public class InsuranceCompanyRfqDto
        {
            public long AssignmentId { get; init; }

            public long QuoteId { get; init; }

            public long QuotationId { get; init; }

            public string ProductCode { get; init; } = "";

            public DateTime? SentDate { get; init; }

            public string Status { get; init; } = "Sent";

            // Additional quotation details
            public string QuoteNumber { get; init; } = "";

            public string InsuredName { get; init; } = "";

            public string Period { get; init; } = "";

            public string SumInsured { get; init; } = "";
        }


    public sealed class QueryAttachmentUploadRequest
    {
        public long MessageId { get; set; }

        public List<IFormFile> Files { get; set; } = new();
    }
}
