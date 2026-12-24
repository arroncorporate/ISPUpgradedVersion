using ArronInsurance.Api.DTOs.DirectorsOfficers;
using ArronInsurance.Api.Repositories.DirectorsOfficers;
using ArronInsurance.Api.Services;

namespace ArronInsurance.Api.Services.DirectorsOfficers;

public sealed class DirectorsOfficersService : IDirectorsOfficersService
{
    private readonly IDirectorsOfficersRepository _repository;
    private readonly ICommonLookupService _commonLookupService;

    public DirectorsOfficersService(
        IDirectorsOfficersRepository repository,
        ICommonLookupService commonLookupService)
    {
        _repository = repository;
        _commonLookupService = commonLookupService;
    }

    public Task<IReadOnlyList<DirectorsOfficersOptionDto>> GetOptionsAsync(CancellationToken cancellationToken)
        => _repository.GetOptionsAsync(cancellationToken);

    public async Task<DirectorsOfficersSaveResponse> CreateAsync(
        DirectorsOfficersQuoteSaveRequest request,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateRequest(request, accessContext);
        await ValidateOptionsAsync(request.Options, cancellationToken);
        await ValidateInsuranceCompanyAsync(request.InsuranceCompanyId, cancellationToken);
        return await _repository.CreateAsync(request, accessContext, cancellationToken);
    }

    public async Task<DirectorsOfficersSaveResponse?> UpdateAsync(
        long quoteId,
        long quotationId,
        DirectorsOfficersQuoteSaveRequest request,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || quotationId <= 0)
            throw new ArgumentOutOfRangeException(nameof(quoteId), "Valid quote and quotation IDs are required.");
        ValidateRequest(request, accessContext);
        await ValidateOptionsAsync(request.Options, cancellationToken);
        await ValidateInsuranceCompanyAsync(request.InsuranceCompanyId, cancellationToken);
        return await _repository.UpdateAsync(quoteId, quotationId, request, accessContext, cancellationToken);
    }

    public Task<DirectorsOfficersQuoteDetails?> GetAsync(
        long quoteId,
        DirectorsOfficersAccessContext accessContext,
        long? quotationId,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, accessContext);
        if (quotationId is <= 0)
            throw new ArgumentOutOfRangeException(nameof(quotationId), "A valid quotation ID is required.");
        return _repository.GetAsync(quoteId, accessContext, quotationId, cancellationToken);
    }

    public async Task<DirectorsOfficersQuoteListPage> GetListAsync(
        int page,
        int pageSize,
        string? search,
        DateTime? generatedFrom,
        DateTime? generatedTo,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateAccessContext(accessContext);
        if (page < 1)
            throw new ArgumentException("Page must be greater than zero.");
        if (pageSize is < 1 or > 200)
            throw new ArgumentException("Page size must be between 1 and 200.");
        if (search?.Length > 200)
            throw new ArgumentException("Search cannot exceed 200 characters.");
        if (generatedFrom.HasValue && generatedTo.HasValue &&
            generatedTo.Value.Date < generatedFrom.Value.Date)
            throw new ArgumentException("Generate date end cannot be earlier than the start date.");
        return await _repository.GetListAsync(
            page, pageSize, search, generatedFrom, generatedTo, accessContext, cancellationToken);
    }

    public Task<bool> DeleteAsync(
        long quoteId,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, accessContext);
        return _repository.DeleteAsync(quoteId, accessContext, cancellationToken);
    }

    public async Task<bool> MarkGeneratedAsync(
        long quoteId,
        long quotationId,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, accessContext);
        if (quotationId <= 0)
            throw new ArgumentOutOfRangeException(nameof(quotationId), "A valid quotation ID is required.");

        var quote = await _repository.GetAsync(quoteId, accessContext, quotationId, cancellationToken);
        if (quote is null)
            return false;
        if (quote.Status == "Generated")
            return true;
        return await _repository.MarkGeneratedAsync(quoteId, quotationId, accessContext, cancellationToken);
    }

    private static void ValidateRequest(
        DirectorsOfficersQuoteSaveRequest request,
        DirectorsOfficersAccessContext accessContext)
    {
        ValidateAccessContext(accessContext);
        if (string.IsNullOrWhiteSpace(request.InsuredName) || string.IsNullOrWhiteSpace(request.Address))
            throw new ArgumentException("Name of Insured and Address are required.");
        if (request.InsuranceCompanyId <= 0)
            throw new ArgumentException("Insurance Company is required.");
        if (request.InceptionDate is null || request.ExpiryDate is null ||
            request.ExpiryDate.Value.Date < request.InceptionDate.Value.Date)
            throw new ArgumentException("Enter valid policy dates; expiry cannot be earlier than inception.");
        if (request.PrimaryLimit <= 0)
            throw new ArgumentException("Primary Limit must be greater than zero.");

        var expectedGst = request.GstIncluded
            ? Math.Round(request.NetPremium * 0.18m, 2, MidpointRounding.AwayFromZero)
            : 0m;
        if (request.NetPremium < 0 || request.GstAmount != expectedGst ||
            request.GrossPremiumPayable != request.NetPremium + expectedGst)
            throw new ArgumentException("GST and Gross Premium values do not match Net Premium.");

        if (request.Options is null)
            throw new ArgumentException("The add-on and coverage options are required.");
        if (request.Options.Any(option => option.OptionId <= 0) ||
            request.Options.Select(option => option.OptionId).Distinct().Count() != request.Options.Count)
            throw new ArgumentException("Add-on and coverage option IDs must be positive and unique.");
        if (request.Options.Any(option => option.Value?.Length > 500))
            throw new ArgumentException("An add-on or coverage value exceeds 500 characters.");

        if (!string.IsNullOrWhiteSpace(request.MobileNumber) &&
            (request.MobileNumber.Length != 10 || request.MobileNumber.Any(character => !char.IsDigit(character))))
            throw new ArgumentException("Mobile Number must contain exactly 10 digits.");
    }

    private async Task ValidateOptionsAsync(
        IReadOnlyList<DirectorsOfficersOptionSelection> selections,
        CancellationToken cancellationToken)
    {
        var activeIds = (await _repository.GetOptionsAsync(cancellationToken))
            .Select(option => option.OptionId)
            .ToHashSet();
        if (selections.Any(selection => !activeIds.Contains(selection.OptionId)))
            throw new ArgumentException("An add-on or coverage is no longer available. Reload the page and try again.");
    }

    private async Task ValidateInsuranceCompanyAsync(
        long insuranceCompanyId,
        CancellationToken cancellationToken)
    {
        var companies = await _commonLookupService.GetInsuranceCompaniesAsync(cancellationToken);
        if (!companies.Any(company => company.Id == insuranceCompanyId))
            throw new ArgumentException("The selected insurance company is not valid.");
    }

    private static void ValidateIds(long quoteId, DirectorsOfficersAccessContext accessContext)
    {
        if (quoteId <= 0)
            throw new ArgumentOutOfRangeException(nameof(quoteId), "A valid quote ID is required.");
        ValidateAccessContext(accessContext);
    }

    private static void ValidateAccessContext(DirectorsOfficersAccessContext accessContext)
    {
        if (accessContext.ActorId <= 0 || accessContext.LoginType <= 0 ||
            accessContext.LocationId < 0 || accessContext.AssignedLocationId <= 0 ||
            (accessContext.LocationId == 0 && accessContext.LoginType != 1))
            throw new ArgumentOutOfRangeException(nameof(accessContext), "A valid D&O user and location access context is required.");
    }
}
