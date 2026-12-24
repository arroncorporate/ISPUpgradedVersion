using ArronInsurance.Api.DTOs.Fidelity;
using ArronInsurance.Api.Repositories.Fidelity;
using ArronInsurance.Api.Services;

namespace ArronInsurance.Api.Services.Fidelity;

public sealed class FidelityQuotationService : IFidelityQuotationService
{
    private const decimal MaximumStoredAmount = 99999999999999999.99m;
    private readonly IFidelityQuotationRepository _repository;
    private readonly ICommonLookupService _commonLookupService;

    public FidelityQuotationService(
        IFidelityQuotationRepository repository,
        ICommonLookupService commonLookupService)
    {
        _repository = repository;
        _commonLookupService = commonLookupService;
    }

    public async Task<FidelityQuotationSaveResponse> CreateAsync(
        FidelityQuotationSaveRequest request,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateRequest(request, accessContext);
        await ValidateInsuranceCompanyAsync(request.InsuranceCompanyId, cancellationToken);
        return await _repository.CreateAsync(request, accessContext, cancellationToken);
    }

    public async Task<FidelityQuotationSaveResponse?> UpdateAsync(
        long quoteId,
        long quotationId,
        FidelityQuotationSaveRequest request,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, quotationId, accessContext);
        ValidateRequest(request, accessContext);
        await ValidateInsuranceCompanyAsync(request.InsuranceCompanyId, cancellationToken);
        return await _repository.UpdateAsync(
            quoteId, quotationId, request, accessContext, cancellationToken);
    }

    public Task<FidelityQuotationDetails?> GetAsync(
        long quoteId,
        long quotationId,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, quotationId, accessContext);
        return _repository.GetAsync(quoteId, quotationId, accessContext, cancellationToken);
    }

    public async Task<FidelityQuotationListPage> GetListAsync(
        int page,
        int pageSize,
        string? search,
        DateOnly? generatedFrom,
        DateOnly? generatedTo,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateAccessContext(accessContext);
        if (page < 1)
            throw new ArgumentException("Page must be greater than zero.");
        if (pageSize is < 1 or > 200)
            throw new ArgumentException("Page size must be between 1 and 200.");
        if (search?.Length > 200)
            throw new ArgumentException("Search cannot exceed 200 characters.");
        if (generatedFrom.HasValue != generatedTo.HasValue)
            throw new ArgumentException("Both generated date range boundaries are required.");
        if (generatedFrom > generatedTo)
            throw new ArgumentException("Generated-from date cannot be later than generated-to date.");
        return await _repository.GetListAsync(
            page, pageSize, search, generatedFrom, generatedTo, accessContext, cancellationToken);
    }

    public Task<bool> ArchiveAsync(
        long quoteId,
        long quotationId,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, quotationId, accessContext);
        return _repository.ArchiveAsync(
            quoteId, quotationId, accessContext, cancellationToken);
    }

    public async Task<bool> MarkGeneratedAsync(
        long quoteId,
        long quotationId,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, quotationId, accessContext);
        var quote = await _repository.GetAsync(
            quoteId, quotationId, accessContext, cancellationToken);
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
        FidelityQuotationSaveRequest request,
        FidelityAccessContext accessContext)
    {
        ValidateAccessContext(accessContext);
        if (string.IsNullOrWhiteSpace(request.InsuredName) ||
            string.IsNullOrWhiteSpace(request.InsuredAddress) ||
            string.IsNullOrWhiteSpace(request.CoveredLocation))
            throw new ArgumentException("Insured name, address, and location to be covered are required.");
        if (request.InsuranceCompanyId <= 0)
            throw new ArgumentException("Insurance Company is required.");
        if (request.InceptionDate is null || request.ExpiryDate is null ||
            request.ExpiryDate.Value < request.InceptionDate.Value)
            throw new ArgumentException("Enter valid policy dates; expiry cannot be earlier than inception.");
        if (string.IsNullOrWhiteSpace(request.PolicyType) ||
            string.IsNullOrWhiteSpace(request.EmployeeCategory))
            throw new ArgumentException("Policy type and employee category are required.");
        if (request.EmployeeCount <= 0 || request.PerPersonSumInsured <= 0)
            throw new ArgumentException("Employee count and per-person sum insured must be greater than zero.");
        if (request.BasicPremiumRate < 0)
            throw new ArgumentException("Basic premium rate cannot be negative.");
        if (request.DiscountRate is < 0 or > 100)
            throw new ArgumentException("Discount must be between 0 and 100 percent.");
        var totalSumInsured = decimal.Round(
            request.EmployeeCount * request.PerPersonSumInsured, 2, MidpointRounding.AwayFromZero);
        var basicPremium = decimal.Round(
            totalSumInsured * request.BasicPremiumRate / 1000, 2, MidpointRounding.AwayFromZero);
        if (totalSumInsured > MaximumStoredAmount || basicPremium > MaximumStoredAmount)
            throw new ArgumentException("The calculated sum insured or premium exceeds the supported amount.");
        if (!string.IsNullOrWhiteSpace(request.MobileNumber) &&
            (request.MobileNumber.Length != 10 ||
             request.MobileNumber.Any(character => !char.IsDigit(character))))
            throw new ArgumentException("Mobile number must contain exactly 10 digits.");
    }

    private static void ValidateIds(
        long quoteId,
        long quotationId,
        FidelityAccessContext accessContext)
    {
        if (quoteId <= 0 || quotationId <= 0)
            throw new ArgumentOutOfRangeException(nameof(quoteId), "Valid quote and quotation IDs are required.");
        ValidateAccessContext(accessContext);
    }

    private static void ValidateAccessContext(FidelityAccessContext accessContext)
    {
        if (accessContext.ActorId <= 0 || accessContext.LoginType <= 0 ||
            accessContext.LocationId < 0 || accessContext.AssignedLocationId <= 0 ||
            (accessContext.LocationId == 0 && accessContext.LoginType != 1))
            throw new ArgumentOutOfRangeException(
                nameof(accessContext),
                "A valid Fidelity user and location access context is required.");
    }
}
