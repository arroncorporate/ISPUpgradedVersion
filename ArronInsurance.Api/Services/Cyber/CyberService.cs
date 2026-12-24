using ArronInsurance.Api.DTOs.Cyber;
using ArronInsurance.Api.Repositories.Cyber;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace ArronInsurance.Api.Services.Cyber;

public sealed class CyberService : ICyberService
{
    private static readonly HashSet<string> OptionCategories =
        new(StringComparer.Ordinal)
        {
            "Deductible",
            "MainSection",
            "Coverage",
            "CyberRequirement"
        };

    private readonly ICyberRepository _repository;
    private readonly ICommonLookupService _commonLookupService;
    private readonly CyberFileStorageService _fileStorage;
    private readonly ILogger<CyberService> _logger;

    public CyberService(
        ICyberRepository repository,
        ICommonLookupService commonLookupService,
        CyberFileStorageService fileStorage,
        ILogger<CyberService> logger)
    {
        _repository = repository;
        _commonLookupService = commonLookupService;
        _fileStorage = fileStorage;
        _logger = logger;
    }

    public async Task<IReadOnlyList<CyberOptionDto>> GetOptionsAsync(CancellationToken cancellationToken)
    {
        var options = await _repository.GetOptionsAsync(cancellationToken);
        if (options.Any(option => !OptionCategories.Contains(option.Category)))
            throw new InvalidOperationException("The Cyber option catalog contains an unsupported category.");
        return options;
    }

    public async Task<CyberQuotationSaveResponse> CreateAsync(
        CyberQuotationSaveRequest request,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(accessContext);
        ValidateRequest(request, accessContext);
        await ValidateInsuranceCompanyAsync(request.InsuranceCompanyId, cancellationToken);
        await ValidateOptionsAsync(request.Options, cancellationToken);
        return await _repository.CreateAsync(request, accessContext, cancellationToken);
    }

    public async Task<CyberQuotationSaveResponse?> UpdateAsync(
        long quoteId,
        long quotationId,
        CyberQuotationSaveRequest request,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(accessContext, quoteId, quotationId);
        ValidateRequest(request, accessContext);
        await ValidateInsuranceCompanyAsync(request.InsuranceCompanyId, cancellationToken);
        await ValidateOptionsAsync(request.Options, cancellationToken);
        return await _repository.UpdateAsync(quoteId, quotationId, request, accessContext, cancellationToken);
    }

    public async Task<CyberQuotationDetails?> GetAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(accessContext, quoteId, quotationId);
        return await _repository.GetAsync(quoteId, quotationId, accessContext, cancellationToken);
    }

    public async Task<CyberQuotationListPage> GetListAsync(
        CyberQuotationListQuery query,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(accessContext);
        if (query.Page < 1)
            throw new ArgumentException("Page must be greater than zero.");
        if (query.PageSize is < 1 or > 200)
            throw new ArgumentException("Page size must be between 1 and 200.");
        if (query.Status is not null and not ("Draft" or "Generated" or "Archived"))
            throw new ArgumentException("Status must be Draft, Generated, or Archived.");
        if (query.Search?.Length > 200)
            throw new ArgumentException("Search text cannot exceed 200 characters.");
        if (query.CreatedFrom.HasValue && query.CreatedTo.HasValue &&
            query.CreatedTo.Value.Date < query.CreatedFrom.Value.Date)
            throw new ArgumentException("Created To cannot be earlier than Created From.");
        if (query.GeneratedFrom.HasValue && query.GeneratedTo.HasValue &&
            query.GeneratedTo.Value.Date < query.GeneratedFrom.Value.Date)
            throw new ArgumentException("Generated To cannot be earlier than Generated From.");
        return await _repository.GetListAsync(query, accessContext, cancellationToken);
    }

    public Task<bool> ArchiveAsync(
        long quoteId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(accessContext, quoteId);
        return _repository.ArchiveAsync(quoteId, accessContext, cancellationToken);
    }

    public async Task<bool> MarkGeneratedAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(accessContext, quoteId, quotationId);
        var quote = await _repository.GetAsync(quoteId, quotationId, accessContext, cancellationToken);
        if (quote is null)
            return false;
        if (quote.Status == "Generated")
            return true;
        if (quote.Status != "Draft")
            return false;
        return await _repository.MarkGeneratedAsync(quoteId, quotationId, accessContext, cancellationToken);
    }

    public async Task<CyberRevenueFileResponse> UploadRevenueFileAsync(
        long quoteId,
        long quotationId,
        IFormFile file,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(accessContext, quoteId, quotationId);
        if (file is null)
            throw new ArgumentException("Select a revenue schedule file.");

        var quote = await _repository.GetAsync(quoteId, quotationId, accessContext, cancellationToken)
            ?? throw new KeyNotFoundException("The Cyber quotation was not found.");
        if (quote.Status != "Draft")
            throw new InvalidOperationException("Revenue schedules can only be uploaded to Draft quotations.");

        var fileName = new string(Path.GetFileName(file.FileName)
            .Where(character => !char.IsControl(character))
            .Take(255)
            .ToArray()).Trim();
        if (fileName.Length == 0)
            throw new ArgumentException("The uploaded revenue schedule must have a valid file name.");

        var storedFile = await _fileStorage.SaveAsync(quoteId, file, cancellationToken);
        var response = new CyberRevenueFileResponse(fileName, storedFile.ContentType, file.Length);
        string? previousStorageKey;
        try
        {
            previousStorageKey = await _repository.SaveRevenueFileAsync(
                quoteId,
                quotationId,
                response,
                storedFile.StorageKey,
                accessContext,
                cancellationToken);
        }
        catch (Exception persistenceException)
        {
            await CleanupFailedUploadAsync(storedFile.StorageKey, quoteId, persistenceException);
            throw;
        }

        if (!string.IsNullOrWhiteSpace(previousStorageKey))
        {
            try
            {
                await _fileStorage.DeleteAsync(previousStorageKey);
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Cyber revenue schedule replacement succeeded but the previous file could not be removed for quote {QuoteId}.",
                    quoteId);
            }
        }
        return response;
    }

    public async Task<CyberFileDownload?> DownloadRevenueFileAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(accessContext, quoteId, quotationId);
        var metadata = await _repository.GetRevenueFileAsync(
            quoteId, quotationId, accessContext, cancellationToken);
        if (metadata is null)
            return null;

        try
        {
            return new CyberFileDownload(
                _fileStorage.OpenRead(metadata.StorageKey),
                metadata.ContentType,
                metadata.OriginalFileName);
        }
        catch (FileNotFoundException exception)
        {
            _logger.LogError(
                exception,
                "Cyber revenue schedule is missing from private storage for quote {QuoteId}.",
                quoteId);
            throw new FileNotFoundException("The revenue schedule is missing from private storage.", exception);
        }
    }

    public async Task<bool> DeleteRevenueFileAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        ValidateIds(accessContext, quoteId, quotationId);
        var metadata = await _repository.DeleteRevenueFileAsync(
            quoteId,
            quotationId,
            accessContext,
            cancellationToken);
        if (metadata is null)
            return false;

        try
        {
            await _fileStorage.DeleteAsync(metadata.StorageKey);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Cyber revenue metadata was removed but its stored file could not be deleted for quote {QuoteId}.",
                quoteId);
            throw new IOException(
                "The revenue file record was removed, but the stored file could not be deleted.",
                exception);
        }
        return true;
    }

    private async Task ValidateOptionsAsync(
        IReadOnlyList<CyberOptionSelection> selections,
        CancellationToken cancellationToken)
    {
        if (selections is null || selections.Count == 0)
            throw new ArgumentException("At least one Cyber option must be supplied.");
        if (selections.Any(selection => selection.OptionId <= 0) ||
            selections.Select(selection => selection.OptionId).Distinct().Count() != selections.Count)
            throw new ArgumentException("Cyber option IDs must be valid and unique.");

        var catalog = await _repository.GetOptionsAsync(cancellationToken);
        var catalogById = catalog.ToDictionary(option => option.OptionId);
        if (selections.Count != catalog.Count || selections.Any(selection => !catalogById.ContainsKey(selection.OptionId)))
            throw new ArgumentException("Reload the Cyber option catalog; the submitted options are incomplete or outdated.");

        foreach (var selection in selections)
        {
            var option = catalogById[selection.OptionId];
            if (!option.HasResponse && !string.IsNullOrWhiteSpace(selection.Response))
                throw new ArgumentException($"The option '{option.Name}' does not accept a response value.");
        }
    }

    private async Task ValidateInsuranceCompanyAsync(long insuranceCompanyId, CancellationToken cancellationToken)
    {
        var companies = await _commonLookupService.GetInsuranceCompaniesAsync(cancellationToken);
        if (!companies.Any(company => company.Id == insuranceCompanyId))
            throw new ArgumentException("The selected insurance company is not valid.");
    }

    private static void ValidateRequest(
        CyberQuotationSaveRequest request,
        CyberAccessContext accessContext)
    {
        ValidateAccessContext(accessContext);
        if (string.IsNullOrWhiteSpace(request.InsuredName) ||
            string.IsNullOrWhiteSpace(request.InsuredAddress) ||
            string.IsNullOrWhiteSpace(request.EmailAddress) ||
            string.IsNullOrWhiteSpace(request.MobileNumber))
            throw new ArgumentException("Insured name, address, email, and mobile number are required.");
        if (request.InceptionDate is null || request.ExpiryDate is null)
            throw new ArgumentException("Inception Date and Expiry Date are required.");
        if (request.ExpiryDate.Value.Date < request.InceptionDate.Value.Date)
            throw new ArgumentException("Expiry Date cannot be earlier than Inception Date.");
        if (request.NetPremium is decimal netPremium)
        {
            if (decimal.Round(netPremium, 2) != netPremium)
                throw new ArgumentException("Net Premium must have no more than 2 decimal places.");

            var gstAmount = request.GstIncluded ? decimal.Round(netPremium * 0.18m, 2) : 0m;
            if (netPremium + gstAmount > 99999999999999999.99m)
                throw new ArgumentException("Gross Premium Payable exceeds the supported amount.");
        }
        if (!string.IsNullOrWhiteSpace(request.LimitOfLiability) &&
            !System.Text.RegularExpressions.Regex.IsMatch(
                request.LimitOfLiability.Trim(),
                @"^\d{1,15}(?:\.\d{1,4})?$",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            throw new ArgumentException(
                "Upper Limit (Sum Insured) must be a non-negative number with up to 4 decimal places.");
    }

    private static void ValidateIds(CyberAccessContext accessContext, params long[] ids)
    {
        if (ids.Any(id => id <= 0))
            throw new ArgumentOutOfRangeException(nameof(ids), "Valid quotation and user IDs are required.");
        ValidateAccessContext(accessContext);
    }

    private static void ValidateAccessContext(CyberAccessContext accessContext)
    {
        if (accessContext.ActorId <= 0 || accessContext.LoginType <= 0 ||
            accessContext.LocationId < 0 || accessContext.AssignedLocationId <= 0 ||
            (accessContext.LocationId == 0 && accessContext.LoginType != 1))
            throw new ArgumentOutOfRangeException(
                nameof(accessContext),
                "A valid Cyber user and location access context is required.");
    }

    private async Task CleanupFailedUploadAsync(
        string storageKey,
        long quoteId,
        Exception persistenceException)
    {
        try
        {
            await _fileStorage.DeleteAsync(storageKey);
        }
        catch (Exception cleanupException)
        {
            _logger.LogError(
                cleanupException,
                "Failed to clean up uploaded Cyber revenue file after metadata persistence failed for quote {QuoteId}.",
                quoteId);
            throw new IOException(
                "The revenue metadata could not be saved and the temporary file could not be cleaned up.",
                new AggregateException(persistenceException, cleanupException));
        }
    }
}
