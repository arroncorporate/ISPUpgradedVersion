using System.Security.Claims;
using ArronInsurance.Api.DTOs.Burglary;
using ArronInsurance.Api.Services.Burglary;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers.Burglary;

[ApiController]
[Route("api/burglary")]
[Authorize]
public sealed class BurglaryQuotationController : ControllerBase
{
    private readonly IBurglaryQuotationService _service;
    private readonly BurglaryDocumentService _documentService;

    public BurglaryQuotationController(
        IBurglaryQuotationService service,
        BurglaryDocumentService documentService)
    {
        _service = service;
        _documentService = documentService;
    }

    [HttpGet("quotations")]
    [ProducesResponseType<BurglaryQuotationListPage>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetQuotations(
        [FromQuery] int page = 1,
        [FromQuery] string? searchMode = null,
        [FromQuery] int? month = null,
        [FromQuery] int? year = null,
        [FromQuery] string? insuredName = null,
        [FromQuery] DateOnly? generateDate = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetUserContext(out var userId, out var loginType, out var locationId))
            return Unauthorized(new { message = "The authenticated account is missing Burglary access context." });

        if (locationId == 1 &&
            Request.Headers.TryGetValue("X-Location-Id", out var requestedLocation) &&
            !string.IsNullOrWhiteSpace(requestedLocation.FirstOrDefault()))
        {
            if (loginType != 1)
                return Forbid();
            if (!int.TryParse(requestedLocation.FirstOrDefault(), out locationId) || locationId < 0)
                return BadRequest(new { message = "X-Location-Id must be a valid location ID." });
        }

        try
        {
            return Ok(await _service.GetQuotationsAsync(
                new BurglaryQuotationListQuery(
                    page,
                    searchMode,
                    month,
                    year,
                    insuredName,
                    generateDate),
                userId,
                loginType,
                locationId,
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("quotations/{quoteId:long}/{quotationId:long}")]
    [ProducesResponseType<BurglaryQuotationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetQuotation(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "Valid quote and quotation IDs are required." });
        if (!TryGetUserContext(out var userId, out var loginType, out var locationId))
            return Unauthorized(new { message = "The authenticated account is missing Burglary access context." });

        var quotation = await _service.GetAsync(
            quoteId,
            quotationId,
            userId,
            loginType,
            locationId,
            cancellationToken);
        return quotation is null
            ? NotFound(new { message = "The Burglary quotation was not found or is outside your access." })
            : Ok(quotation);
    }

    [HttpPost("slips/{quoteId:long}/{quotationId:long}/mark-generated")]
    [ProducesResponseType<BurglarySlipGeneratedResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkSlipGenerated(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "Valid quote and quotation IDs are required." });
        if (!TryGetUserContext(out var userId, out var loginType, out var locationId))
            return Unauthorized(new { message = "The authenticated account is missing Burglary access context." });

        var marked = await _service.MarkSlipGeneratedAsync(
            quoteId,
            quotationId,
            userId,
            loginType,
            locationId,
            cancellationToken);
        return marked
            ? Ok(new BurglarySlipGeneratedResponse("Slip generation recorded."))
            : NotFound(new { message = "The Burglary quotation was not found or is outside your access." });
    }

    [HttpDelete("quotations/{quoteId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteQuotation(
        long quoteId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0)
            return BadRequest(new { message = "A valid quote ID is required." });
        if (!TryGetUserContext(out var userId, out var loginType, out var locationId))
            return Unauthorized(new { message = "The authenticated account is missing Burglary access context." });

        return await _service.DeleteAsync(
            quoteId,
            userId,
            loginType,
            locationId,
            cancellationToken)
            ? NoContent()
            : NotFound(new { message = "The Burglary quotation was not found or is outside your access." });
    }

    [HttpGet("slips/{quoteId:long}/{quotationId:long}/export")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportSlip(
        long quoteId,
        long quotationId,
        [FromQuery] string? format,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "Valid quote and quotation IDs are required." });
        if (!TryGetUserContext(out var userId, out var loginType, out var locationId))
            return Unauthorized(new { message = "The authenticated account is missing Burglary access context." });

        var quotation = await _service.GetAsync(
            quoteId,
            quotationId,
            userId,
            loginType,
            locationId,
            cancellationToken);
        if (quotation is null)
            return NotFound(new { message = "The Burglary quotation was not found or is outside your access." });

        var document = format?.Trim().ToLowerInvariant() switch
        {
            "xlsx" => _documentService.CreateExcel(quotation),
            "doc" => _documentService.CreateWord(quotation),
            "pdf" => _documentService.CreatePdf(quotation),
            _ => null
        };
        return document is null
            ? BadRequest(new { message = "Format must be xlsx, doc, or pdf." })
            : File(document.Content, document.ContentType, document.FileName);
    }

    [HttpPost("quotations")]
    [ProducesResponseType<BurglaryQuotationSaveResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SaveQuotation(
        [FromBody] BurglaryQuotationSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserContext(out var userId, out var loginType, out var locationId))
            return Unauthorized(new { message = "The authenticated account is missing Burglary access context." });

        try
        {
            var result = await _service.SaveAsync(
                request,
                null,
                null,
                userId,
                loginType,
                locationId,
                cancellationToken);
            return CreatedAtAction(
                nameof(GetQuotation),
                new { quoteId = result.QuoteId, quotationId = result.QuotationId },
                result);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPut("quotations/{quoteId:long}/{quotationId:long}")]
    [ProducesResponseType<BurglaryQuotationSaveResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateQuotation(
        long quoteId,
        long quotationId,
        [FromBody] BurglaryQuotationSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "Valid quote and quotation IDs are required." });
        if (!TryGetUserContext(out var userId, out var loginType, out var locationId))
            return Unauthorized(new { message = "The authenticated account is missing Burglary access context." });

        try
        {
            return Ok(await _service.SaveAsync(
                request,
                quoteId,
                quotationId,
                userId,
                loginType,
                locationId,
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
    }

    [HttpPost("quotations/{quoteId:long}/{quotationId:long}/location-file")]
    [RequestSizeLimit(21 * 1024 * 1024)]
    [ProducesResponseType<BurglaryLocationFileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SaveLocationFile(
        long quoteId,
        long quotationId,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "Valid quote and quotation IDs are required." });
        if (file is null)
            return BadRequest(new { message = "Select a location file to upload." });
        if (!TryGetUserContext(out var userId, out var loginType, out var locationId))
            return Unauthorized(new { message = "The authenticated account is missing Burglary access context." });

        try
        {
            return Ok(await _service.SaveLocationFileAsync(
                quoteId,
                quotationId,
                file,
                userId,
                loginType,
                locationId,
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
    }

    [HttpGet("quotations/{quoteId:long}/{quotationId:long}/location-file")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLocationFile(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "Valid quote and quotation IDs are required." });
        if (!TryGetUserContext(out var userId, out var loginType, out var locationId))
            return Unauthorized(new { message = "The authenticated account is missing Burglary access context." });

        BurglaryFileDownload? download;
        try
        {
            download = await _service.GetLocationFileAsync(
                quoteId,
                quotationId,
                userId,
                loginType,
                locationId,
                cancellationToken);
        }
        catch (FileNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        if (download is null)
            return NotFound(new { message = "No location file is attached to this quotation." });
        return File(download.Content, download.ContentType, download.FileName);
    }

    [HttpDelete("quotations/{quoteId:long}/{quotationId:long}/location-file")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteLocationFile(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "Valid quote and quotation IDs are required." });
        if (!TryGetUserContext(out var userId, out var loginType, out var locationId))
            return Unauthorized(new { message = "The authenticated account is missing Burglary access context." });

        return await _service.DeleteLocationFileAsync(
            quoteId,
            quotationId,
            userId,
            loginType,
            locationId,
            cancellationToken)
            ? NoContent()
            : NotFound(new { message = "No location file is attached to this quotation." });
    }

    private bool TryGetUserContext(out long userId, out int loginType, out int officeLocationId)
    {
        var identifier = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        var hasUserId = long.TryParse(identifier, out userId);
        var hasLoginType = int.TryParse(User.FindFirstValue("loginType"), out loginType);
        var hasLocation = int.TryParse(User.FindFirstValue("locationId"), out officeLocationId);
        if (hasUserId && hasLoginType && hasLocation &&
            userId > 0 && loginType == 1 && officeLocationId == 1 &&
            Request.Headers.TryGetValue("X-Location-Id", out var selectedLocation) &&
            int.TryParse(selectedLocation.FirstOrDefault(), out var selectedLocationId) &&
            selectedLocationId > 0)
        {
            officeLocationId = selectedLocationId;
        }
        return hasUserId && userId > 0 &&
               hasLoginType && loginType > 0 &&
               hasLocation && officeLocationId > 0;
    }
}
