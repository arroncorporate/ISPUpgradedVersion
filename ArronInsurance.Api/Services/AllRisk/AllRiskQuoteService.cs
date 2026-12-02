using ArronInsurance.Api.DTOs.AllRisk;
using ArronInsurance.Api.Master.Services;
using ArronInsurance.Api.Repositories.AllRisk;
using ArronInsurance.Api.Services;

namespace ArronInsurance.Api.Services.AllRisk;

public sealed class AllRiskQuoteService : IAllRiskQuoteService
{
    private const decimal MaximumSqlAmount = 999999999999.999999m;
    private static readonly HashSet<int> SupportedProductIds = [40, 41, 42, 50];
    private readonly IAllRiskQuoteRepository _repository;
    private readonly IAllRiskLookupService _allRiskLookupService;
    private readonly ICommonLookupService _commonLookupService;
    private readonly IEntityMigrationService _entityMigrationService;

    public AllRiskQuoteService(
        IAllRiskQuoteRepository repository,
        IAllRiskLookupService allRiskLookupService,
        ICommonLookupService commonLookupService,
        IEntityMigrationService entityMigrationService)
    {
        _repository = repository;
        _allRiskLookupService = allRiskLookupService;
        _commonLookupService = commonLookupService;
        _entityMigrationService = entityMigrationService;
    }

    public Task<IReadOnlyList<AllRiskQuoteListItem>> GetQuotesAsync(
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken)
        => _repository.GetQuotesAsync(loginId, loginType, locationId, cancellationToken);

    public Task<AllRiskQuoteResponse?> GetQuoteAsync(
        long quoteId,
        long? quotationId,
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken)
        => _repository.GetQuoteAsync(
            quoteId,
            quotationId,
            loginId,
            loginType,
            locationId,
            cancellationToken);

    public async Task<AllRiskQuoteSaveResponse> SaveQuoteAsync(
        AllRiskQuoteSaveRequest request,
        long actingUserId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken)
    {
        request = WithLocationPremiumTotals(request);
        ValidateRequest(request);

        if (request.DepartmentId.HasValue)
        {
            if (request.ProductId != 50)
                throw new ArgumentException("Associated products are supported only for All Risk quotations.");
            var availableProducts = await _allRiskLookupService.GetProductsAsync(cancellationToken);
            if (!availableProducts.Any(product =>
                product.DepartmentId == request.DepartmentId &&
                product.ProductId == request.AssociatedProductId))
                throw new ArgumentException("The selected department and associated product are not valid.");
        }

        if (request.QuoteId.HasValue)
        {
            var accessibleQuotes = await _repository.GetQuotesAsync(
                actingUserId,
                loginType,
                locationId,
                cancellationToken);
            if (!accessibleQuotes.Any(quote => quote.QuoteId == request.QuoteId.Value))
                throw new KeyNotFoundException("The AllRisk quotation was not found.");
        }

        var listedEntities = await _entityMigrationService.GetListedEntitiesAsync();
        var selectedGroup = listedEntities.FirstOrDefault(entity => entity.Id == request.GroupId);
        if (selectedGroup is null || string.IsNullOrWhiteSpace(selectedGroup.ListedEntity))
            throw new ArgumentException("The selected listed entity could not be resolved.");

        var companies = await _commonLookupService.GetCompaniesAsync(request.GroupId, cancellationToken);
        var selectedCompanies = request.SelectedEntityIds
            .Select(id => companies.FirstOrDefault(company => company.Id == id))
            .ToArray();
        if (selectedCompanies.Any(company => company is null))
            throw new ArgumentException("One or more selected companies do not belong to the selected listed entity.");

        var quoteNumberCompany = selectedCompanies[0]!;
        if (string.IsNullOrWhiteSpace(quoteNumberCompany.CoCode))
            throw new ArgumentException("The selected company code could not be resolved for quote-number generation.");

        var insurers = await _commonLookupService.GetInsuranceCompaniesAsync(cancellationToken);
        if (!insurers.Any(company => company.Id == request.InsuranceCompanyId))
            throw new ArgumentException("The selected insurance company is not valid.");

        var (quoteId, quotationId, quoteNumber) = await _repository.SaveQuoteAsync(
            request,
            request.InsuredName.Trim(),
            selectedGroup.ListedEntity,
            quoteNumberCompany.CoCode,
            actingUserId,
            locationId,
            cancellationToken);

        var message = request.QuoteId.HasValue
            ? "Quotation updated successfully."
            : "Quotation saved successfully.";
        return new AllRiskQuoteSaveResponse(quoteId, quotationId, quoteNumber, message);
    }

    private static AllRiskQuoteSaveRequest WithLocationPremiumTotals(AllRiskQuoteSaveRequest request)
    {
        var locations = request.Locations ?? [];
        return request with
        {
            NetPremium = locations.Sum(location => location.NetPremium ?? 0m),
            StfiPremium = request.ProductId == 50
                ? locations.Sum(location => location.StfiPremium ?? 0m)
                : 0m,
            EqPremium = request.ProductId == 50
                ? locations.Sum(location => location.EqPremium ?? 0m)
                : 0m
        };
    }

    public async Task<AllRiskSlipResponse?> GetSlipAsync(
        long quoteId,
        long quotationId,
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken)
    {
        var quote = await _repository.GetQuoteAsync(
            quoteId,
            quotationId,
            loginId,
            loginType,
            locationId,
            cancellationToken);
        return quote is null ? null : new AllRiskSlipResponse(quote);
    }

    public async Task<bool> MarkSlipGeneratedAsync(
        long quoteId,
        long quotationId,
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken)
    {
        var quote = await _repository.GetQuoteAsync(
            quoteId,
            quotationId,
            loginId,
            loginType,
            locationId,
            cancellationToken);
        return quote is not null &&
            await _repository.MarkSlipGeneratedAsync(quoteId, quotationId, cancellationToken);
    }

    public Task<bool> DeleteQuoteAsync(
        long quoteId,
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken)
        => _repository.DeleteQuoteAsync(
            quoteId,
            loginId,
            loginType,
            locationId,
            cancellationToken);

    private static void ValidateRequest(AllRiskQuoteSaveRequest request)
    {
        if (!SupportedProductIds.Contains(request.ProductId))
            throw new ArgumentException("ProductId must be one of 40, 41, 42, or 50.");

        if (request.QuoteId is <= 0 || request.QuotationId is <= 0 ||
            request.QuotationId.HasValue && !request.QuoteId.HasValue)
            throw new ArgumentException("Quote and quotation IDs must be positive and provided together for an update.");

        if (request.GroupId <= 0 ||
            string.IsNullOrWhiteSpace(request.InsuredName) ||
            request.InsuredName.Trim().Length > 200)
            throw new ArgumentException("A valid listed entity and insured name are required.");

        if (string.IsNullOrWhiteSpace(request.Mobile) ||
            request.Mobile.Trim().Length != 10 ||
            request.Mobile.Trim().Any(character => !char.IsDigit(character)) ||
            string.IsNullOrWhiteSpace(request.Email) ||
            request.Email.Trim().Length > 100 ||
            !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(request.Email))
            throw new ArgumentException("Enter a valid email address and mobile number.");

        if (request.ProductId == 50)
        {
            var transactionNeedsProduct = request.TypeOfPolicy?.Trim() is
                "Endorsement" or "Installments" or "Addition & Deletions" or "Certificate" or "Extension";
            if (transactionNeedsProduct && !request.AssociatedProductId.HasValue)
                throw new ArgumentException("Select an associated product for the selected All Risk transaction type.");
        }

        if (request.InceptionDate == default || request.ExpiryDate <= request.InceptionDate)
            throw new ArgumentException("Enter valid policy dates; expiry must be after inception.");

        if (string.IsNullOrWhiteSpace(request.SubjectMatterInsured) ||
            request.SubjectMatterInsured.Trim().Length > 4000 ||
            string.IsNullOrWhiteSpace(request.Coverage) ||
            request.Coverage.Trim().Length > 4000)
            throw new ArgumentException("Subject Matter Insured and Coverage are required and must not exceed 4,000 characters.");

        if (request.SumInsured <= 0 ||
            request.NetPremium < 0 ||
            request.StfiPremium < 0 ||
            request.EqPremium < 0 ||
            request.TerrorismPremium < 0 ||
            request.ErfPremium < 0 ||
            request.SumInsured > MaximumSqlAmount ||
            request.NetPremium > MaximumSqlAmount ||
            request.StfiPremium > MaximumSqlAmount ||
            request.EqPremium > MaximumSqlAmount ||
            request.TerrorismPremium > MaximumSqlAmount ||
            request.ErfPremium > MaximumSqlAmount ||
            request.NetPremium + request.StfiPremium + request.EqPremium +
            request.TerrorismPremium + request.ErfPremium is <= 0 or > MaximumSqlAmount)
            throw new ArgumentException("Sum insured must be positive and premium components cannot be negative.");

        if (request.InsuranceCompanyId <= 0)
            throw new ArgumentException("Select a valid insurance company.");

        if (request.SelectedEntityIds is null ||
            request.SelectedEntityIds.Count is < 1 or > 25 ||
            request.SelectedEntityIds.Any(id => id <= 0) ||
            request.SelectedEntityIds.Distinct().Count() != request.SelectedEntityIds.Count)
            throw new ArgumentException("Select between one and 25 unique valid companies.");

        if (request.DepartmentId is <= 0 || request.AssociatedProductId is <= 0 ||
            request.DepartmentId.HasValue != request.AssociatedProductId.HasValue)
            throw new ArgumentException("Department and associated product IDs must both be positive and supplied together.");

        if (request.DepartmentId > int.MaxValue || request.AssociatedProductId > int.MaxValue)
            throw new ArgumentException("Department and associated product IDs exceed the supported range.");

        if (request.Locations is null ||
            request.Locations.Count is < 1 or > 25 ||
            request.Locations.Select(location => location.LocationNo).Distinct().Count() != request.Locations.Count ||
            request.Locations.Any(location =>
                location.LocationNo is < 1 or > 25 ||
                location.EntityMigrationMasterId <= 0 ||
                string.IsNullOrWhiteSpace(location.TypeOfPlant) ||
                string.IsNullOrWhiteSpace(location.Address) ||
                string.IsNullOrWhiteSpace(location.Configuration) ||
                request.ProductId == 50 &&
                    (location.AnnualTurnover is null or <= 0) ||
                request.ProductId != 50 &&
                    (location.PaidUpCapital is null or <= 0 ||
                     location.Turnover is null or <= 0 ||
                     location.LimitOfLiability is null or <= 0) ||
                location.PaidUpCapital is <= 0 ||
                location.Turnover is <= 0 ||
                location.LimitOfLiability is <= 0 ||
                location.AnnualTurnover is <= 0 ||
                location.PaidUpCapital is > MaximumSqlAmount ||
                location.Turnover is > MaximumSqlAmount ||
                location.LimitOfLiability is > MaximumSqlAmount ||
                location.AnnualTurnover is > MaximumSqlAmount ||
                location.NetPremium is null or < 0 or > MaximumSqlAmount ||
                request.ProductId == 50 &&
                    (location.StfiPremium is null or < 0 or > MaximumSqlAmount ||
                     location.EqPremium is null or < 0 or > MaximumSqlAmount) ||
                request.ProductId != 50 &&
                    (location.StfiPremium is > 0 or < 0 ||
                     location.EqPremium is > 0 or < 0) ||
                !request.SelectedEntityIds.Contains(location.EntityMigrationMasterId)))
            throw new ArgumentException("Each location must have a unique number from 1 to 25, belong to a selected company, include Type of Plant, Address, and Configuration, and include required non-negative premium values and positive product-specific amounts.");
    }
}
