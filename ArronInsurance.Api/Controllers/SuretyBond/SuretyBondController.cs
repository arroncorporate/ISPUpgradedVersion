using System.Net.Mail;
using System.Security.Claims;
using ArronInsurance.Api.DTOs.CGL;
using ArronInsurance.Api.DTOs.SuretyBond;
using ArronInsurance.Api.Services;
using ArronInsurance.Api.Services.SuretyBond;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers.SuretyBond;

[ApiController]
[Route("api/surety-bond")]
[Authorize]
public sealed class SuretyBondController : ControllerBase
{

    private readonly ISuretyBondService _service;
    private readonly ICglService _sharedEmailService;

    public SuretyBondController(ISuretyBondService service, ICglService sharedEmailService)
    {
        _service = service;
        _sharedEmailService = sharedEmailService;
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

    [HttpGet("quotes")]
    [ProducesResponseType<SuretyBondQuoteListPage>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetQuotes(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] string? bondType = null,
        [FromQuery] string? status = null,
        [FromQuery] DateTime? createdFrom = null,
        [FromQuery] DateTime? createdTo = null,
        [FromQuery] DateTime? submissionFrom = null,
        [FromQuery] DateTime? submissionTo = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetActorId(out var actorId))
            return Unauthorized(new { message = "The authenticated account is missing a valid user ID." });

        try
        {
            return Ok(await _service.GetListAsync(
                new SuretyBondQuoteListQuery(
                    page,
                    pageSize,
                    search,
                    bondType,
                    status,
                    createdFrom,
                    createdTo,
                    submissionFrom,
                    submissionTo),
                actorId,
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("quotes/{quoteId:long}")]
    [ProducesResponseType<SuretyBondQuoteDetails>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetQuote(
        long quoteId,
        [FromQuery] long? quotationId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0)
            return BadRequest(new { message = "A valid quotation ID is required." });
        if (!TryGetActorId(out var actorId))
            return Unauthorized(new { message = "The authenticated account is missing a valid user ID." });
        if (quotationId is <= 0)
            return BadRequest(new { message = "A valid quotation ID is required." });
        var quote = await _service.GetAsync(quoteId, actorId, cancellationToken, quotationId);
        return quote is null
            ? NotFound(new { message = "The Surety Bond RFQ was not found or is outside your access." })
            : Ok(quote);
    }

    [HttpPost("quotes")]
    [ProducesResponseType<SuretyBondSaveResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateQuote(
        [FromBody] SuretyBondSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorId))
            return Unauthorized(new { message = "The authenticated account is missing a valid user ID." });
        try
        {
            var result = await _service.CreateAsync(request, actorId, cancellationToken);
            return CreatedAtAction(
                nameof(GetQuote),
                new { quoteId = result.QuoteId, quotationId = result.QuotationId },
                result);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPut("quotes/{quoteId:long}")]
    [ProducesResponseType<SuretyBondSaveResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateQuote(
        long quoteId,
        [FromBody] SuretyBondSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0)
            return BadRequest(new { message = "A valid quotation ID is required." });
        if (!TryGetActorId(out var actorId))
            return Unauthorized(new { message = "The authenticated account is missing a valid user ID." });
        try
        {
            var result = await _service.UpdateAsync(quoteId, request, actorId, cancellationToken);
            return result is null
                ? NotFound(new { message = "The Surety Bond RFQ was not found, is not editable, or has changed." })
                : Ok(result);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("quotes/{quoteId:long}/documents")]
    [RequestSizeLimit(21 * 1024 * 1024)]
    [ProducesResponseType<SuretyBondDocumentSaveResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> UploadDocument(
        long quoteId,
        [FromForm] string documentType,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0)
            return BadRequest(new { message = "A valid quotation ID is required." });
        if (!TryGetActorId(out var actorId))
            return Unauthorized(new { message = "The authenticated account is missing a valid user ID." });
        if (file is null)
            return BadRequest(new { message = "Select a supporting document." });
        try
        {
            var result = await _service.AddDocumentAsync(
                quoteId,
                documentType,
                file,
                actorId,
                cancellationToken);
            return CreatedAtAction(
                nameof(GetDocument),
                new { quoteId, documentId = result.DocumentId },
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
        catch (SuretyBondConflictException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpGet("quotes/{quoteId:long}/documents/{documentId:long}")]
    public async Task<IActionResult> GetDocument(
        long quoteId,
        long documentId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || documentId <= 0)
            return BadRequest(new { message = "Valid quotation and document IDs are required." });
        if (!TryGetActorId(out var actorId))
            return Unauthorized(new { message = "The authenticated account is missing a valid user ID." });
        try
        {
            var file = await _service.GetDocumentAsync(quoteId, documentId, actorId, cancellationToken);
            return file is null
                ? NotFound(new { message = "The supporting document was not found or is outside your access." })
                : File(file.Content, file.ContentType, file.FileName);
        }
        catch (FileNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
    }

    [HttpDelete("quotes/{quoteId:long}/documents/{documentId:long}")]
    public async Task<IActionResult> RemoveDocument(
        long quoteId,
        long documentId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || documentId <= 0)
            return BadRequest(new { message = "Valid quotation and document IDs are required." });
        if (!TryGetActorId(out var actorId))
            return Unauthorized(new { message = "The authenticated account is missing a valid user ID." });
        try
        {
            return await _service.RemoveDocumentAsync(quoteId, documentId, actorId, cancellationToken)
                ? NoContent()
                : NotFound(new { message = "The supporting document was not found or is outside your access." });
        }
        catch (IOException exception)
        {
            return Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "The document record was removed but its stored file could not be deleted.",
                detail: exception.Message);
        }
    }

    [HttpGet("quotes/{quoteId:long}/export")]
    public async Task<IActionResult> Export(
        long quoteId,
        [FromQuery] string format,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0)
            return BadRequest(new { message = "A valid quotation ID is required." });
        if (!TryGetActorId(out var actorId))
            return Unauthorized(new { message = "The authenticated account is missing a valid user ID." });
        try
        {
            var file = await _service.ExportAsync(quoteId, format, actorId, cancellationToken);
            return file is null
                ? NotFound(new { message = "The Surety Bond RFQ was not found or has changed." })
                : File(file.Content, file.ContentType, file.FileName);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpPost("quotes/{quoteId:long}/email")]
    public async Task<IActionResult> SendEmail(
        long quoteId,
        [FromBody] SuretyBondEmailRequest request,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0)
            return BadRequest(new { message = "A valid quotation ID is required." });
        if (!TryGetActorId(out var actorId))
            return Unauthorized(new { message = "The authenticated account is missing a valid user ID." });
        try
        {
            await _service.SendEmailAsync(quoteId, request, actorId, cancellationToken);
            return Ok(new SuretyBondMessageResponse("Surety Bond RFQ email sent."));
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
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = exception.Message });
        }
        catch (SmtpException)
        {
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new { message = "The email could not be sent. Check SMTP configuration and try again." });
        }
    }

    [HttpPost("quotes/{quoteId:long}/archive")]
    public async Task<IActionResult> Archive(long quoteId, CancellationToken cancellationToken)
    {
        if (quoteId <= 0)
            return BadRequest(new { message = "A valid quotation ID is required." });
        if (!TryGetActorId(out var actorId))
            return Unauthorized(new { message = "The authenticated account is missing a valid user ID." });
        return await _service.ArchiveAsync(quoteId, actorId, cancellationToken)
            ? NoContent()
            : NotFound(new { message = "The Surety Bond RFQ was not found or is outside your access." });
    }

    [HttpPost("quotes/{quoteId:long}/mark-generated")]
    [ProducesResponseType<SuretyBondMessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkGenerated(long quoteId, CancellationToken cancellationToken)
    {
        if (quoteId <= 0)
            return BadRequest(new { message = "A valid quotation ID is required." });
        if (!TryGetActorId(out var actorId))
            return Unauthorized(new { message = "The authenticated account is missing a valid user ID." });
        return await _service.MarkGeneratedAsync(quoteId, actorId, cancellationToken)
            ? Ok(new SuretyBondMessageResponse("Surety Bond RFQ marked as generated."))
            : NotFound(new { message = "The Surety Bond RFQ was not found, is outside your access, or is not ready to generate." });
    }

    private bool TryGetActorId(out long actorId)
    {
        var identifier = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");
        return long.TryParse(identifier, out actorId) && actorId > 0;
    }
}
