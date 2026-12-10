using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ArronInsurance.Api.Models.Engineering;
using ArronInsurance.Api.Services.Engineering;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Net.Mail;
using Microsoft.AspNetCore.Authorization;
namespace ArronInsurance.Api.Controllers;

[Route("[controller]")]
[Authorize]
public sealed class EngineeringAboveGenerateSlipController : Controller
{
    private readonly IEngineeringAboveGenerateSlipService _service;
    private readonly IEngineeringAboveGenerateSlipExportService _exports;

    public EngineeringAboveGenerateSlipController(
        IEngineeringAboveGenerateSlipService service,
        IEngineeringAboveGenerateSlipExportService exports)
    {
        _service = service;
        _exports = exports;
    }

    [HttpGet("")]
    [HttpGet("Index")]
    public async Task<IActionResult> Index(
        long quoteId,
        long quotationId,
        int productId = 0,
        bool print = false,
        bool mailsent = false,
        string? to = null,
        CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest("quoteId and quotationId are required.");

        var target = "/Engineering/generate-slip.html?quoteId=" + quoteId + "&quotationId=" + quotationId + "&productId=" + productId;
        if (print) target += "&print=true";
        if (mailsent) target += "&mailsent=true";
        if (!string.IsNullOrWhiteSpace(to)) target += "&to=" + Uri.EscapeDataString(to);
        return Redirect(target);
    }

    [HttpGet("Data")]
    public async Task<IActionResult> Data(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "quoteId and quotationId are required." });
        var model = await _service.LoadAsync(quoteId, quotationId, productId, ct);
        if (model == null) return NotFound(new { message = "No quotation record found." });
        return Ok(model);
    }

    // Add To Compare page: the quotation as asked (clauses, add-ons, premium ...). Read only: does not mark the slip generated.
    [HttpGet("CompareData")]
    public async Task<IActionResult> CompareData(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "quoteId and quotationId are required." });
        var model = await _service.LoadForCompareAsync(quoteId, quotationId, productId, ct);
        if (model == null) return NotFound(new { message = "No quotation record found." });
        return Ok(model);
    }

    // Add To Compare page: every insurance company the EAR RFQ was sent to and what it answered
    // (same JSON as /api/peei/rfq-comparison: { success, data: [ ... ] }).
    [HttpGet("RfqComparison")]
    public async Task<IActionResult> RfqComparison(long quoteId, long quotationId, CancellationToken ct = default)
    {
        if (quotationId <= 0)
            return BadRequest(new { success = false, message = "A valid quotationId is required." });
        var data = await _service.GetRfqComparisonAsync(quoteId, quotationId, ct);
        return Ok(new { success = true, data });
    }

    [HttpGet("email-recipients")]
    public async Task<IActionResult> SearchEmailRecipients(
        [FromQuery] string searchTerm, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(searchTerm) || searchTerm.Trim().Length < 2)
            return Ok(Array.Empty<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>());

        return Ok(await _service.SearchEmailRecipientsAsync(searchTerm, ct));
    }

    [HttpGet("ExportExcel")]
    public async Task<IActionResult> ExportExcel(
        long quoteId,
        long quotationId,
        int productId = 0,
        CancellationToken ct = default)
    {
        var model = await _service.LoadAsync(quoteId, quotationId, productId, ct);
        if (model == null) return NotFound("No quotation record found.");
        return File(_exports.BuildExcel(model), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"EAR_RFQ_{quoteId}.xlsx");
    }

    [HttpGet("ExportWord")]
    public async Task<IActionResult> ExportWord(
        long quoteId,
        long quotationId,
        int productId = 0,
        CancellationToken ct = default)
    {
        var model = await _service.LoadAsync(quoteId, quotationId, productId, ct);
        if (model == null) return NotFound("No quotation record found.");
        return File(_exports.BuildWord(model), "application/msword", $"EAR_RFQ_{quoteId}_{quotationId}.doc");
    }

    [HttpGet("ExportPdf")]
    public async Task<IActionResult> ExportPdf(
        long quoteId,
        long quotationId,
        int productId = 0,
        CancellationToken ct = default)
    {
        var model = await _service.LoadAsync(quoteId, quotationId, productId, ct);
        if (model == null) return NotFound("No quotation record found.");
        return File(_exports.BuildPdf(model), "application/pdf", $"EAR_GenerateSlip_{quoteId}_{quotationId}.pdf");
    }

    [HttpPost("SendMail")]
    public async Task<IActionResult> SendMail(
        [FromBody] EngineeringAboveGenerateSlipMailRequest request,
        CancellationToken ct = default)
    {
        var model = await _service.LoadAsync(request.QuoteId, request.QuotationId, request.ProductId, ct);
        if (model == null) return NotFound("No quotation record found.");

        request.To = request.To?.Trim() ?? "";
        request.Cc = request.Cc?.Trim() ?? "";
        request.Subject = request.Subject?.Trim() ?? "";
        request.Body = request.Body ?? "";

        if (string.IsNullOrWhiteSpace(request.To))
        {
            model.MailTo = request.To;
            model.MailCC = request.Cc;
            model.MailSubject = request.Subject;
            model.MailBody = request.Body;
            model.MailError = "Recipient email is required.";
            return BadRequest(new { success = false, message = model.MailError });
        }

        if (!ValidAddresses(request.To) || (!string.IsNullOrWhiteSpace(request.Cc) && !ValidAddresses(request.Cc)))
        {
            model.MailTo = request.To;
            model.MailCC = request.Cc;
            model.MailSubject = request.Subject;
            model.MailBody = request.Body;
            model.MailError = "Please enter valid recipient/CC email address(es).";
            return BadRequest(new { success = false, message = model.MailError });
        }

        try
        {
            byte[]? excel = string.Equals(request.KeepExcel, "1", StringComparison.Ordinal)
                ? _exports.BuildExcel(model)
                : null;
            byte[]? pdf = string.Equals(request.KeepPdf, "1", StringComparison.Ordinal)
                ? _exports.BuildPdf(model)
                : null;

            await _service.SendMailAsync(request, model, excel, pdf, ct);
            return Ok(new { success = true, message = "Quotation email sent." });
        }
        catch (Exception ex)
        {
            model.MailTo = request.To ?? "";
            model.MailCC = request.Cc ?? "";
            model.MailSubject = request.Subject ?? model.MailSubject;
            model.MailBody = request.Body ?? model.MailBody;
            model.MailError = "Failed to send mail: " + ex.Message;
            return BadRequest(new { success = false, message = model.MailError });
        }
    }
    private static bool ValidAddresses(string value)
    {
        foreach (var address in value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()))
        {
            if (!MailAddress.TryCreate(address, out _))
                return false;
        }
        return true;
    }

}