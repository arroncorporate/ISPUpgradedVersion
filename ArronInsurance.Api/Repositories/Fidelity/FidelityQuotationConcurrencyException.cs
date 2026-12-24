namespace ArronInsurance.Api.Repositories.Fidelity;

public sealed class FidelityQuotationConcurrencyException : Exception
{
    public FidelityQuotationConcurrencyException()
        : base("This Fidelity quotation was changed by another user. Reload it before updating.")
    {
    }
}
