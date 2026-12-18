using System.Security.Claims;
using ArronInsurance.Api.DTOs.Fidelity;
using ArronInsurance.Api.Repositories.Fidelity;
using ArronInsurance.Api.Services;
using ArronInsurance.Api.Services.Fidelity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers.Fidelity;

[ApiController]
[Route("api/fidelity")]
[Authorize]
public sealed class FidelityQuotationController : ControllerBase
{
    private readonly IFidelityQuotationService _service;
    private readonly ICommonLookupService _commonLookupService;
    private readonly ICglService _sharedEmailService;
    private readonly FidelityDocumentService _documentService;

    public FidelityQuotationController(
        IFidelityQuotationService service,
        ICommonLookupService commonLookupService,
        ICglService sharedEmailService,
        FidelityDocumentService documentService)
    {
        _service = service;
        _commonLookupService = commonLookupService;
        _sharedEmailService = sharedEmailService;
        _documentService = documentService;
    }

    [HttpGet("insurance-companies")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetInsuranceCompanies(CancellationToken cancellationToken)
    {
        return Ok(await _commonLookupService.GetInsuranceCompaniesAsync(cancellationToken));
    }

    [HttpGet("email-recipients")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SearchEmailRecipients(
        [FromQuery] string? searchTerm,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out _, out var failure))
            return failure!;
        if (string.IsNullOrWhiteSpace(searchTerm))
            return BadRequest(new { message = "Search term is required." });

        try
        {
            return Ok(await _sharedEmailService.SearchEmailRecipientsAsync(
                searchTerm, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("quotations/list")]
    [ProducesResponseType<FidelityQuotationListPage>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetQuotations(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] DateOnly? generatedFrom = null,
        [FromQuery] DateOnly? generatedTo = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetAccessContext(out var accessContext, out var failure))
            return failure!;

        try
        {
            return Ok(await _service.GetListAsync(
                page, pageSize, search, generatedFrom, generatedTo, accessContext, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpDelete("quotations/{quoteId:long}/{quotationId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ArchiveQuotation(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var failure))
            return failure!;

        try
        {
            return await _service.ArchiveAsync(
                    quoteId, quotationId, accessContext, cancellationToken)
                ? NoContent()
                : NotFound(new { message = "Fidelity quotation was not found or is outside your access." });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("quotations/get/{quoteId:long}/{quotationId:long}")]
    [ProducesResponseType<FidelityQuotationDetails>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetQuotationDetails(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var failure))
            return failure!;

        try
        {
            var quote = await _service.GetAsync(
                quoteId, quotationId, accessContext, cancellationToken);
            return quote is null
                ? NotFound(new { message = "Fidelity quotation was not found or is outside your access." })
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
    public async Task<IActionResult> ExportQuotation(
        long quoteId,
        long quotationId,
        [FromQuery] string? format,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var failure))
            return failure!;

        try
        {
            var quote = await _service.GetAsync(
                quoteId, quotationId, accessContext, cancellationToken);
            if (quote is null)
                return NotFound(new { message = "Fidelity quotation was not found or is outside your access." });
            if (!string.Equals(quote.Status, "Generated", StringComparison.OrdinalIgnoreCase))
                return Conflict(new { message = "Generate the Fidelity quotation before exporting its slip." });

            var insurers = await _commonLookupService.GetInsuranceCompaniesAsync(cancellationToken);
            var insurer = insurers.FirstOrDefault(company => company.Id == quote.InsuranceCompanyId);
            if (insurer is null)
                return Conflict(new { message = "The quotation's insurance company is no longer available." });

            var file = _documentService.Create(quote, insurer.CompanyName, format ?? string.Empty);
            return File(file.Content, file.ContentType, file.FileName);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("quotations/save")]
    [ProducesResponseType<FidelityQuotationSaveResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateQuotation(
        [FromBody] FidelityQuotationSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var failure))
            return failure!;

        try
        {
            var result = await _service.CreateAsync(request, accessContext, cancellationToken);
            return CreatedAtAction(
                nameof(GetQuotationDetails),
                new { quoteId = result.QuoteId, quotationId = result.QuotationId },
                result);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPut("quotations/update/{quoteId:long}/{quotationId:long}")]
    [ProducesResponseType<FidelityQuotationSaveResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateQuotation(
        long quoteId,
        long quotationId,
        [FromBody] FidelityQuotationSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var failure))
            return failure!;

        try
        {
            var result = await _service.UpdateAsync(
                quoteId, quotationId, request, accessContext, cancellationToken);
            return result is null
                ? NotFound(new { message = "Fidelity quotation was not found or is outside your access." })
                : Ok(result);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (FidelityQuotationConcurrencyException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpPost("quotations/generate/{quoteId:long}/{quotationId:long}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkQuotationGenerated(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var failure))
            return failure!;

        try
        {
            return await _service.MarkGeneratedAsync(
                    quoteId, quotationId, accessContext, cancellationToken)
                ? Ok(new { message = "Fidelity quotation marked as generated." })
                : NotFound(new { message = "Fidelity quotation was not found or could not be generated." });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    private bool TryGetAccessContext(
        out FidelityAccessContext accessContext,
        out IActionResult? failure)
    {
        accessContext = default!;
        failure = null;
        var identifier = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");
        if (!long.TryParse(identifier, out var actorId) || actorId <= 0)
        {
            failure = Unauthorized(new { message = "The authenticated account is missing a valid user ID." });
            return false;
        }

        if (!int.TryParse(User.FindFirstValue("loginType"), out var loginType) || loginType <= 0 ||
            !int.TryParse(User.FindFirstValue("locationId"), out var assignedLocationId) ||
            assignedLocationId <= 0)
        {
            failure = Unauthorized(new { message = "The authenticated account is missing a valid login type or location." });
            return false;
        }

        var locationId = assignedLocationId;
        if (Request.Headers.TryGetValue("X-Location-Id", out var requestedLocation))
        {
            if (!int.TryParse(requestedLocation.FirstOrDefault(), out var parsedLocation) || parsedLocation < 0)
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

        accessContext = new FidelityAccessContext(actorId, loginType, locationId, assignedLocationId);
        return true;
    }
}
