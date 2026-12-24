using System.Security.Claims;
using ArronInsurance.Api.DTOs.CGL;
using ArronInsurance.Api.DTOs.DirectorsOfficers;
using ArronInsurance.Api.Services.DirectorsOfficers;
using ArronInsurance.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers.DirectorsOfficers;

[ApiController]
[Route("api/directors-officers")]
[Authorize]
public sealed class DirectorsOfficersController : ControllerBase
{
    private readonly IDirectorsOfficersService _service;
    private readonly ICommonLookupService _commonLookupService;
    private readonly DirectorsOfficersDocumentService _documentService;
    private readonly ICglService _sharedEmailService;

    public DirectorsOfficersController(
        IDirectorsOfficersService service,
        ICommonLookupService commonLookupService,
        DirectorsOfficersDocumentService documentService,
        ICglService sharedEmailService)
    {
        _service = service;
        _commonLookupService = commonLookupService;
        _documentService = documentService;
        _sharedEmailService = sharedEmailService;
    }

    [HttpGet("recipient-search")]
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

    [HttpGet("coverage-options")]
    [ProducesResponseType<IReadOnlyList<DirectorsOfficersOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCoverageOptions(CancellationToken cancellationToken)
    {
        return Ok(await _service.GetOptionsAsync(cancellationToken));
    }

    [HttpGet("quotations")]
    [ProducesResponseType<DirectorsOfficersQuoteListPage>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchQuotations(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] DateTime? generatedFrom = null,
        [FromQuery] DateTime? generatedTo = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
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

    [HttpGet("quotations/{quoteId:long}")]
    [ProducesResponseType<DirectorsOfficersQuoteDetails>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetQuotationDetails(
        long quoteId,
        [FromQuery] long? quotationId,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        try
        {
            var quote = await _service.GetAsync(quoteId, accessContext, quotationId, cancellationToken);
            return quote is null
                ? NotFound(new { message = "D&O quotation was not found or is outside your access." })
                : Ok(quote);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("quotations")]
    [ProducesResponseType<DirectorsOfficersSaveResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateQuotation(
        [FromBody] DirectorsOfficersQuoteSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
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

    [HttpPut("quotations/{quoteId:long}/{quotationId:long}")]
    [ProducesResponseType<DirectorsOfficersSaveResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateQuotation(
        long quoteId,
        long quotationId,
        [FromBody] DirectorsOfficersQuoteSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        try
        {
            var result = await _service.UpdateAsync(quoteId, quotationId, request, accessContext, cancellationToken);
            return result is null
                ? NotFound(new { message = "D&O quotation was not found, changed, or is outside your access." })
                : Ok(result);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpDelete("quotations/{quoteId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ArchiveQuotation(long quoteId, CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        try
        {
            return await _service.DeleteAsync(quoteId, accessContext, cancellationToken)
                ? NoContent()
                : NotFound(new { message = "D&O quotation was not found or is outside your access." });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("quotations/{quoteId:long}/{quotationId:long}/generate")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkQuotationAsGenerated(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;
        try
        {
            return await _service.MarkGeneratedAsync(quoteId, quotationId, accessContext, cancellationToken)
                ? Ok(new { message = "D&O quotation marked as generated." })
                : NotFound(new { message = "Quotation was not found or required policy details are incomplete." });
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
    public async Task<IActionResult> ExportSlip(
        long quoteId,
        long quotationId,
        [FromQuery] string? format,
        CancellationToken cancellationToken)
    {
        if (!TryGetAccessContext(out var accessContext, out var accessFailure))
            return accessFailure!;

        var quote = await _service.GetAsync(quoteId, accessContext, quotationId, cancellationToken);
        if (quote is null)
            return NotFound(new { message = "D&O quotation was not found or is outside your access." });
        if (!string.Equals(quote.Status, "Generated", StringComparison.Ordinal))
            return Conflict(new { message = "Generate the D&O quotation before exporting its slip." });

        var insuranceCompanies = await _commonLookupService.GetInsuranceCompaniesAsync(cancellationToken);
        var insuranceCompany = insuranceCompanies.FirstOrDefault(company => company.Id == quote.InsuranceCompanyId);
        if (insuranceCompany is null)
            return Conflict(new { message = "The quotation's insurance company is no longer available." });

        var options = await _service.GetOptionsAsync(cancellationToken);
        DirectorsOfficersGeneratedFile document;
        try
        {
            document = _documentService.Create(quote, insuranceCompany.CompanyName, options, format ?? "");
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }

        return File(document.Content, document.ContentType, document.FileName);
    }

    private bool TryGetActorId(out long actorId)
    {
        var identifier = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");
        return long.TryParse(identifier, out actorId) && actorId > 0;
    }

    private bool TryGetAccessContext(
        out DirectorsOfficersAccessContext accessContext,
        out IActionResult? failure)
    {
        accessContext = default!;
        failure = null;
        if (!TryGetActorId(out var actorId))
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

        accessContext = new DirectorsOfficersAccessContext(
            actorId,
            loginType,
            locationId,
            assignedLocationId);
        return true;
    }
}
