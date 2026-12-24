namespace ArronInsurance.Api.Services.Cyber;

public sealed class CyberQuotationConcurrencyException : Exception
{
    public CyberQuotationConcurrencyException()
        : base("This Cyber quotation was changed by another user. Reload it before saving your changes.")
    {
    }
}
