namespace ArronInsurance.Api.DTOs.CGL
{
    public class CglInsuranceCompanyRfqDto
    {
        public CglQuoteResponse Quote { get; init; } = default!;

        public DateTime? SentDate { get; init; }

        public long AssignmentId { get; init; }

        public string Status { get; init; } = "Sent";

    }
}
