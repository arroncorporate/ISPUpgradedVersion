using System.Security.Claims;
using ArronInsurance.Api.DTOs.Money;
using ArronInsurance.Api.Repositories.Money;
using ArronInsurance.Api.Services;
using ArronInsurance.Api.Services.Money;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers.Money;

[ApiController]
[Route("api/money")]
[Authorize]
public sealed class MoneyQuotationController : ControllerBase
{
    private readonly IMoneyQuotationService _service;
    private readonly ICommonLookupService _commonLookupService;
    private readonly MoneyDocumentService _documentService;

    public MoneyQuotationController(
        IMoneyQuotationService service,
        ICommonLookupService commonLookupService,
        MoneyDocumentService documentService)
    {
        _service = service;
        _commonLookupService = commonLookupService;
        _documentService = documentService;
    }

    [HttpPost("quotations/save")]
    [ProducesResponseType<MoneyQuotationSaveResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateQuotation(
        [FromBody] MoneyQuotationSaveRequest request,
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
    [ProducesResponseType<MoneyQuotationSaveResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateQuotation(
        long quoteId,
        long quotationId,
        [FromBody] MoneyQuotationSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var failure))
            return failure!;

        try
        {
            var result = await _service.UpdateAsync(
                quoteId, quotationId, request, accessContext, cancellationToken);
            return result is null
                ? NotFound(new { message = "Money quotation was not found or is outside your access." })
                : Ok(result);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (MoneyQuotationConcurrencyException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpGet("quotations/get/{quoteId:long}/{quotationId:long}")]
    [ProducesResponseType<MoneyQuotationDetails>(StatusCodes.Status200OK)]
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
                ? NotFound(new { message = "Money quotation was not found or is outside your access." })
                : Ok(quote);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("quotations/list")]
    [ProducesResponseType<MoneyQuotationListPage>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetQuotations(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        [FromQuery] DateOnly? generatedFrom = null,
        [FromQuery] DateOnly? generatedTo = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetAccessContext(out var accessContext, out var failure))
            return failure!;

        try
        {
            return Ok(await _service.GetListAsync(
                page, pageSize, search, status, generatedFrom, generatedTo,
                accessContext, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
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
                ? Ok(new { message = "Money quotation marked as generated." })
                : NotFound(new { message = "Money quotation was not found or could not be generated." });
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
                : NotFound(new { message = "Money quotation was not found or is outside your access." });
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
                return NotFound(new { message = "Money quotation was not found or is outside your access." });
            if (!string.Equals(quote.Status, "Generated", StringComparison.OrdinalIgnoreCase))
                return Conflict(new { message = "Generate the Money quotation before exporting its slip." });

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

    private bool TryGetAccessContext(
        out MoneyAccessContext accessContext,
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

        accessContext = new MoneyAccessContext(actorId, loginType, locationId, assignedLocationId);
        return true;
    }
}
