//namespace ArronInsurance.Api.DTOs.CGL
//{
//    public class CglRfqAssignmentRequest
//    {
//        public int QuoteId { get; set; }

//        public int QuotationId { get; set; }

//        public long CompanyId { get; set; }

//        public string? ProductCode { get; set; } = "CGL";

//        public List<long> RecipientLoginIds { get; set; } = new();
//    }
//}



namespace ArronInsurance.Api.DTOs.CGL
{
    public class CglRfqAssignmentRequest
    {
        public long QuoteId { get; set; }

        public long QuotationId { get; set; }

        public long CompanyId { get; set; }

        public string? ProductCode { get; set; } = "CGL";

        public List<long> RecipientLoginIds { get; set; } = new();
    }
}
