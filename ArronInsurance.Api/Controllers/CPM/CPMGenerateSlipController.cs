using System;
using System.Linq;
using System.Net.Mail;
using System.Threading;
using System.Threading.Tasks;
using ArronInsurance.Api.DTOs.CPM;
using ArronInsurance.Api.Models.Common;
using ArronInsurance.Api.Services.CPM;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers;

/// <summary>
/// CPM Generate Slip (mirrors EngineeringAboveGenerateSlipController).
/// Route prefix: /CPMGenerateSlip
/// </summary>
[Route("[controller]")]
[Authorize]
public sealed class CPMGenerateSlipController : Controller
{
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly ICPMGenerateSlipService _service;
    private readonly ICPMGenerateSlipExportService _exports;

    public CPMGenerateSlipController(ICPMGenerateSlipService service, ICPMGenerateSlipExportService exports)
    {
        _service = service;
        _exports = exports;
    }

    // ── Page entry: redirect to the static page ─────────────────────────────
    [HttpGet("")]
    [HttpGet("Index")]
    public IActionResult Index(
        long quoteId,
        long quotationId,
        int productId = 0,
        bool print = false,
        bool mailsent = false,
        string? to = null)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest("quoteId and quotationId are required.");

        var target = $"/CPM/cpm-generate-slip.html?quoteId={quoteId}&quotationId={quotationId}&productId={productId}";
        if (print) target += "&print=true";
        if (mailsent) target += "&mailsent=true";
        if (!string.IsNullOrWhiteSpace(to)) target += "&to=" + Uri.EscapeDataString(to);
        return Redirect(target);
    }

    // ── JSON data for the page ──────────────────────────────────────────────
    [HttpGet("Data")]
    public async Task<IActionResult> Data(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "quoteId and quotationId are required." });

        var model = await LoadWithLinksAsync(quoteId, quotationId, productId, ct);
        if (model is null) return NotFound(new { message = "No quotation record found." });
        return Ok(model);
    }

    // ── Mail recipient autocomplete ─────────────────────────────────────────
    [HttpGet("email-recipients")]
    public async Task<IActionResult> SearchEmailRecipients([FromQuery] string searchTerm, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(searchTerm) || searchTerm.Trim().Length < 2)
            return Ok(Array.Empty<EmailRecipientViewModel>());

        return Ok(await _service.SearchEmailRecipientsAsync(searchTerm, ct));
    }

    // ── Exports ─────────────────────────────────────────────────────────────
    [HttpGet("ExportExcel")]
    public async Task<IActionResult> ExportExcel(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        var model = await LoadWithLinksAsync(quoteId, quotationId, productId, ct);
        if (model is null) return NotFound("No quotation record found.");
        return File(_exports.BuildExcel(model), ExcelContentType, CPMGenerateSlipService.ExcelFileName(model));
    }

    [HttpGet("ExportWord")]
    public async Task<IActionResult> ExportWord(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        var model = await LoadWithLinksAsync(quoteId, quotationId, productId, ct);
        if (model is null) return NotFound("No quotation record found.");
        return File(_exports.BuildWord(model), "application/msword", CPMGenerateSlipService.WordFileName(model));
    }

    [HttpGet("ExportPdf")]
    public async Task<IActionResult> ExportPdf(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        var model = await LoadWithLinksAsync(quoteId, quotationId, productId, ct);
        if (model is null) return NotFound("No quotation record found.");
        return File(_exports.BuildPdf(model), "application/pdf", CPMGenerateSlipService.PdfFileName(model));
    }

    // ── Server-side SMTP mail ───────────────────────────────────────────────
    [HttpPost("SendMail")]
    public async Task<IActionResult> SendMail([FromBody] CPMGenerateSlipMailRequestDTO request, CancellationToken ct = default)
    {
        if (request is null) return BadRequest(new { success = false, message = "Request body is required." });

        var model = await LoadWithLinksAsync(request.QuoteId, request.QuotationId, request.ProductId, ct);
        if (model is null) return NotFound(new { success = false, message = "No quotation record found." });

        request.To = request.To?.Trim() ?? "";
        request.Cc = request.Cc?.Trim() ?? "";
        request.Subject = request.Subject?.Trim() ?? "";
        request.Body ??= "";

        if (string.IsNullOrWhiteSpace(request.To))
            return BadRequest(new { success = false, message = "Recipient email is required." });

        if (!ValidAddresses(request.To) || (!string.IsNullOrWhiteSpace(request.Cc) && !ValidAddresses(request.Cc)))
            return BadRequest(new { success = false, message = "Please enter valid recipient/CC email address(es)." });

        try
        {
            var excel = request.KeepExcel == "1" ? _exports.BuildExcel(model) : null;
            var pdf = request.KeepPdf == "1" ? _exports.BuildPdf(model) : null;
            await _service.SendMailAsync(request, model, excel, pdf, ct);
            return Ok(new { success = true, message = "Quotation email sent." });
        }
        catch (Exception ex)
        {
            return BadRequest(new { success = false, message = "Failed to send mail: " + ex.Message });
        }
    }


    /// <summary>Loads the slip and sets the absolute expiry-policy download URL (used by page and exports).</summary>
    private async Task<CPMGenerateSlipDTO?> LoadWithLinksAsync(long quoteId, long quotationId, int productId, CancellationToken ct)
    {
        var model = await _service.LoadAsync(quoteId, quotationId, productId, ct);
        if (model is not null && !string.IsNullOrWhiteSpace(model.AnnexurePath))
        {
            var path = model.AnnexurePath.Replace('\\', '/');
            model.AnnexureUrl = path.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? path
                : $"{Request.Scheme}://{Request.Host}{Request.PathBase}/{path.TrimStart('~', '/')}";
        }
        return model;
    }
    private static bool ValidAddresses(string value) =>
        value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
             .All(a => MailAddress.TryCreate(a, out _));
}
