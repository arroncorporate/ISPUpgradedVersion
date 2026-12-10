using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Net.Mail;

namespace ArronInsurance.Api.Controllers;

[ApiController]
[Route("api/sat")]
[Authorize]
public class SatController : ControllerBase
{
    private readonly ISatService _sat;
    private readonly ICommonLookupService _common;
    private readonly ISatSlipService _satSlip;
    private readonly SatDocumentService _documentService;
    private readonly ISatEmailDirectoryService _emailDirectory;
    private readonly ISatEmailService _emailService;
    private readonly ILogger<SatController> _logger;

    public SatController(
        ISatService sat,
        ICommonLookupService common,
        ISatSlipService satSlip,
        SatDocumentService documentService,
        ISatEmailDirectoryService emailDirectory,
        ISatEmailService emailService,
        ILogger<SatController> logger)
    {
        _sat = sat;
        _common = common;
        _satSlip = satSlip;
        _documentService = documentService;
        _emailDirectory = emailDirectory;
        _emailService = emailService;
        _logger = logger;
    }

    // ── everything below this line is UNCHANGED from the existing file ──

    // FIX: Read both ID and Name from headers
    private long? SessionLoginId
    {
        get
        {
            if (Request.Headers.TryGetValue("X-Login-Id", out var headerValue)
                && long.TryParse(headerValue.FirstOrDefault(), out long v))
            {
                return v;
            }
            return null;
        }
    }

    private string? SessionLoginName
    {
        get
        {
            if (Request.Headers.TryGetValue("X-Login-Name", out var headerValue))
            {
                return headerValue.FirstOrDefault();
            }
            return null;
        }
    }

    private long? SessionLocationId =>
        HttpContext.Session.GetString("LocationID") is string s
        && long.TryParse(s, out long v) ? v : null;

    [HttpGet("lookups/clauses")]
    public async Task<IActionResult> GetClauses()
    {
        var data = await _sat.GetClausesAsync();
        return Ok(data);
    }

    [HttpPost("resolve-insured")]
    public async Task<IActionResult> ResolveInsured([FromBody] ResolveInsuredRequest req)
    {
        var (insuredName, insuredNames) =
            await _sat.ResolveInsuredNamesAsync(req.EntityId, req.CoCodes ?? []);
        return Ok(new { insuredName, insuredNames });
    }

    [HttpGet("view-sat-quotation")]
    [HttpGet("quotes")]
    public async Task<IActionResult> GetQuotes()
    {
        // User rights (Super Admin = all, Admin = own + users under them, others = own)
        // are applied in sp_getAll_SAT_New_Header using this login id.
        if (SessionLoginId is not long loginId || loginId <= 0)
            return BadRequest(new { success = false, message = "A valid X-Login-Id header is required." });

        var quotes = await _sat.GetQuotesAsync(loginId);
        return Ok(quotes);
    }

    [HttpGet("quotes/{quotationId:long}")]
    public async Task<IActionResult> GetQuotation(long quotationId)
    {
        var dto = await _sat.GetQuotationAsync(quotationId);
        return dto is null
            ? NotFound(new { message = "Quotation not found." })
            : Ok(dto);
    }

    [HttpDelete("quotes/{quotationId:long}")]
    public async Task<IActionResult> DeleteQuote(long quotationId)
    {
        if (quotationId <= 0)
            return BadRequest(new { success = false, message = "Invalid quotation ID." });

        if (!await _sat.DeleteQuoteAsync(quotationId))
            return NotFound(new { success = false, message = "Quotation not found." });

        return Ok(new { success = true, message = "Quotation deleted successfully." });
    }

    [HttpPost("save-quotation")]
    public async Task<IActionResult> Save([FromBody] SaveSatQuotationRequest req)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _sat.SaveQuotationAsync(req, SessionLocationId, SessionLoginId, SessionLoginName);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPut("update-quotation")]
    public async Task<IActionResult> Update([FromBody] SaveSatQuotationRequest req)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        if (req.QuotationId <= 0)
            return BadRequest(new { success = false, message = "A valid quotation ID is required to update." });

        var result = await _sat.SaveQuotationAsync(req, SessionLocationId, SessionLoginId, SessionLoginName);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("slips/{quoteId:long}/mark-generated")]
    public async Task<IActionResult> MarkSlip(
        long quoteId, [FromQuery] long quotationId)
    {
        var targetId = quotationId > 0 ? quotationId : quoteId;
        if (targetId <= 0)
            return BadRequest(new { success = false, message = "Valid quotation ID required." });

        await _sat.MarkSlipGeneratedAsync(targetId);
        return Ok(new MarkGeneratedResponse { Success = true, Message = "Slip generation recorded." });
    }

    [HttpPost("slips/{quoteId:long}/mark-placement")]
    public async Task<IActionResult> MarkPlacement(
        long quoteId, [FromQuery] long quotationId)
    {
        var targetId = quotationId > 0 ? quotationId : quoteId;
        if (targetId <= 0)
            return BadRequest(new { success = false, message = "Valid quotation ID required." });

        await _sat.MarkPlacementGeneratedAsync(targetId);
        return Ok(new MarkGeneratedResponse { Success = true, Message = "Placement generation recorded." });
    }

    [HttpPost("compare/{quotationId:long}")]
    public IActionResult AddToCompare(long quotationId)
    {
        const string key = "SATCompareList";
        var list = HttpContext.Session.GetObjectFromJson<List<long>>(key) ?? [];

        if (!list.Contains(quotationId))
        {
            list.Add(quotationId);
            HttpContext.Session.SetObjectAsJson(key, list);
            return Ok(new AddToCompareResponse
            {
                Success = true,
                Message = "Quotation added to comparison list."
            });
        }
        return Ok(new AddToCompareResponse
        {
            Success = false,
            Message = "Quotation is already in the comparison list."
        });
    }

    // ═══════════════════════════════════════════════════════════════════
    // NEW — Add To Compare: insurer responses for this SAT RFQ
    // Shape matches the IAR / PEEI comparison API:
    //   { success, data: [ { companyId, responseId, premiumInclGst, capacity, overallRemark, fields{}, details[] } ] }
    // ═══════════════════════════════════════════════════════════════════

    [HttpGet("rfq-comparison")]
    public async Task<IActionResult> RfqComparison([FromQuery] long quotationId)
    {
        if (quotationId <= 0)
            return BadRequest(new { success = false, message = "quotationId is required." });

        try
        {
            return Ok(new { success = true, data = await _satSlip.GetRfqComparisonAsync(quotationId) });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SAT comparison failed for quotation {QuotationId}", quotationId);
            return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = ex.Message });
        }
    }

    // ═══════════════════════════════════════════════════════════════════
    // NEW — Generate Slip: email recipient search
    // ═══════════════════════════════════════════════════════════════════

    [HttpGet("email-recipients")]
    [ProducesResponseType<IReadOnlyList<SatEmailRecipientDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchEmailRecipients(
        [FromQuery] string searchTerm,
        CancellationToken cancellationToken)
    {
        var recipients = await _emailDirectory.SearchRecipientsAsync(searchTerm, cancellationToken);
        return Ok(recipients);
    }

    // ═══════════════════════════════════════════════════════════════════
    // NEW — Generate Slip: export (Excel / Word / PDF)
    // ═══════════════════════════════════════════════════════════════════

    [HttpGet("slips/{quotationId:long}/export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportSlip(long quotationId, [FromQuery] string format)
    {
        if (quotationId <= 0)
            return BadRequest(new { success = false, message = "Invalid quotation ID." });

        var slip = await _satSlip.GetSlipAsync(quotationId);
        if (slip is null)
            return NotFound(new { success = false, message = "Quotation not found." });

        var normalizedFormat = string.IsNullOrWhiteSpace(format) ? "" : format.Trim().ToLowerInvariant();
        var document = normalizedFormat switch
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

    // ═══════════════════════════════════════════════════════════════════
    // NEW — Generate Slip: send mail (Excel + PDF attachments, plain text body)
    // ═══════════════════════════════════════════════════════════════════

    [HttpPost("slips/{quotationId:long}/email")]
    public async Task<IActionResult> EmailSlip(
        long quotationId,
        [FromBody] SatSlipEmailRequest request,
        CancellationToken cancellationToken)
    {
        if (quotationId <= 0)
            return BadRequest(new { success = false, message = "Invalid quotation ID." });

        var recipient = request.To?.Trim();
        if (string.IsNullOrWhiteSpace(recipient))
            return BadRequest(new { success = false, message = "Recipient is required." });

        if (!AreValidEmailAddresses(recipient) || !AreValidEmailAddresses(request.Cc))
            return BadRequest(new { success = false, message = "Enter valid email addresses for To and CC." });

        var slip = await _satSlip.GetSlipAsync(quotationId);
        if (slip is null)
            return NotFound(new { success = false, message = "Quotation not found." });

        try
        {
            // Excel + PDF only, matching legacy btnSendMail_Click's attachment set.
            var attachments = new[]
            {
                _documentService.CreateExcel(slip),
                _documentService.CreatePdf(slip)
            };

            var policyPeriod = slip.Quote.PeriodFrom is null || slip.Quote.PeriodTo is null
                ? ""
                : $"{slip.Quote.PeriodFrom:dd-MMM-yyyy} to {slip.Quote.PeriodTo:dd-MMM-yyyy}";

            var subject = string.IsNullOrWhiteSpace(request.Subject)
                ? $"SAT Quotation - {slip.Quote.InsuredName} - {policyPeriod}"
                : request.Subject.Trim();

            // Plain-text body + automated footer, matching legacy's plain-text SMTP body exactly.
            var bodyText = (request.Message ?? "").TrimEnd();
            var emailBody = bodyText
                + "\r\n\r\n"
                + "This is an automated email from Arron Insurance Portal. Please do not reply to this email.\r\n"
                + "Generated on: " + DateTime.Now.ToString("dd-MMM-yyyy HH:mm");

            await _emailService.SendAsync(recipient, request.Cc ?? "", subject, emailBody, attachments, cancellationToken);

            return Ok(new SatSlipEmailResponse($"SAT quotation emailed to {recipient}."));
        }
        catch (FormatException)
        {
            return BadRequest(new { success = false, message = "Enter valid email addresses for To and CC." });
        }
        catch (SmtpException)
        {
            return StatusCode(StatusCodes.Status502BadGateway,
                new { success = false, message = "The email could not be sent. Check SMTP configuration and try again." });
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { success = false, message = ex.Message });
        }
    }

    private static bool AreValidEmailAddresses(string? addresses)
    {
        if (string.IsNullOrWhiteSpace(addresses))
            return true;

        var recipients = addresses.Split(
            [';', ','],
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return recipients.Length > 0 &&
            recipients.All(address => new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(address));
    }
}

public sealed class ResolveInsuredRequest
{
    public int EntityId { get; set; }
    public List<string>? CoCodes { get; set; }
}