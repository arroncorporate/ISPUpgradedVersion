namespace ArronInsurance.Api.DTOs
{
    public class InsuranceCompanyLoginRequest
    {
        public string Username { get; set; } = string.Empty;

        public string Password { get; set; } = string.Empty;

        public long InsCompanyId { get; set; }

    }
}
