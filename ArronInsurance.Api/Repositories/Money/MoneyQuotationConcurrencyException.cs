namespace ArronInsurance.Api.Repositories.Money;

public sealed class MoneyQuotationConcurrencyException : Exception
{
    public MoneyQuotationConcurrencyException()
        : base("This Money quotation was changed by another user. Reload it before updating.")
    {
    }
}
