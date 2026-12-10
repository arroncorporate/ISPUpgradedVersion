using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Net.Mail;

namespace ArronInsurance.Api.Controllers;

[ApiController]
[Route("api/marine")]
[Authorize]
public sealed class MarineController : ControllerBase
{
    private readonly IMarineService _marineService;
    private readonly MarineDocumentService _documentService;
    private readonly IEmailService _emailService;
    private readonly ILogger<MarineController> _logger;

    public MarineController(
        IMarineService marineService,
        MarineDocumentService documentService,
        IEmailService emailService,
        ILogger<MarineController> logger)
    {
        _marineService = marineService;
        _documentService = documentService;
        _emailService = emailService;
        _logger = logger;
    }

    [HttpGet("lookups/policy-types")]
    [ProducesResponseType<IReadOnlyList<MarinePolicyTypeDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SearchPolicyTypes(
        [FromQuery] string? searchTerm,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
            return Ok(await _marineService.GetPolicyTypesAsync(cancellationToken));

        if (searchTerm.Trim().Length < 2)
            return BadRequest(new { message = "Enter at least two characters to search policy types." });

        if (searchTerm.Length > 200)
            return BadRequest(new { message = "Policy type search cannot exceed 200 characters." });

        return Ok(await _marineService.SearchPolicyTypesAsync(searchTerm, cancellationToken));
    }

    [HttpGet("lookups/tax-rate")]
    [ProducesResponseType<MarineTaxRateDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTaxRate(
        [FromQuery] DateOnly effectiveDate,
        CancellationToken cancellationToken)
    {
        if (effectiveDate == default)
            return BadRequest(new { message = "A valid effectiveDate is required (yyyy-MM-dd)." });

        var taxRate = await _marineService.GetTaxRateAsync(effectiveDate, cancellationToken);
        return taxRate is null
            ? NotFound(new { message = "No tax rate is configured for this date." })
            : Ok(taxRate);
    }

    [HttpGet("lookups/clauses")]
    [ProducesResponseType<IReadOnlyList<MarineLookupItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetLookupItems(
        [FromQuery] string type,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(type, "Clause", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(type, "SpecialRequirement", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new
            {
                success = false,
                message = "Type must be Clause or SpecialRequirement."
            });
        }

        return Ok(await _marineService.GetLookupItemsAsync(type, cancellationToken));
    }

    [HttpGet("lookups/insurance-companies")]
    [ProducesResponseType<IReadOnlyList<MarineInsuranceCompanyDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetInsuranceCompanies(
        [FromQuery] DateOnly? policyStartDate,
        CancellationToken cancellationToken)
        => Ok(await _marineService.GetInsuranceCompaniesAsync(policyStartDate, cancellationToken));

    [HttpGet("view-quotation")]
    [HttpGet("quotes")]
    [ProducesResponseType<MarineQuoteListPageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetQuotations(
        [FromQuery(Name = "Info")] int? productId,
        CancellationToken cancellationToken,
        [FromQuery] int page = 1,
        [FromQuery] string? searchMode = null,
        [FromQuery] int? month = null,
        [FromQuery] int? year = null,
        [FromQuery] string? insuredName = null,
        [FromQuery] DateOnly? generateDate = null)
    {
        if (!TryGetQuotationListContext(out var loginId, out var loginType, out var locationId))
            return BadRequest(new
            {
                success = false,
                message = "Valid X-Login-Id, X-Login-Type, and X-Location-Id headers are required."
            });

        if (productId is not null and (< 15 or > 21))
            return BadRequest(new
            {
                success = false,
                message = "Info must be a valid Marine product ID (15-21)."
            });

        if (page < 1 || page > int.MaxValue / 20)
            return BadRequest(new { success = false, message = "Page must be a positive page number." });

        if (!TryValidateQuotationSearch(
                searchMode,
                month,
                year,
                insuredName,
                generateDate,
                out var normalizedSearchMode,
                out var validationMessage))
        {
            return BadRequest(new { success = false, message = validationMessage });
        }

        var quotations = await _marineService.GetQuotationsAsync(
            loginId,
            loginType,
            locationId,
            new MarineQuoteListQuery(
                page,
                productId,
                normalizedSearchMode,
                month,
                year,
                insuredName?.Trim(),
                generateDate),
            cancellationToken);
        return Ok(quotations);
    }

    private static bool TryValidateQuotationSearch(
        string? searchMode,
        int? month,
        int? year,
        string? insuredName,
        DateOnly? generateDate,
        out string? normalizedSearchMode,
        out string? validationMessage)
    {
        normalizedSearchMode = string.IsNullOrWhiteSpace(searchMode)
            ? null
            : searchMode.Trim().ToLowerInvariant();
        validationMessage = null;

        if (normalizedSearchMode is null)
            return true;

        if (normalizedSearchMode is not ("month" or "name" or "date" or "all"))
        {
            validationMessage = "Search mode must be month, name, date, or all.";
            return false;
        }

        if (normalizedSearchMode is "month" or "all" &&
            (month is < 1 or > 12 || year is < 2020 or > 9999))
        {
            validationMessage = "A valid month and year are required.";
            return false;
        }

        if (normalizedSearchMode is "name" or "all" &&
            (string.IsNullOrWhiteSpace(insuredName) || insuredName.Trim().Length > 200))
        {
            validationMessage = "An insured name between 1 and 200 characters is required.";
            return false;
        }

        if (normalizedSearchMode is "date" or "all" && generateDate is null)
        {
            validationMessage = "A valid generate date is required.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Add To Compare page: every insurance company the Marine RFQ was sent to and what it answered.
    /// Same JSON as /api/peei/rfq-comparison, wrapped as { success, data: [ ... ] }.
    /// </summary>
    [HttpGet("rfq-comparison")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetRfqComparison(
        [FromQuery] long quoteId,
        [FromQuery] long quotationId,
        CancellationToken cancellationToken)
    {
        if (quotationId <= 0)
            return BadRequest(new { success = false, message = "A valid quotationId is required." });

        var data = await _marineService.GetRfqComparisonAsync(quoteId, quotationId, cancellationToken);
        return Ok(new { success = true, data });
    }

    [HttpGet("view-marine-quotation/{quoteId:long}")]
    [ProducesResponseType<MarineQuoteResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetQuotation(
        long quoteId,
        [FromQuery] long? quotationId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || quotationId is <= 0)
            return BadRequest(new { success = false, message = "Valid quote and quotation IDs are required." });

        MarineQuoteResponse? quotation;
        if (quotationId.HasValue)
        {
            quotation = await _marineService.GetQuotationAsync(
                quoteId,
                quotationId.Value,
                cancellationToken);
        }
        else
        {
            if (!int.TryParse(Request.Headers["X-Login-Type"].FirstOrDefault(), out var loginType) ||
                loginType <= 0)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "A valid X-Login-Type header is required when quotationId is omitted."
                });
            }

            quotation = await _marineService.GetLatestQuotationAsync(
                quoteId,
                loginType != 6,
                cancellationToken);
        }

        return quotation is null
            ? NotFound(new { success = false, message = "Marine quotation not found." })
            : Ok(quotation);
    }

    [HttpDelete("quotes/{quoteId:long}")]
    [ProducesResponseType<MarineQuoteDeleteResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteQuotation(
    long quoteId,
    CancellationToken cancellationToken)
    {
        if (!long.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out var loginId) ||
            loginId <= 0)
        {
            return BadRequest(new { success = false, message = "A valid X-Login-Id header is required." });
        }

        if (quoteId <= 0)
            return BadRequest(new { success = false, message = "Invalid quote ID." });

        if (!await _marineService.DeleteQuotationAsync(quoteId, cancellationToken))
            return NotFound(new { success = false, message = "Marine quotation not found." });

        return Ok(new MarineQuoteDeleteResponse("Marine quotation deleted successfully."));
    }

    [HttpPost("slips/{quoteId:long}/mark-generated")]
    [ProducesResponseType<MarineSlipGeneratedResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkSlipGenerated(
        long quoteId,
        [FromQuery] long quotationId,
        CancellationToken cancellationToken)
    {
        if (!long.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out var loginId) ||
            loginId <= 0)
        {
            return BadRequest(new
            {
                success = false,
                message = "A valid X-Login-Id header is required."
            });
        }

        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { success = false, message = "Valid quote and quotation IDs are required." });

        bool markedGenerated;
        try
        {
            markedGenerated = await _marineService.MarkSlipGeneratedAsync(
                quoteId,
                quotationId,
                cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to mark Marine slip generated for quote {QuoteId}, quotation {QuotationId}. TraceId {TraceId}",
                quoteId,
                quotationId,
                HttpContext.TraceIdentifier);
            throw;
        }

        if (!markedGenerated)
        {
            return NotFound(new
            {
                success = false,
                message = "Marine quotation not found."
            });
        }

        return Ok(new MarineSlipGeneratedResponse("Marine slip generation recorded."));
    }

    [HttpGet("slips/{quoteId:long}/export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ExportSlip(
        long quoteId,
        [FromQuery] long quotationId,
        [FromQuery] string? format,
        CancellationToken cancellationToken)
    {
        var validationError = ValidateSlipRequest(quoteId, quotationId);
        if (validationError is not null)
            return validationError;

        var normalizedFormat = string.IsNullOrWhiteSpace(format)
            ? ""
            : format.Trim().ToLowerInvariant();
        if (normalizedFormat is not ("xlsx" or "doc" or "pdf"))
            return BadRequest(new { success = false, message = "Format must be xlsx, doc, or pdf." });

        try
        {
            var slip = await _marineService.GetSlipAsync(quoteId, quotationId, cancellationToken);
            if (slip is null)
                return NotFound(new { success = false, message = "Marine quotation not found." });

            var generatedDocument = normalizedFormat switch
            {
                "xlsx" => _documentService.CreateExcel(slip),
                "doc" => _documentService.CreateWord(slip),
                "pdf" => _documentService.CreatePdf(slip),
                _ => throw new InvalidOperationException("The requested Marine slip format passed validation but was not handled.")
            };

            if (generatedDocument.Content.Length == 0)
                throw new InvalidOperationException("Marine slip export produced an empty document.");

            return File(generatedDocument.Content, generatedDocument.ContentType, generatedDocument.FileName);
        }
        catch (SqlException exception) when (IsTransientSqlFailure(exception))
        {
            _logger.LogWarning(
                exception,
                "Transient SQL failure while exporting Marine slip {QuoteId}/{QuotationId} as {Format}.",
                quoteId,
                quotationId,
                normalizedFormat);
            Response.Headers["Retry-After"] = "5";
            return CreateExportProblem(
                StatusCodes.Status503ServiceUnavailable,
                "Marine export temporarily unavailable",
                "Marine quotation data could not be loaded due to a temporary database issue. Please retry shortly.");
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(
                exception,
                "Marine slip export failed for {QuoteId}/{QuotationId} as {Format}. TraceId: {TraceId}",
                quoteId,
                quotationId,
                normalizedFormat,
                HttpContext.TraceIdentifier);
            return CreateExportProblem(
                StatusCodes.Status500InternalServerError,
                "Marine export failed",
                $"The Marine document could not be generated. Provide trace ID {HttpContext.TraceIdentifier} to support.");
        }
    }

    [HttpPost("slips/{quoteId:long}/email")]
    [ProducesResponseType<MarineSlipEmailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> EmailSlip(
        long quoteId,
        [FromQuery] long quotationId,
        [FromBody] MarineSlipEmailRequest request,
        CancellationToken cancellationToken)
    {
        var validationError = ValidateSlipRequest(quoteId, quotationId);
        if (validationError is not null)
            return validationError;

        var recipient = request.To.Trim();
        var cc = request.Cc.Trim();
        var subject = request.Subject.Trim();
        if (string.IsNullOrWhiteSpace(recipient) || string.IsNullOrWhiteSpace(subject))
            return BadRequest(new { success = false, message = "Recipient and subject are required." });
        if (!AreValidEmailAddresses(recipient) || !AreValidEmailAddresses(cc))
            return BadRequest(new { success = false, message = "Enter valid email addresses for To and CC." });

        var slip = await _marineService.GetSlipAsync(quoteId, quotationId, cancellationToken);
        if (slip is null)
            return NotFound(new { success = false, message = "Marine quotation not found." });

        var attachments = new List<GeneratedDocument>(2);
        if (request.AttachExcel)
            attachments.Add(_documentService.CreateExcel(slip));
        if (request.AttachPdf)
            attachments.Add(_documentService.CreatePdf(slip));

        try
        {
            await _emailService.SendAsync(
                recipient,
                cc,
                subject,
                request.Message,
                attachments,
                cancellationToken);
        }
        catch (FormatException)
        {
            return BadRequest(new { success = false, message = "Enter valid email addresses for To and CC." });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { success = false, message = exception.Message });
        }
        catch (SmtpException exception)
        {
            _logger.LogError(exception, "Marine slip email delivery failed.");
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new { success = false, message = "The email could not be sent. Check SMTP configuration and try again." });
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError(exception, "Marine slip email service is unavailable.");
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { success = false, message = "The email service is not configured." });
        }

        var recipientCount = recipient.Split(
            [';', ','],
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Length;
        return Ok(new MarineSlipEmailResponse($"Quotation emailed to {recipientCount} recipient(s)."));
    }

    [HttpPost("save-quotation")]
    [ProducesResponseType<MarineQuoteSaveResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SaveQuotation(
        [FromBody] MarineQuoteSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (request.QuoteId.HasValue || request.QuotationId.HasValue)
            return BadRequest(new { success = false, message = "A new quotation must not include quote or quotation IDs." });

        if (!TryGetUserContext(out var loginId, out var locationId))
            return BadRequest(new
            {
                success = false,
                message = "Valid X-Login-Id and X-Location-Id headers are required."
            });

        try
        {
            var result = await _marineService.SaveQuotationAsync(
                request,
                loginId,
                locationId,
                cancellationToken);
            return CreatedAtAction(
                nameof(GetQuotation),
                new { quoteId = result.QuoteId, quotationId = result.QuotationId },
                result);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { success = false, message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { success = false, message = exception.Message });
        }
    }

    [HttpPut("update-quotation")]
    [ProducesResponseType<MarineQuoteSaveResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateQuotation(
        [FromBody] MarineQuoteSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (request.QuoteId is null or <= 0 || request.QuotationId is null or <= 0)
            return BadRequest(new { success = false, message = "Valid quote and quotation IDs are required to update a quotation." });

        if (!TryGetUserContext(out var loginId, out var locationId))
            return BadRequest(new
            {
                success = false,
                message = "Valid X-Login-Id and X-Location-Id headers are required."
            });

        try
        {
            var result = await _marineService.SaveQuotationAsync(
                request,
                loginId,
                locationId,
                cancellationToken);
            return Ok(result);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { success = false, message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { success = false, message = exception.Message });
        }
    }

    private bool TryGetUserContext(out long loginId, out int locationId)
    {
        var hasLoginId = long.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out loginId);
        var hasLocationId = int.TryParse(Request.Headers["X-Location-Id"].FirstOrDefault(), out locationId);
        return hasLoginId && loginId > 0 && hasLocationId && locationId > 0;
    }

    private bool TryGetQuotationListContext(out long loginId, out int loginType, out int locationId)
    {
        var hasLoginId = long.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out loginId);
        var hasLoginType = int.TryParse(Request.Headers["X-Login-Type"].FirstOrDefault(), out loginType);
        var hasLocationId = int.TryParse(Request.Headers["X-Location-Id"].FirstOrDefault(), out locationId);
        return hasLoginId && loginId > 0 &&
               hasLoginType && loginType > 0 &&
               hasLocationId && locationId >= 0;
    }

    private IActionResult? ValidateSlipRequest(long quoteId, long quotationId)
    {
        if (!long.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out var loginId) ||
            loginId <= 0)
        {
            return BadRequest(new { success = false, message = "A valid X-Login-Id header is required." });
        }

        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { success = false, message = "Valid quote and quotation IDs are required." });

        return null;
    }

    private ObjectResult CreateExportProblem(int statusCode, string title, string detail)
    {
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = Request.Path
        };
        problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
        return StatusCode(statusCode, problem);
    }

    private static bool IsTransientSqlFailure(SqlException exception)
        => exception.Number is -2 or 53 or 64 or 233 or 1205 or 4060 or 10053 or 10054 or 10060;

    private static bool AreValidEmailAddresses(string addresses)
    {
        if (string.IsNullOrWhiteSpace(addresses))
            return true;

        var recipients = addresses.Split(
            [';', ','],
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return recipients.Length > 0 &&
            recipients.All(address =>
                new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(address));
    }
}