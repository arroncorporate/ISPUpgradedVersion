using ArronInsurance.Api.DTOs.SuretyBond;
using ArronInsurance.Api.Repositories.SuretyBond;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using ArronInsurance.Api.Services;

namespace ArronInsurance.Api.Services.SuretyBond;

public sealed class SuretyBondService : ISuretyBondService
{
    private static readonly HashSet<string> DocumentTypes =
        new(StringComparer.Ordinal)
        {
            "TenderDetails",
            "Corrigendum",
            "DraftBondWording",
            "NFA"
        };

    private static readonly HashSet<string> ExportFormats =
        new(StringComparer.OrdinalIgnoreCase) { "doc", "pdf", "xlsx" };

    private readonly ISuretyBondRepository _repository;
    private readonly SuretyBondFileStorageService _fileStorage;
    private readonly SuretyBondDocumentService _documentService;
    private readonly IEmailService _emailService;
    private readonly ILogger<SuretyBondService> _logger;

    public SuretyBondService(
        ISuretyBondRepository repository,
        SuretyBondFileStorageService fileStorage,
        SuretyBondDocumentService documentService,
        IEmailService emailService,
        ILogger<SuretyBondService> logger)
    {
        _repository = repository;
        _fileStorage = fileStorage;
        _documentService = documentService;
        _emailService = emailService;
        _logger = logger;
    }

    public Task<SuretyBondSaveResponse> CreateAsync(
        SuretyBondSaveRequest request,
        long actorId,
        CancellationToken cancellationToken)
    {
        ValidateRequest(request, requireReadyFields: false);
        return _repository.CreateAsync(request with { Status = "Draft" }, actorId, cancellationToken);
    }

    public Task<SuretyBondSaveResponse?> UpdateAsync(
        long quoteId,
        SuretyBondSaveRequest request,
        long actorId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0)
            throw new ArgumentOutOfRangeException(nameof(quoteId), "A valid quotation ID is required.");
        if (request.QuotationId is null or <= 0)
            throw new ArgumentException("A valid quotation ID is required when updating a Surety Bond RFQ.");
        ValidateRequest(request, string.Equals(request.Status, "Ready", StringComparison.Ordinal));
        return _repository.UpdateAsync(quoteId, request, actorId, cancellationToken);
    }

    public async Task<SuretyBondQuoteDetails?> GetAsync(
        long quoteId,
        long actorId,
        CancellationToken cancellationToken,
        long? quotationId = null)
    {
        ValidateIds(quoteId, actorId);
        return await _repository.GetAsync(quoteId, actorId, cancellationToken, quotationId);
    }

    public async Task<SuretyBondQuoteListPage> GetListAsync(
        SuretyBondQuoteListQuery query,
        long actorId,
        CancellationToken cancellationToken)
    {
        if (actorId <= 0)
            throw new ArgumentOutOfRangeException(nameof(actorId));
        if (query.Page < 1)
            throw new ArgumentException("Page must be greater than zero.");
        if (query.PageSize is < 1 or > 200)
            throw new ArgumentException("Page size must be between 1 and 200.");
        if (query.Status is not null and not ("Draft" or "Ready" or "Generated"))
            throw new ArgumentException("Status must be Draft, Ready, or Generated.");
        if (query.Search?.Length > 200 || query.BondType?.Length > 100)
            throw new ArgumentException("Search text or Bond Type exceeds the maximum length.");
        ValidateDateRange(query.CreatedFrom, query.CreatedTo, "created");
        ValidateDateRange(query.SubmissionFrom, query.SubmissionTo, "submission");
        return await _repository.GetListAsync(query, actorId, cancellationToken);
    }

    public Task<bool> ArchiveAsync(long quoteId, long actorId, CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, actorId);
        return _repository.ArchiveAsync(quoteId, actorId, cancellationToken);
    }

    public async Task<bool> MarkGeneratedAsync(
        long quoteId,
        long actorId,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, actorId);
        var quote = await _repository.GetAsync(quoteId, actorId, cancellationToken);
        if (quote is null)
            return false;
        if (quote.Status == "Generated")
            return true;
        if (quote.Status != "Ready")
            return false;
        return await _repository.MarkGeneratedAsync(quoteId, actorId, cancellationToken);
    }

    public async Task<SuretyBondDocumentSaveResponse> AddDocumentAsync(
        long quoteId,
        string documentType,
        IFormFile file,
        long actorId,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, actorId);
        if (!DocumentTypes.Contains(documentType))
            throw new ArgumentException("Select Tender Details, Corrigendum, Draft Bond Wording, or NFA.");
        if (file is null)
            throw new ArgumentException("Select a supporting document.");

        var quote = await _repository.GetAsync(quoteId, actorId, cancellationToken)
            ?? throw new KeyNotFoundException("The Surety Bond RFQ was not found.");
        if (quote.Status is not ("Draft" or "Ready"))
            throw new SuretyBondConflictException("Documents can only be added to Draft or Ready RFQs.");

        var safeFileName = new string(Path.GetFileName(file.FileName)
            .Where(character => !char.IsControl(character))
            .Take(255)
            .ToArray()).Trim();
        if (safeFileName.Length == 0)
            throw new ArgumentException("The uploaded file must have a valid file name.");

        var storedFile = await _fileStorage.SaveAsync(quoteId, file, cancellationToken);
        try
        {
            return await _repository.AddDocumentAsync(
                quoteId,
                documentType,
                safeFileName,
                storedFile.StorageKey,
                storedFile.ContentType,
                file.Length,
                actorId,
                cancellationToken);
        }
        catch (Exception persistenceException)
        {
            try
            {
                await _fileStorage.DeleteAsync(storedFile.StorageKey);
            }
            catch (Exception cleanupException)
            {
                _logger.LogError(
                    cleanupException,
                    "Failed to clean up uploaded Surety file after metadata persistence failed for quote {QuoteId}.",
                    quoteId);
                throw new IOException(
                    "The document metadata could not be saved and the temporary file could not be cleaned up.",
                    new AggregateException(persistenceException, cleanupException));
            }
            throw;
        }
    }

    public async Task<SuretyBondFileDownload?> GetDocumentAsync(
        long quoteId,
        long documentId,
        long actorId,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, actorId);
        if (documentId <= 0)
            throw new ArgumentOutOfRangeException(nameof(documentId));
        var metadata = await _repository.GetDocumentAsync(
            quoteId,
            documentId,
            actorId,
            cancellationToken);
        if (metadata is null)
            return null;

        try
        {
            return new SuretyBondFileDownload(
                _fileStorage.OpenRead(metadata.StorageKey),
                metadata.ContentType,
                metadata.OriginalFileName);
        }
        catch (FileNotFoundException exception)
        {
            _logger.LogError(
                exception,
                "Surety supporting document {DocumentId} is missing from private storage.",
                documentId);
            throw new FileNotFoundException("The supporting document is missing from private storage.", exception);
        }
    }

    public async Task<bool> RemoveDocumentAsync(
        long quoteId,
        long documentId,
        long actorId,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, actorId);
        var metadata = await _repository.GetDocumentAsync(
            quoteId,
            documentId,
            actorId,
            cancellationToken);
        if (metadata is null)
            return false;
        var removed = await _repository.RemoveDocumentAsync(
            quoteId,
            documentId,
            actorId,
            cancellationToken);
        if (!removed)
            return false;
        await _fileStorage.DeleteAsync(metadata.StorageKey);
        return true;
    }

    public async Task<SuretyBondGeneratedFile?> ExportAsync(
        long quoteId,
        string format,
        long actorId,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, actorId);
        var normalizedFormat = NormalizeFormat(format);
        var quote = await _repository.GetAsync(quoteId, actorId, cancellationToken);
        if (quote is null)
            return null;
        EnsureCanGenerate(quote);
        var document = _documentService.Create(quote, normalizedFormat);
        if (quote.Status == "Ready" &&
            !await _repository.MarkGeneratedAsync(quoteId, actorId, cancellationToken))
            return null;
        return document;
    }

    public async Task SendEmailAsync(
        long quoteId,
        SuretyBondEmailRequest request,
        long actorId,
        CancellationToken cancellationToken)
    {
        ValidateIds(quoteId, actorId);
        ValidateEmailAddresses(request.To, required: true);
        ValidateEmailAddresses(request.Cc, required: false);
        if (string.IsNullOrWhiteSpace(request.Subject))
            throw new ArgumentException("Email subject is required.");
        if (request.Formats is null || request.Formats.Count == 0 || request.Formats.Count > ExportFormats.Count)
            throw new ArgumentException("Select one or more Word, PDF, or Excel attachments.");

        var formats = request.Formats
            .Select(NormalizeFormat)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (formats.Length != request.Formats.Count)
            throw new ArgumentException("Each email attachment format can only be selected once.");

        var quote = await _repository.GetAsync(quoteId, actorId, cancellationToken);
        if (quote is null)
            throw new KeyNotFoundException("The Surety Bond RFQ was not found.");
        EnsureCanGenerate(quote);

        var attachments = formats
            .Select(format => _documentService.Create(quote, format))
            .Select(file => new GeneratedDocument(file.Content, file.ContentType, file.FileName))
            .ToArray();
        if (quote.Status == "Ready" &&
            !await _repository.MarkGeneratedAsync(quoteId, actorId, cancellationToken))
            throw new InvalidOperationException("The RFQ document was created, but its status could not be updated.");
        await _emailService.SendAsync(
            request.To.Trim(),
            request.Cc?.Trim() ?? "",
            request.Subject.Trim(),
            request.Message ?? "",
            attachments,
            cancellationToken);
    }

    private static void ValidateRequest(SuretyBondSaveRequest request, bool requireReadyFields)
    {
        ArgumentNullException.ThrowIfNull(request);
        var fields = new (string Name, string? Value, int MaxLength)[]
        {
            ("Project Details", request.ProjectDetails, 4000),
            ("Bidding Company", request.BiddingCompany, 300),
            ("Beneficiary", request.Beneficiary, 300),
            ("RFP/LOA Details", request.RfpLoaDetails, 4000),
            ("Beneficiary Address", request.BeneficiaryAddress, 4000),
            ("Project Tenor", request.ProjectTenor, 100),
            ("Tender ID", request.TenderId, 100),
            ("Bond Type", request.BondType, 100),
            ("BondTenor", request.BondTenor, 100),
            ("Notes", request.Notes, 4000)
        };
        foreach (var field in fields)
        {
            if (field.Value?.Length > field.MaxLength)
                throw new ArgumentException($"{field.Name} cannot exceed {field.MaxLength} characters.");
            if (requireReadyFields && string.IsNullOrWhiteSpace(field.Value))
                throw new ArgumentException($"{field.Name} is required before the RFQ can be marked Ready.");
        }

        if (request.ContractValue < 0 || request.BondValue < 0)
            throw new ArgumentException("Contract Value and Bond Value must be zero or greater.");
        if (requireReadyFields &&
            (request.ContractValue is null || request.BondValue is null ||
             request.SubmissionDate is null || request.StartDate is null || request.EndDate is null))
            throw new ArgumentException("Contract Value, Bond Value, and all bond dates are required before the RFQ can be marked Ready.");

        var startDate = request.StartDate?.Date;
        var endDate = request.EndDate?.Date;
        if (startDate.HasValue && endDate.HasValue && endDate.Value < startDate.Value)
            throw new ArgumentException("Bond End Date cannot be earlier than Bond Start Date.");
        if (request.Status is not ("Draft" or "Ready"))
            throw new ArgumentException("Status must be Draft or Ready.");
    }

    private static void EnsureCanGenerate(SuretyBondQuoteDetails quote)
    {
        if (quote.Status is not ("Ready" or "Generated"))
            throw new InvalidOperationException("Save all required RFQ fields as Ready before generating or emailing documents.");
    }

    private static string NormalizeFormat(string? format)
    {
        var normalized = format?.Trim().ToLowerInvariant();
        if (normalized is null || !ExportFormats.Contains(normalized))
            throw new ArgumentException("Format must be doc, pdf, or xlsx.");
        return normalized;
    }

    private static void ValidateEmailAddresses(string? addresses, bool required)
    {
        if (string.IsNullOrWhiteSpace(addresses))
        {
            if (required)
                throw new ArgumentException("At least one To email address is required.");
            return;
        }

        var recipients = addresses.Split(
            [';', ','],
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (recipients.Length == 0 ||
            recipients.Any(address => !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(address)))
            throw new ArgumentException("Enter valid email addresses separated by commas or semicolons.");
    }

    private static void ValidateDateRange(DateTime? from, DateTime? to, string label)
    {
        if (from.HasValue && to.HasValue && from.Value.Date > to.Value.Date)
            throw new ArgumentException($"The {label} date range is invalid.");
    }

    private static void ValidateIds(long quoteId, long actorId)
    {
        if (quoteId <= 0 || actorId <= 0)
            throw new ArgumentOutOfRangeException(nameof(quoteId), "Valid quotation and user IDs are required.");
    }
}

public sealed class SuretyBondConflictException : Exception
{
    public SuretyBondConflictException(string message) : base(message)
    {
    }
}
