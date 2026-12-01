using System.Security.Claims;
using ArronInsurance.Api.DTOs.AllRisk;
using ArronInsurance.Api.Services.AllRisk;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers.AllRisk;

[ApiController]
[Route("api/all-risk")]
[Authorize]
public sealed class AllRiskQuoteController : ControllerBase
{
    private readonly IAllRiskQuoteService _quoteService;
    private readonly AllRiskDocumentService _documentService;

    public AllRiskQuoteController(
        IAllRiskQuoteService quoteService,
        AllRiskDocumentService documentService)
    {
        _quoteService = quoteService;
        _documentService = documentService;
    }

    [HttpGet("view-all-risk-quotation")]
    [HttpGet("quotes")]
    public async Task<IActionResult> GetQuotes(CancellationToken cancellationToken)
    {
        if (!TryGetUserContext(out var context, out var error))
            return Unauthorized(new { success = false, message = error });

        if (!TryGetRequestedLocationId(context, out var locationId, out var locationFailure))
            return locationFailure!;

        return Ok(await _quoteService.GetQuotesAsync(
            context.LoginId,
            context.LoginType,
            locationId,
            cancellationToken));
    }

    [HttpGet("view-all-risk-quotation/{quoteId:long}")]
    [HttpGet("quotes/{quoteId:long}")]
    public async Task<IActionResult> GetQuote(
        long quoteId,
        [FromQuery] long? quotationId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || quotationId is <= 0)
            return BadRequest(new { success = false, message = "Valid quote and quotation IDs are required." });
        if (!TryGetUserContext(out var context, out var error))
            return Unauthorized(new { success = false, message = error });

        if (!TryGetRequestedLocationId(context, out var locationId, out var locationFailure))
            return locationFailure!;

        var quote = await _quoteService.GetQuoteAsync(
            quoteId,
            quotationId,
            context.LoginId,
            context.LoginType,
            locationId,
            cancellationToken);
        return quote is null
            ? NotFound(new { success = false, message = "AllRisk quotation not found." })
            : Ok(quote);
    }

    [HttpPost("save-quotation")]
    public async Task<IActionResult> SaveQuotation(
        [FromBody] AllRiskQuoteSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (request.QuoteId.HasValue || request.QuotationId.HasValue)
            return BadRequest(new { success = false, message = "A new quotation must not include quote or quotation IDs." });
        return await SaveQuoteRequestAsync(request, cancellationToken);
    }

    [HttpPut("update-quotation")]
    public async Task<IActionResult> UpdateQuotation(
        [FromBody] AllRiskQuoteSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (request.QuoteId is null or <= 0 || request.QuotationId is null or <= 0)
            return BadRequest(new { success = false, message = "Valid quote and quotation IDs are required to update a quotation." });
        return await SaveQuoteRequestAsync(request, cancellationToken);
    }

    [HttpDelete("quotes/{quoteId:long}")]
    public async Task<IActionResult> DeleteQuotation(
        long quoteId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0)
            return BadRequest(new { success = false, message = "A valid quote ID is required." });
        if (!TryGetUserContext(out var context, out var error))
            return Unauthorized(new { success = false, message = error });

        if (!TryGetRequestedLocationId(context, out var locationId, out var locationFailure))
            return locationFailure!;

        if (!await _quoteService.DeleteQuoteAsync(
            quoteId,
            context.LoginId,
            context.LoginType,
            locationId,
            cancellationToken))
            return NotFound(new { success = false, message = "AllRisk quotation not found." });

        return Ok(new { success = true, message = "Quotation deleted successfully." });
    }

    [HttpPost("slips/{quoteId:long}/mark-generated")]
    public async Task<IActionResult> MarkSlipGenerated(
        long quoteId,
        [FromQuery] long quotationId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { success = false, message = "Valid quote and quotation IDs are required." });
        if (!TryGetUserContext(out var context, out var error))
            return Unauthorized(new { success = false, message = error });

        if (!TryGetRequestedLocationId(context, out var locationId, out var locationFailure))
            return locationFailure!;

        if (!await _quoteService.MarkSlipGeneratedAsync(
            quoteId,
            quotationId,
            context.LoginId,
            context.LoginType,
            locationId,
            cancellationToken))
            return NotFound(new { success = false, message = "AllRisk quotation not found." });

        return Ok(new AllRiskSlipGeneratedResponse("Slip generation recorded."));
    }

    [HttpGet("slips/{quoteId:long}/export")]
    public async Task<IActionResult> ExportSlip(
        long quoteId,
        [FromQuery] long quotationId,
        [FromQuery] string? format,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { success = false, message = "Valid quote and quotation IDs are required." });
        if (!TryGetUserContext(out var context, out var error))
            return Unauthorized(new { success = false, message = error });

        if (!TryGetRequestedLocationId(context, out var locationId, out var locationFailure))
            return locationFailure!;

        var slip = await _quoteService.GetSlipAsync(
            quoteId,
            quotationId,
            context.LoginId,
            context.LoginType,
            locationId,
            cancellationToken);
        if (slip is null)
            return NotFound(new { success = false, message = "AllRisk quotation not found." });

        var document = format?.Trim().ToLowerInvariant() switch
        {
            "xlsx" => _documentService.CreateExcel(slip),
            "doc" => _documentService.CreateWord(slip),
            "pdf" => _documentService.CreatePdf(slip),
            _ => null
        };
        if (document is null)
            return BadRequest(new { success = false, message = "Format must be xlsx, doc, or pdf." });

        return File(document.Content, document.ContentType, document.FileName);
    }

    private async Task<IActionResult> SaveQuoteRequestAsync(
        AllRiskQuoteSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserContext(out var context, out var error))
            return Unauthorized(new { success = false, message = error });

        if (!TryGetRequestedLocationId(context, out var locationId, out var locationFailure))
            return locationFailure!;

        try
        {
            return Ok(await _quoteService.SaveQuoteAsync(
                request,
                context.LoginId,
                context.LoginType,
                locationId,
                cancellationToken));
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

    private bool TryGetUserContext(out AllRiskUserContext context, out string error)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!long.TryParse(userId, out var loginId) || loginId <= 0)
        {
            context = default;
            error = "The authenticated user identity is missing or invalid.";
            return false;
        }

        if (!int.TryParse(User.FindFirstValue("loginType"), out var loginType) || loginType <= 0)
        {
            context = default;
            error = "The authenticated account does not have a valid login type.";
            return false;
        }

        if (!int.TryParse(User.FindFirstValue("locationId"), out var locationId) || locationId <= 0)
        {
            context = default;
            error = "The authenticated account does not have an assigned location.";
            return false;
        }

        context = new AllRiskUserContext(loginId, loginType, locationId);
        error = "";
        return true;
    }

    private bool TryGetRequestedLocationId(
        AllRiskUserContext context,
        out int locationId,
        out IActionResult? failure)
    {
        locationId = context.LocationId;
        failure = null;
        if (context.LocationId != 1 ||
            !Request.Headers.TryGetValue("X-Location-Id", out var requestedLocation) ||
            string.IsNullOrWhiteSpace(requestedLocation.FirstOrDefault()))
            return true;

        if (context.LoginType != 1)
        {
            failure = Forbid();
            return false;
        }

        if (!int.TryParse(requestedLocation.FirstOrDefault(), out locationId) || locationId < 0)
        {
            failure = BadRequest(new { success = false, message = "X-Location-Id must be a valid location ID." });
            return false;
        }
        return true;
    }

    private readonly record struct AllRiskUserContext(long LoginId, int LoginType, int LocationId);
}
