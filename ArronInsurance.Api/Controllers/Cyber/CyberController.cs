using System.Globalization;
using System.Security.Claims;
using ArronInsurance.Api.DTOs.CGL;
using ArronInsurance.Api.DTOs.Cyber;
using ArronInsurance.Api.Services;
using ArronInsurance.Api.Services.Cyber;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers.Cyber;

[ApiController]
[Route("api/cyber")]
[Authorize]
public sealed class CyberController : ControllerBase
{
    private readonly ICyberService _service;
    private readonly ICommonLookupService _commonLookupService;
    private readonly ICglService _sharedEmailService;
    private readonly CyberDocumentService _documentService;

    public CyberController(
        ICyberService service,
        ICommonLookupService commonLookupService,
        ICglService sharedEmailService,
        CyberDocumentService documentService)
    {
        _service = service;
        _commonLookupService = commonLookupService;
        _sharedEmailService = sharedEmailService;
        _documentService = documentService;
    }

    [HttpGet("email-recipients")]
    [ProducesResponseType<IReadOnlyList<CglEmailRecipientDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchEmailRecipients(
        [FromQuery] string? searchTerm,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out _))
            return Unauthorized(new { message = "The authenticated account is missing a valid user ID." });
        if (string.IsNullOrWhiteSpace(searchTerm))
            return BadRequest(new { message = "Search term is required." });
        try
        {
            return Ok(await _sharedEmailService.SearchEmailRecipientsAsync(searchTerm, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("lookups/options")]
    [ProducesResponseType<IReadOnlyList<CyberOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCyberOptionCatalog(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _service.GetOptionsAsync(cancellationToken));
        }
        catch (InvalidOperationException exception)
        {
            return Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Cyber option catalog is not available.",
                detail: exception.Message);
        }
    }

    [HttpPost("quotations")]
    [ProducesResponseType<CyberQuotationSaveResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateCyberQuotation(
        [FromBody] CyberQuotationSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        try
        {
            var result = await _service.CreateAsync(request, accessContext, cancellationToken);
            return CreatedAtAction(
                nameof(GetCyberQuotationDetails),
                new { quoteId = result.QuoteId, quotationId = result.QuotationId },
                result);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPut("quotations/{quoteId:long}/{quotationId:long}")]
    [ProducesResponseType<CyberQuotationSaveResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateCyberQuotation(
        long quoteId,
        long quotationId,
        [FromBody] CyberQuotationSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        try
        {
            var result = await _service.UpdateAsync(
                quoteId, quotationId, request, accessContext, cancellationToken);
            return result is null
                ? NotFound(new { message = "Cyber quotation was not found, changed, or is outside your access." })
                : Ok(result);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (CyberQuotationConcurrencyException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpGet("quotations")]
    [ProducesResponseType<CyberQuotationListPage>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCyberQuotationRegister(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        [FromQuery] DateTime? createdFrom = null,
        [FromQuery] DateTime? createdTo = null,
        [FromQuery] DateTime? generatedFrom = null,
        [FromQuery] DateTime? generatedTo = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        try
        {
            return Ok(await _service.GetListAsync(
                new CyberQuotationListQuery(
                    page,
                    pageSize,
                    search,
                    status,
                    createdFrom,
                    createdTo,
                    generatedFrom,
                    generatedTo),
                accessContext,
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("quotations/{quoteId:long}/{quotationId:long}")]
    [ProducesResponseType<CyberQuotationDetails>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCyberQuotationDetails(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        try
        {
            var quote = await _service.GetAsync(quoteId, quotationId, accessContext, cancellationToken);
            return quote is null
                ? NotFound(new { message = "Cyber quotation was not found or is outside your access." })
                : Ok(quote);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("quotations/{quoteId:long}/{quotationId:long}/export")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ExportCyberQuotation(
        long quoteId,
        long quotationId,
        [FromQuery] string? format,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        try
        {
            var quote = await _service.GetAsync(quoteId, quotationId, accessContext, cancellationToken);
            if (quote is null)
                return NotFound(new { message = "Cyber quotation was not found or is outside your access." });
            if (!string.Equals(quote.Status, "Generated", StringComparison.Ordinal))
                return Conflict(new { message = "Generate the Cyber quotation before exporting its slip." });

            var insurers = await _commonLookupService.GetInsuranceCompaniesAsync(cancellationToken);
            var insurer = insurers.FirstOrDefault(company => company.Id == quote.InsuranceCompanyId);
            if (insurer is null)
                return Conflict(new { message = "The quotation's insurance company is no longer available." });

            var options = await _service.GetOptionsAsync(cancellationToken);
            var file = _documentService.Create(quote, insurer.CompanyName, options, format ?? "");
            return File(file.Content, file.ContentType, file.FileName);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpDelete("quotations/{quoteId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ArchiveCyberQuotation(
        long quoteId,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        try
        {
            return await _service.ArchiveAsync(quoteId, accessContext, cancellationToken)
                ? NoContent()
                : NotFound(new { message = "Cyber quotation was not found or is outside your access." });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("quotations/{quoteId:long}/{quotationId:long}/generate-slip")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GenerateCyberSlip(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        try
        {
            return await _service.MarkGeneratedAsync(quoteId, quotationId, accessContext, cancellationToken)
                ? Ok(new { message = "Cyber quotation marked as generated." })
                : NotFound(new { message = "Cyber quotation was not found or could not be generated." });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("quotations/{quoteId:long}/{quotationId:long}/revenue-schedule")]
    [RequestSizeLimit(21 * 1024 * 1024)]
    [ProducesResponseType<CyberRevenueFileResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> UploadCyberRevenueSchedule(
        long quoteId,
        long quotationId,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        if (file is null)
            return BadRequest(new { message = "Select a revenue schedule file." });
        try
        {
            var result = await _service.UploadRevenueFileAsync(
                quoteId, quotationId, file, accessContext, cancellationToken);
            return CreatedAtAction(
                nameof(DownloadCyberRevenueSchedule),
                new { quoteId, quotationId },
                result);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpGet("quotations/{quoteId:long}/{quotationId:long}/revenue-schedule")]
    public async Task<IActionResult> DownloadCyberRevenueSchedule(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        try
        {
            var file = await _service.DownloadRevenueFileAsync(
                quoteId, quotationId, accessContext, cancellationToken);
            return file is null
                ? NotFound(new { message = "The Cyber revenue schedule was not found." })
                : File(file.Content, file.ContentType, file.FileName);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (FileNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
    }

    [HttpDelete("quotations/{quoteId:long}/{quotationId:long}/revenue-schedule")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteCyberRevenueSchedule(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        try
        {
            return await _service.DeleteRevenueFileAsync(
                quoteId, quotationId, accessContext, cancellationToken)
                ? NoContent()
                : NotFound(new { message = "The Cyber revenue schedule was not found." });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (IOException exception)
        {
            return Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "The revenue schedule metadata was removed but its file could not be deleted.",
                detail: exception.Message);
        }
    }

    private bool TryGetActorId(out long actorId)
    {
        var identifier = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");
        return long.TryParse(identifier, NumberStyles.None, CultureInfo.InvariantCulture, out actorId)
            && actorId > 0;
    }

    private bool TryGetAccessContext(
        out CyberAccessContext accessContext,
        out IActionResult? failure)
    {
        accessContext = default!;
        failure = null;
        if (!TryGetActorId(out var actorId))
        {
            failure = Unauthorized(new { message = "The authenticated account is missing a valid user ID." });
            return false;
        }

        if (!int.TryParse(User.FindFirstValue("loginType"), NumberStyles.None,
                CultureInfo.InvariantCulture, out var loginType) || loginType <= 0 ||
            !int.TryParse(User.FindFirstValue("locationId"), NumberStyles.None,
                CultureInfo.InvariantCulture, out var assignedLocationId) || assignedLocationId <= 0)
        {
            failure = Unauthorized(new { message = "The authenticated account is missing a valid login type or location." });
            return false;
        }

        var locationId = assignedLocationId;
        if (Request.Headers.TryGetValue("X-Location-Id", out var requestedLocation))
        {
            if (!int.TryParse(requestedLocation.FirstOrDefault(), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var parsedLocation))
            {
                failure = BadRequest(new { message = "X-Location-Id must be zero or a valid location ID." });
                return false;
            }

            if (loginType == 1 && assignedLocationId == 1)
                locationId = parsedLocation;
            else if (parsedLocation != assignedLocationId)
            {
                failure = Forbid();
                return false;
            }
        }

        if (locationId == 0 && loginType != 1)
        {
            failure = Forbid();
            return false;
        }

        accessContext = new CyberAccessContext(actorId, loginType, locationId, assignedLocationId);
        return true;
    }
}
