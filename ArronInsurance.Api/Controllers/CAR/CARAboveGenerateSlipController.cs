using System;
using System.Linq;
using System.Net.Mail;
using System.Threading;
using System.Threading.Tasks;
using ArronInsurance.Api.Models.CAR;
using ArronInsurance.Api.Services.CAR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers;

/// <summary>
/// API controller for the CAR (Contractors All Risk) Above Risk Generate Slip page.
///
/// Routes
/// ──────────────────────────────────────────────────────────────────────────
/// GET  /CARAboveGenerateSlip                  → redirect to SPA HTML
/// GET  /CARAboveGenerateSlip/Data             → JSON view-model
/// GET  /CARAboveGenerateSlip/email-recipients → email auto-complete
/// GET  /CARAboveGenerateSlip/ExportExcel      → .xlsx download
/// GET  /CARAboveGenerateSlip/ExportWord       → .doc download
/// GET  /CARAboveGenerateSlip/ExportPdf        → .pdf download
/// POST /CARAboveGenerateSlip/SendMail         → send email with attachments
/// ──────────────────────────────────────────────────────────────────────────
///
/// Mirrors EngineeringAboveGenerateSlipController exactly but operates on
/// CAR-specific services/models. EAR code is never modified.
/// </summary>
[Route("[controller]")]
[Authorize]
public sealed class CARAboveGenerateSlipController : Controller
{
    private readonly ICARAboveGenerateSlipService       _service;
    private readonly ICARAboveGenerateSlipExportService _exports;

    public CARAboveGenerateSlipController(
        ICARAboveGenerateSlipService       service,
        ICARAboveGenerateSlipExportService exports)
    {
        _service = service;
        _exports = exports;
    }

    // ── Index: redirect to SPA ────────────────────────────────────────────

    [HttpGet("")]
    [HttpGet("Index")]
    public IActionResult Index(
        long   quoteId,
        long   quotationId,
        int    productId  = 0,
        bool   print      = false,
        bool   mailsent   = false,
        string? to        = null)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest("quoteId and quotationId are required.");

        var target = $"/CAR/car-generate-slip.html?Info={productId}&quoteId={quoteId}&quotationId={quotationId}";
        if (print)    target += "&print=true";
        if (mailsent) target += "&mailsent=true";
        if (!string.IsNullOrWhiteSpace(to)) target += "&to=" + Uri.EscapeDataString(to);

        return Redirect(target);
    }

    // ── Data endpoint (JSON) ──────────────────────────────────────────────

    [HttpGet("Data")]
    public async Task<IActionResult> Data(
        long quoteId,
        long quotationId,
        int  productId = 0,
        CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "quoteId and quotationId are required." });

        var model = await _service.LoadAsync(quoteId, quotationId, productId, ct);
        if (model == null)
            return NotFound(new { message = "No CAR quotation record found." });

        return Ok(model);
    }

    // ── Email recipient auto-complete ─────────────────────────────────────

    [HttpGet("email-recipients")]
    public async Task<IActionResult> SearchEmailRecipients(
        [FromQuery] string searchTerm,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(searchTerm) || searchTerm.Trim().Length < 2)
            return Ok(Array.Empty<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>());

        return Ok(await _service.SearchEmailRecipientsAsync(searchTerm, ct));
    }

    // ── Export Excel ──────────────────────────────────────────────────────

    [HttpGet("ExportExcel")]
    public async Task<IActionResult> ExportExcel(
        long quoteId,
        long quotationId,
        int  productId = 0,
        CancellationToken ct = default)
    {
        var model = await _service.LoadAsync(quoteId, quotationId, productId, ct);
        if (model == null) return NotFound("No CAR quotation record found.");

        return File(
            _exports.BuildExcel(model),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"CAR_RFQ_{quoteId}.xlsx");
    }

    // ── Export Word ───────────────────────────────────────────────────────

    [HttpGet("ExportWord")]
    public async Task<IActionResult> ExportWord(
        long quoteId,
        long quotationId,
        int  productId = 0,
        CancellationToken ct = default)
    {
        var model = await _service.LoadAsync(quoteId, quotationId, productId, ct);
        if (model == null) return NotFound("No CAR quotation record found.");

        return File(
            _exports.BuildWord(model),
            "application/msword",
            $"CAR_RFQ_{quoteId}_{quotationId}.doc");
    }

    // ── Export PDF ────────────────────────────────────────────────────────

    [HttpGet("ExportPdf")]
    public async Task<IActionResult> ExportPdf(
        long quoteId,
        long quotationId,
        int  productId = 0,
        CancellationToken ct = default)
    {
        var model = await _service.LoadAsync(quoteId, quotationId, productId, ct);
        if (model == null) return NotFound("No CAR quotation record found.");

        return File(
            _exports.BuildPdf(model),
            "application/pdf",
            $"CAR_GenerateSlip_{quoteId}_{quotationId}.pdf");
    }

    // ── Send Mail ─────────────────────────────────────────────────────────

    [HttpPost("SendMail")]
    public async Task<IActionResult> SendMail(
        [FromBody] CARAboveGenerateSlipMailRequest request,
        CancellationToken ct = default)
    {
        if (request == null)
            return BadRequest(new { success = false, message = "Request body is required." });

        var model = await _service.LoadAsync(
            request.QuoteId, request.QuotationId, request.ProductId, ct);
        if (model == null)
            return NotFound("No CAR quotation record found.");

        request.To      = request.To?.Trim()      ?? "";
        request.Cc      = request.Cc?.Trim()      ?? "";
        request.Subject = request.Subject?.Trim() ?? "";
        request.Body    = request.Body            ?? "";

        // Validate To
        if (string.IsNullOrWhiteSpace(request.To))
            return BadRequest(new { success = false, message = "Recipient email is required." });

        if (!ValidAddresses(request.To)
            || (!string.IsNullOrWhiteSpace(request.Cc) && !ValidAddresses(request.Cc)))
        {
            return BadRequest(new
            {
                success = false,
                message = "Please enter valid recipient/CC email address(es)."
            });
        }

        try
        {
            byte[]? excel = string.Equals(request.KeepExcel, "1", StringComparison.OrdinalIgnoreCase)
                ? _exports.BuildExcel(model)
                : null;

            byte[]? pdf = string.Equals(request.KeepPdf, "1", StringComparison.OrdinalIgnoreCase)
                ? _exports.BuildPdf(model)
                : null;

            await _service.SendMailAsync(request, model, excel, pdf, ct);

            return Ok(new { success = true, message = "CAR quotation email sent." });
        }
        catch (Exception ex)
        {
            return BadRequest(new
            {
                success = false,
                message = "Failed to send mail: " + ex.Message,
            });
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static bool ValidAddresses(string value)
    {
        foreach (var address in value
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim()))
        {
            if (!MailAddress.TryCreate(address, out _))
                return false;
        }
        return true;
    }
}
