using ArronInsurance.Api.DTOs.Burglary;
using ArronInsurance.Api.Master.Services;
using ArronInsurance.Api.Repositories.Burglary;
using ArronInsurance.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ArronInsurance.Api.Services.Burglary;

public sealed class BurglaryQuotationService : IBurglaryQuotationService
{
    private const long MaximumLocationFileLength = 20 * 1024 * 1024;
    private static readonly HashSet<string> ComponentKeys =
        new(StringComparer.Ordinal) { "pm", "stock", "contents", "other" };
    private static readonly HashSet<int> ShortPeriodOptions =
        [10, 15, 30, 40, 50, 60, 70, 75, 80, 85];

    private readonly IBurglaryQuotationRepository _repository;
    private readonly IEntityMigrationService _entityMigrationService;
    private readonly ICommonLookupService _commonLookupService;
    private readonly string _locationFileRoot;
    private readonly string _legacyLocationFileRoot;
    private readonly ILogger<BurglaryQuotationService> _logger;

    public BurglaryQuotationService(
        IBurglaryQuotationRepository repository,
        IEntityMigrationService entityMigrationService,
        ICommonLookupService commonLookupService,
        IWebHostEnvironment environment,
        IConfiguration configuration,
        ILogger<BurglaryQuotationService> logger)
    {
        _repository = repository;
        _entityMigrationService = entityMigrationService;
        _commonLookupService = commonLookupService;
        _logger = logger;

        var legacyRoot = configuration["Burglary:LocationFilesPath"];
        _legacyLocationFileRoot = Path.GetFullPath(string.IsNullOrWhiteSpace(legacyRoot)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "Burglary", "LocationFiles")
            : legacyRoot);
        var sharedRoot = configuration["FileStorage:QueryAttachmentPath"];
        _locationFileRoot = Path.GetFullPath(!string.IsNullOrWhiteSpace(sharedRoot)
            ? Path.Combine(environment.ContentRootPath, sharedRoot, "Burglary")
            : !string.IsNullOrWhiteSpace(legacyRoot)
                ? legacyRoot
                : Path.Combine(environment.ContentRootPath, "Uploads", "InsuranceCompanyQueries", "Burglary"));
    }

    public Task<BurglaryQuotationResponse?> GetAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
        => _repository.GetAsync(
            quoteId,
            quotationId,
            actingUserId,
            loginType,
            officeLocationId,
            cancellationToken);

    public Task<BurglaryQuotationListPage> GetQuotationsAsync(
        BurglaryQuotationListQuery query,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        if (actingUserId <= 0 || loginType <= 0 || officeLocationId < 0 ||
            (officeLocationId == 0 && loginType != 1))
            throw new ArgumentException("Valid user, login type, and office location are required.");
        if (query.Page < 1 || query.Page > int.MaxValue / 20)
            throw new ArgumentOutOfRangeException(nameof(query), "Page must be a positive page number.");

        var mode = string.IsNullOrWhiteSpace(query.SearchMode)
            ? null
            : query.SearchMode.Trim().ToLowerInvariant();
        if (mode is not null and not ("month" or "name" or "date" or "all"))
            throw new ArgumentException("Search mode must be month, name, date, or all.");
        if ((mode is "month" or "all") && (query.Month is < 1 or > 12 || query.Year is < 2020 or > 9999))
            throw new ArgumentException("A valid month and year are required.");
        if ((mode is "name" or "all") &&
            (string.IsNullOrWhiteSpace(query.InsuredName) || query.InsuredName.Trim().Length > 200))
            throw new ArgumentException("An insured name is required for name filtering.");
        if ((mode is "date" or "all") && query.GenerateDate is null)
            throw new ArgumentException("A valid generate date is required.");

        return _repository.GetQuotationsAsync(
            query with { SearchMode = mode, InsuredName = query.InsuredName?.Trim() },
            actingUserId,
            loginType,
            officeLocationId,
            cancellationToken);
    }

    public Task<bool> DeleteAsync(
        long quoteId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || actingUserId <= 0 || loginType <= 0 || officeLocationId <= 0)
            throw new ArgumentException("Valid quotation and user access details are required.");
        return _repository.DeleteAsync(
            quoteId,
            actingUserId,
            loginType,
            officeLocationId,
            cancellationToken);
    }

    public async Task<BurglaryQuotationSaveResponse> SaveAsync(
        BurglaryQuotationSaveRequest request,
        long? quoteId,
        long? quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        ValidateRequest(request, quoteId, quotationId);

        var entities = await _entityMigrationService.GetListedEntitiesAsync();
        var entity = entities.FirstOrDefault(item => item.Id == request.ListedEntityId);
        if (entity is null || string.IsNullOrWhiteSpace(entity.ListedEntity))
            throw new ArgumentException("The selected entity is not valid.");

        var companies = await _commonLookupService.GetCompaniesAsync(
            request.ListedEntityId,
            cancellationToken);
        var selectedCompanies = new List<BurglarySelectedCompanyRequest>(request.SelectedCompanies.Count);
        for (var index = 0; index < request.SelectedCompanies.Count; index++)
        {
            var selected = request.SelectedCompanies[index];
            var company = companies.FirstOrDefault(item => item.Id == selected.Id);
            if (company is null)
                throw new ArgumentException("One or more selected companies do not belong to the selected entity.");

            selectedCompanies.Add(new BurglarySelectedCompanyRequest(
                company.Id,
                company.EntityName,
                company.CoCode,
                index));
        }

        var companyById = selectedCompanies.ToDictionary(company => company.Id);
        var insurers = await _commonLookupService.GetInsuranceCompaniesAsync(cancellationToken);
        var insurer = insurers.FirstOrDefault(company => company.Id == request.InsuranceCompanyId);
        if (insurer is null || string.IsNullOrWhiteSpace(insurer.CompanyName))
            throw new ArgumentException("The selected insurance company is not valid.");

        var normalizedLocations = request.Locations.Select(location =>
        {
            if (!companyById.TryGetValue(location.CompanyId, out var company))
                throw new ArgumentException("Each location must use a company selected in Client Information.");

            var components = location.Components.Select(component =>
            {
                var key = component.Key.Trim().ToLowerInvariant();
                if (!ComponentKeys.Contains(key))
                    throw new ArgumentException($"Unsupported Sum Insured component '{component.Key}'.");
                var name = key switch
                {
                    "pm" => "P&M",
                    "stock" => "Stock",
                    "contents" => "Contents",
                    _ => component.Name.Trim()
                };
                if (key == "other" && string.IsNullOrWhiteSpace(name))
                    throw new ArgumentException("Enter a name for the Other Sum Insured component.");

                return component with
                {
                    Key = key,
                    Name = name,
                    Description = component.Description.Trim()
                };
            }).ToArray();

            if (components.Select(component => component.Key).Distinct(StringComparer.Ordinal).Count() != 4 ||
                !ComponentKeys.SetEquals(components.Select(component => component.Key)))
            {
                throw new ArgumentException("Every location must include P&M, Stock, Contents, and Other component rows.");
            }

            return location with
            {
                CompanyName = company.EntityName,
                PremisesName = location.PremisesName.Trim(),
                Address = location.Address.Trim(),
                Components = components
            };
        }).ToArray();

        var totalSumInsured = normalizedLocations
            .SelectMany(location => location.Components)
            .Where(component => component.Enabled)
            .Sum(component => component.Amount);
        if (totalSumInsured <= 0)
            throw new ArgumentException("Enter a Sum Insured greater than zero in at least one selected location component.");

        var normalizedRequest = request with
        {
            EntityName = entity.ListedEntity,
            SelectedCompanies = selectedCompanies,
            InsuredName = string.Join(", ", selectedCompanies.Select(company => company.EntityName)),
            InsuranceCompanyName = insurer.CompanyName,
            Locations = normalizedLocations,
            Clauses = request.Clauses
                .OrderBy(clause => clause.SortOrder)
                .Select(clause => clause with
                {
                    Code = clause.Code.Trim(),
                    Name = clause.Name.Trim(),
                    Value = clause.Value.Trim()
                })
                .ToArray(),
            Conditions = NormalizeTextRows(request.Conditions),
            Hypothecations = NormalizeTextRows(request.Hypothecations),
            NormalExcess = request.NormalExcess.Trim(),
            TheftExcess = request.TheftExcess.Trim(),
            Occupancy = request.Occupancy.Trim(),
            PolicyNumber = request.PolicyNumber.Trim(),
            OtherDetail = request.OtherDetail.Trim(),
            Notes = request.Notes.Trim()
        };

        return await _repository.SaveAsync(
            normalizedRequest,
            quoteId,
            quotationId,
            actingUserId,
            loginType,
            officeLocationId,
            cancellationToken);
    }

    public Task<bool> MarkSlipGeneratedAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
        => _repository.MarkSlipGeneratedAsync(
            quoteId,
            quotationId,
            actingUserId,
            loginType,
            officeLocationId,
            cancellationToken);

    public async Task<BurglaryLocationFileResponse> SaveLocationFileAsync(
        long quoteId,
        long quotationId,
        IFormFile file,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        if (file.Length is <= 0 or > MaximumLocationFileLength)
            throw new ArgumentException("The location file must be between 1 byte and 20 MB.");

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".pdf" or ".xls" or ".xlsx"))
            throw new ArgumentException("Only PDF, XLS, and XLSX location files are allowed.");

        await ValidateFileSignatureAsync(file, extension, cancellationToken);

        var originalName = Path.GetFileName(file.FileName);
        if (originalName.Length > 255)
            originalName = originalName[^255..];
        var storageName = $"{Guid.NewGuid():N}{extension}";
        Directory.CreateDirectory(_locationFileRoot);
        var finalPath = ResolveStoredFilePath(storageName);
        var temporaryPath = ResolveStoredFilePath($"{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var output = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var input = file.OpenReadStream())
            {
                await input.CopyToAsync(output, cancellationToken);
            }

            File.Move(temporaryPath, finalPath);
            var contentType = extension == ".pdf"
                ? "application/pdf"
                : extension == ".xlsx"
                    ? "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
                    : "application/vnd.ms-excel";
            var previousStorageName = await _repository.SaveLocationFileMetadataAsync(
                quoteId,
                quotationId,
                actingUserId,
                loginType,
                officeLocationId,
                originalName,
                storageName,
                contentType,
                file.Length,
                cancellationToken);

            DeletePreviousFile(previousStorageName);
            return new BurglaryLocationFileResponse(originalName, file.Length);
        }
        catch
        {
            DeleteIfExists(temporaryPath);
            DeleteIfExists(finalPath);
            throw;
        }
    }

    public async Task<BurglaryFileDownload?> GetLocationFileAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        var file = await _repository.GetLocationFileAsync(
            quoteId,
            quotationId,
            actingUserId,
            loginType,
            officeLocationId,
            cancellationToken);
        if (file is null)
            return null;

        var path = ResolveExistingStoredFilePath(file.StorageName);
        if (!System.IO.File.Exists(path))
        {
            _logger.LogError(
                "Burglary location file {StorageName} is missing for quotation {QuoteId}/{QuotationId}.",
                file.StorageName,
                quoteId,
                quotationId);
            throw new FileNotFoundException("The saved location file is not available on the server.");
        }

        return new BurglaryFileDownload(
            new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous),
            file.ContentType,
            file.FileName);
    }

    public async Task<bool> DeleteLocationFileAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        var file = await _repository.DeleteLocationFileMetadataAsync(
            quoteId,
            quotationId,
            actingUserId,
            loginType,
            officeLocationId,
            cancellationToken);
        if (file is null)
            return false;

        try
        {
            DeleteIfExists(ResolveExistingStoredFilePath(file.StorageName));
        }
        catch (IOException exception)
        {
            _logger.LogError(
                exception,
                "Unable to remove Burglary location file {StorageName} for quotation {QuoteId}/{QuotationId}.",
                file.StorageName,
                quoteId,
                quotationId);
            throw;
        }

        return true;
    }

    private static void ValidateRequest(
        BurglaryQuotationSaveRequest request,
        long? quoteId,
        long? quotationId)
    {
        if ((quoteId is null) != (quotationId is null) ||
            quoteId is <= 0 ||
            quotationId is <= 0)
        {
            throw new ArgumentException("Quote and quotation IDs must both be provided for updates.");
        }

        if (request.InceptionDate == default || request.ExpiryDate == default ||
            request.ExpiryDate.Date < request.InceptionDate.Date)
        {
            throw new ArgumentException("Expiry Date must be on or after Inception Date.");
        }

        if (request.ShortPeriodInsurance is not null &&
            !ShortPeriodOptions.Contains(request.ShortPeriodInsurance.Value))
        {
            throw new ArgumentException("Select a valid short-period insurance option.");
        }

        if (request.SelectedCompanies.Select(company => company.Id).Distinct().Count() != request.SelectedCompanies.Count)
            throw new ArgumentException("A company can only be selected once in Client Information.");

        if (request.Locations.Select(location => location.LocationNumber).Distinct().Count() != request.Locations.Count)
            throw new ArgumentException("Location numbers must be unique within the quotation.");

        if (request.Clauses.Select(clause => clause.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count() != request.Clauses.Count)
            throw new ArgumentException("A clause can only be selected once.");
    }

    private static IReadOnlyList<BurglaryTextSectionRequest> NormalizeTextRows(
        IReadOnlyList<BurglaryTextSectionRequest> rows)
        => rows
            .Where(row => !string.IsNullOrWhiteSpace(row.Text))
            .OrderBy(row => row.SortOrder)
            .Select((row, index) => row with
            {
                Text = row.Text.Trim(),
                SortOrder = index
            })
            .ToArray();

    private static async Task ValidateFileSignatureAsync(
        IFormFile file,
        string extension,
        CancellationToken cancellationToken)
    {
        var signature = new byte[8];
        await using var stream = file.OpenReadStream();
        var bytesRead = await stream.ReadAsync(signature.AsMemory(), cancellationToken);
        var valid = extension switch
        {
            ".pdf" => bytesRead >= 5 &&
                signature.AsSpan(0, 5).SequenceEqual("%PDF-"u8),
            ".xlsx" => bytesRead >= 4 &&
                signature[0] == 0x50 && signature[1] == 0x4B &&
                signature[2] == 0x03 && signature[3] == 0x04,
            ".xls" => bytesRead >= 8 &&
                signature[0] == 0xD0 && signature[1] == 0xCF &&
                signature[2] == 0x11 && signature[3] == 0xE0 &&
                signature[4] == 0xA1 && signature[5] == 0xB1 &&
                signature[6] == 0x1A && signature[7] == 0xE1,
            _ => false
        };
        if (!valid)
            throw new ArgumentException("The selected file contents do not match its PDF or Excel extension.");
    }

    private string ResolveStoredFilePath(string storageName)
    {
        if (Path.GetFileName(storageName) != storageName)
            throw new InvalidOperationException("The stored Burglary file name is invalid.");

        return ResolveStoredFilePath(storageName, _locationFileRoot);
    }

    private string ResolveExistingStoredFilePath(string storageName)
    {
        var currentPath = ResolveStoredFilePath(storageName);
        if (System.IO.File.Exists(currentPath))
            return currentPath;

        var legacyPath = ResolveStoredFilePath(storageName, _legacyLocationFileRoot);
        return System.IO.File.Exists(legacyPath) ? legacyPath : currentPath;
    }

    private static string ResolveStoredFilePath(string storageName, string root)
    {
        var path = Path.GetFullPath(Path.Combine(root, storageName));
        var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;
        if (!path.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The stored Burglary file path is invalid.");
        return path;
    }

    private void DeletePreviousFile(string? storageName)
    {
        if (string.IsNullOrWhiteSpace(storageName))
            return;

        try
        {
            DeleteIfExists(ResolveExistingStoredFilePath(storageName));
        }
        catch (IOException exception)
        {
            _logger.LogError(
                exception,
                "Unable to remove replaced Burglary location file {StorageName}.",
                storageName);
        }
    }

    private static void DeleteIfExists(string path)
    {
        if (System.IO.File.Exists(path))
            System.IO.File.Delete(path);
    }
}
