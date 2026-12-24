using ArronInsurance.Api.DTOs.Money;
using ArronInsurance.Api.Repositories.Money;
using ArronInsurance.Api.Services;

namespace ArronInsurance.Api.Services.Money;

public sealed class MoneyQuotationService : IMoneyQuotationService
{
    private const decimal MaximumStoredAmount = 99999999999999999.99m;
    private readonly IMoneyQuotationRepository _repository;
    private readonly ICommonLookupService _commonLookupService;

    public MoneyQuotationService(
        IMoneyQuotationRepository repository,
        ICommonLookupService commonLookupService)
    {
        _repository = repository;
        _commonLookupService = commonLookupService;
    }

    public async Task<MoneyQuotationSaveResponse> CreateAsync(
        MoneyQuotationSaveRequest request,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateRequest(request, accessContext);
        await ValidateInsuranceCompanyAsync(request.InsuranceCompanyId, cancellationToken);
        return await _repository.CreateAsync(request, accessContext, cancellationToken);
    }

    public async Task<MoneyQuotationSaveResponse?> UpdateAsync(
        long quoteId,
        long quotationId,
        MoneyQuotationSaveRequest request,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, quotationId, accessContext);
        ValidateRequest(request, accessContext);
        await ValidateInsuranceCompanyAsync(request.InsuranceCompanyId, cancellationToken);
        return await _repository.UpdateAsync(
            quoteId, quotationId, request, accessContext, cancellationToken);
    }

    public Task<MoneyQuotationDetails?> GetAsync(
        long quoteId,
        long quotationId,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, quotationId, accessContext);
        return _repository.GetAsync(quoteId, quotationId, accessContext, cancellationToken);
    }

    public async Task<MoneyQuotationListPage> GetListAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        DateOnly? generatedFrom,
        DateOnly? generatedTo,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateAccessContext(accessContext);
        if (page < 1)
            throw new ArgumentException("Page must be greater than zero.");
        if (pageSize is < 1 or > 200)
            throw new ArgumentException("Page size must be between 1 and 200.");
        if (search?.Length > 200)
            throw new ArgumentException("Search cannot exceed 200 characters.");
        if (!string.IsNullOrWhiteSpace(status) &&
            !new[] { "Draft", "Generated", "Archived" }.Contains(status, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Status must be Draft, Generated, or Archived.");
        if ((generatedFrom is null) != (generatedTo is null) ||
            (generatedFrom is not null && generatedFrom > generatedTo))
            throw new ArgumentException("A valid generate date range is required.");

        return await _repository.GetListAsync(
            page, pageSize, search, status, generatedFrom, generatedTo,
            accessContext, cancellationToken);
    }

    public Task<bool> ArchiveAsync(
        long quoteId,
        long quotationId,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, quotationId, accessContext);
        return _repository.ArchiveAsync(quoteId, quotationId, accessContext, cancellationToken);
    }

    public async Task<bool> MarkGeneratedAsync(
        long quoteId,
        long quotationId,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, quotationId, accessContext);
        var quote = await _repository.GetAsync(quoteId, quotationId, accessContext, cancellationToken);
        if (quote is null)
            return false;
        if (string.Equals(quote.Status, "Generated", StringComparison.Ordinal))
            return true;
        return await _repository.MarkGeneratedAsync(
            quoteId, quotationId, accessContext, cancellationToken);
    }

    private async Task ValidateInsuranceCompanyAsync(
        long insuranceCompanyId,
        CancellationToken cancellationToken)
    {
        var companies = await _commonLookupService.GetInsuranceCompaniesAsync(cancellationToken);
        if (!companies.Any(company => company.Id == insuranceCompanyId))
            throw new ArgumentException("Select a valid insurance company.");
    }

    private static void ValidateRequest(
        MoneyQuotationSaveRequest request,
        MoneyAccessContext accessContext)
    {
        ValidateAccessContext(accessContext);

        if (string.IsNullOrWhiteSpace(request.InsuredName) ||
            string.IsNullOrWhiteSpace(request.InsuredAddress) ||
            string.IsNullOrWhiteSpace(request.NatureOfWork) ||
            string.IsNullOrWhiteSpace(request.TollsCovered) ||
            string.IsNullOrWhiteSpace(request.RiskLocation))
            throw new ArgumentException(
                "Insured name, address, nature of work, tolls covered, and risk location are required.");
        if (request.InsuranceCompanyId <= 0)
            throw new ArgumentException("Insurance Company is required.");
        if (request.InceptionDate is null || request.ExpiryDate is null ||
            request.ExpiryDate.Value < request.InceptionDate.Value)
            throw new ArgumentException("Enter valid policy dates; expiry cannot be earlier than inception.");

        var amounts = new[]
        {
            request.SingleDayLimit, request.AnnualTransitLimit,
            request.SafeLimit, request.TillLimit
        };
        var rates = new[]
        {
            request.TransitRatePerThousand, request.SrccRatePerThousand,
            request.TerrorismRatePerThousand, request.SafeRatePercent, request.TillRatePercent
        };
        if (amounts.Any(value => value < 0) ||
            rates.Any(value => value < 0) ||
            rates.Take(3).Any(value => value > 9999.9999m) ||
            rates.Skip(3).Any(value => value > 100m))
            throw new ArgumentException("Limits or premium rates are outside the allowed range.");

        var premiums = new[]
        {
            Calculate(request.AnnualTransitLimit, request.TransitRatePerThousand, 1000m),
            Calculate(request.AnnualTransitLimit, request.SrccRatePerThousand, 1000m),
            Calculate(request.AnnualTransitLimit, request.TerrorismRatePerThousand, 1000m),
            Calculate(request.SafeLimit, request.SafeRatePercent, 100m),
            Calculate(request.TillLimit, request.TillRatePercent, 100m)
        };
        var total = premiums.Sum();
        var gst = decimal.Round(total * 0.18m, 2, MidpointRounding.AwayFromZero);
        if (amounts.Append(total).Append(gst).Any(value => value > MaximumStoredAmount) ||
            premiums.Any(value => value > MaximumStoredAmount) ||
            total + gst > MaximumStoredAmount)
            throw new ArgumentException("The calculated sum insured or premium exceeds the supported amount.");
    }

    private static decimal Calculate(decimal baseAmount, decimal rate, decimal divisor)
        => decimal.Round(baseAmount * rate / divisor, 2, MidpointRounding.AwayFromZero);

    private static void ValidateIds(
        long quoteId,
        long quotationId,
        MoneyAccessContext accessContext)
    {
        if (quoteId <= 0 || quotationId <= 0)
            throw new ArgumentOutOfRangeException(nameof(quoteId), "Valid quote and quotation IDs are required.");
        ValidateAccessContext(accessContext);
    }

    private static void ValidateAccessContext(MoneyAccessContext accessContext)
    {
        if (accessContext.ActorId <= 0 || accessContext.LoginType <= 0 ||
            accessContext.LocationId < 0 || accessContext.AssignedLocationId <= 0 ||
            (accessContext.LocationId == 0 && accessContext.LoginType != 1))
            throw new ArgumentOutOfRangeException(
                nameof(accessContext), "A valid Money user and location access context is required.");
    }
}
