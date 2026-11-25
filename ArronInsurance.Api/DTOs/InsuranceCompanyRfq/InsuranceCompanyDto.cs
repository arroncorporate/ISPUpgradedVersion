namespace ArronInsurance.Api.DTOs.InsuranceCompanyRfq
{
    public class InsuranceCompanyDto
    {
        public long CompanyId { get; set; }
        public string CompanyName { get; set; } = string.Empty;
        public string? CompanyShortName { get; set; }
    }
}
