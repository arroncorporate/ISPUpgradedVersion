using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.DTOs.CGL;
using ArronInsurance.Api.Repositories;

namespace ArronInsurance.Api.Services;

public sealed class CglService : ICglService
{
    private readonly ICglRepository _cglRepository;
    private readonly ICommonLookupService _commonLookupService;

    public CglService(ICglRepository cglRepository, ICommonLookupService commonLookupService)
    {
        _cglRepository = cglRepository;
        _commonLookupService = commonLookupService;
    }

    public Task<IReadOnlyList<CglClauseDto>> GetClausesAsync(
        string itemType,
        CancellationToken cancellationToken = default)
        => _cglRepository.GetClausesAsync(itemType, cancellationToken);

    public Task<IReadOnlyList<CglEmailRecipientDto>> SearchEmailRecipientsAsync(
        string searchTerm,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
            throw new ArgumentException("Search term is required.");

        var term = searchTerm.Trim();
        if (term.Length > 400)
            throw new ArgumentException("Search term cannot exceed 400 characters.");

        return term.Length < 2
            ? Task.FromResult<IReadOnlyList<CglEmailRecipientDto>>([])
            : _cglRepository.SearchEmailRecipientsAsync(term, cancellationToken);
    }

    public Task<IReadOnlyList<CglQuoteListItemDto>> GetQuotesAsync(int loginId,
        CancellationToken cancellationToken = default)
    {
        if (loginId <= 0)
            throw new ArgumentException("Invalid LoginId.");

        return _cglRepository.GetQuotesAsync(loginId, cancellationToken);
    }
    //=> _cglRepository.GetQuotesAsync(cancellationToken);

    public Task<CglQuoteResponse?> GetQuoteAsync(
        int quoteId,
        int? quotationId,
        CancellationToken cancellationToken = default)
        => _cglRepository.GetQuoteAsync(quoteId, quotationId, cancellationToken);

    public Task<bool> DeleteQuoteAsync(
        int quoteId,
        CancellationToken cancellationToken = default)
        => _cglRepository.DeleteQuoteAsync(quoteId, cancellationToken);

    public async Task<CglSlipResponse?> GetSlipAsync(
        int quoteId,
        int quotationId,
        CancellationToken cancellationToken = default)
    {
        var quote = await _cglRepository.GetQuoteAsync(quoteId, quotationId, cancellationToken);
        if (quote?.QuotationId != quotationId)
            return null;

        var clausesTask = _cglRepository.GetClausesAsync("Clause", cancellationToken);
        var requirementsTask = _cglRepository.GetClausesAsync("SpecialRequirement", cancellationToken);
        await Task.WhenAll(clausesTask, requirementsTask);
        var clauses = await clausesTask;
        var requirements = await requirementsTask;
        var clauseIds = quote.ClauseIds.ToHashSet();
        var requirementIds = quote.SpecialRequirementIds.ToHashSet();

        return new CglSlipResponse(
            quote,
            clauses.Where(item => clauseIds.Contains(item.Id)).Select(item => item.ItemText).ToArray(),
            requirements.Where(item => requirementIds.Contains(item.Id)).Select(item => item.ItemText).ToArray());
    }

    public async Task<bool> MarkSlipGeneratedAsync(
        int quoteId,
        int quotationId,
        CancellationToken cancellationToken = default)
    {
        var quote = await _cglRepository.GetQuoteAsync(quoteId, quotationId, cancellationToken);
        if (quote?.QuotationId != quotationId)
            return false;

        await _cglRepository.MarkSlipGeneratedAsync(quotationId, cancellationToken);
        return true;
    }

    public async Task<CglQuoteSaveResponse> SaveQuoteAsync(
        CglQuoteSaveRequest request,
        string actingUser,
        CancellationToken cancellationToken = default)
    {
        ValidateRequest(request);

        var firstSelectedCompanyId = request.SelectedEntityIds[0];
        var companies = await _commonLookupService.GetCompaniesAsync(request.GroupId, cancellationToken);
        var firstSelectedCompany = companies.FirstOrDefault(company => company.Id == firstSelectedCompanyId);
        if (firstSelectedCompany is null || string.IsNullOrWhiteSpace(firstSelectedCompany.CoCode))
            throw new ArgumentException("The first selected company code could not be resolved.");

        var (quoteId, quotationId, quoteNumber) = await _cglRepository.SaveQuoteAsync(
            request,
            actingUser,
            firstSelectedCompany.CoCode,
            cancellationToken);
        var message = request.QuoteId.HasValue
            ? "Quotation updated successfully."
            : "Quotation saved successfully.";

        return new CglQuoteSaveResponse(quoteId, quotationId, quoteNumber, message);
    }

    private static void ValidateRequest(CglQuoteSaveRequest request)
    {
        if (request.QuoteId is <= 0 || request.QuotationId is <= 0)
            throw new ArgumentException("Quote IDs must be greater than zero.");

        if (request.QuotationId.HasValue && !request.QuoteId.HasValue)
            throw new ArgumentException("A quote ID is required when updating a quotation.");

        if (request.InceptionDate is null || request.ExpiryDate is null ||
            request.ExpiryDate <= request.InceptionDate)
            throw new ArgumentException("Enter valid policy dates; expiry must be after inception.");

        if (request.SumInsured <= 0 || request.NetPremium <= 0)
            throw new ArgumentException("Sum Insured and Net Premium must be greater than zero.");

        var expectedGstPercent = request.IsGSTApplicable ? 18m : (decimal?)null;
        var expectedGstAmount = request.IsGSTApplicable
            ? Math.Round(request.NetPremium * 18m / 100m, 2)
            : 0m;
        if (request.GSTPercent != expectedGstPercent ||
            request.GSTAmount != expectedGstAmount ||
            request.GrossPremiumPayable != request.NetPremium + expectedGstAmount)
            throw new ArgumentException("GST and Gross Premium values do not match the Net Premium.");

        if (request.SelectedEntityIds.Count == 0 ||
            request.SelectedEntityIds.Any(id => id <= 0) ||
            request.SelectedEntityIds.Distinct().Count() != request.SelectedEntityIds.Count)
            throw new ArgumentException("Select at least one valid company.");

        if (request.ClauseIds.Any(id => id <= 0) ||
            request.SpecialRequirementIds.Any(id => id <= 0))
            throw new ArgumentException("Clause and special requirement IDs must be positive.");

        if (request.Locations.Select(location => location.LocationNo).Distinct().Count() != request.Locations.Count)
            throw new ArgumentException("Location numbers must be unique.");

        if (request.Locations.Any(location => location.LocationNo is < 1 or > 25))
            throw new ArgumentException("Location numbers must be between 1 and 25.");

        var locationIds = request.Locations
            .Where(location => location.Id.HasValue)
            .Select(location => location.Id!.Value)
            .ToArray();

        if (request.Locations.Any(location => location.Id is <= 0) ||
            locationIds.Distinct().Count() != locationIds.Length)
            throw new ArgumentException("Location IDs must be positive and unique.");
    }

    //public async Task<IReadOnlyList<CglQuoteResponse>>GetInsuranceCompanyRfqsAsyncOld(
    //    int loginId,
    //    CancellationToken cancellationToken = default)
    //{
    //    return await _cglRepository.GetInsuranceCompanyRfqsAsync(
    //        loginId,
    //        cancellationToken);
    //}

    public async Task<IReadOnlyList<CglInsuranceCompanyRfqDto>>GetInsuranceCompanyRfqsAsync(
        int loginId,
        CancellationToken cancellationToken = default){
        return await _cglRepository.GetInsuranceCompanyRfqsAsync(
            loginId,
            cancellationToken);
    }


    public async Task<InsuranceCompanyRfqResponseSaveResultDto>
    SaveInsuranceCompanyRfqResponseAsync(
        long assignmentId,
        InsuranceCompanyRfqResponseSaveRequest request,
        int loginId,
        CancellationToken cancellationToken = default)
    {
        return await _cglRepository.SaveInsuranceCompanyRfqResponseAsync(
            assignmentId,
            request,
            loginId,
            cancellationToken);
    }

    public async Task<InsuranceCompanyRfqResponseDto?>
    GetInsuranceCompanyRfqResponseAsync(
        long assignmentId,
        int loginId,
        CancellationToken cancellationToken = default)
    {
        if (assignmentId <= 0)
            throw new ArgumentException("Invalid AssignmentId.");

        if (loginId <= 0)
            throw new ArgumentException("Invalid LoginId.");

        return await _cglRepository.GetInsuranceCompanyRfqResponseAsync(
            assignmentId,
            loginId,
            cancellationToken);
    }

}
