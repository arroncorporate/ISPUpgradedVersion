namespace ArronInsurance.Api.DTOs.InsuranceCompanyRfq
{
    public class InsuranceCompanyRecipientDto
    {
        public long LoginId { get; set; }
        public string? UserName { get; set; }
        public string Email { get; set; } = string.Empty;
        public string? PortalUrl { get; set; }

        public string? LoginPassword { get; set; }

    }
}
