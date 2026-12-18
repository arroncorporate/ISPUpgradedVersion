using System.Net.Mail;
using ArronInsurance.Api.DTOs.Boiler;
using ArronInsurance.Api.Models.Common;
using ArronInsurance.Api.Services.Boiler;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers.Boiler;

/// <summary>
/// Boiler Generate Slip — replaces Boiler/Print_Boiler_Risk_Calc_Master.aspx (Print / Export to Excel / Export to Word /
/// Edit Quotation), structured like CPMGenerateSlipController (adds PDF and Send Mail).
/// Route prefix: /BoilerGenerateSlip
/// </summary>
[Route("[controller]")]
[Authorize]
public sealed class BoilerGenerateSlipController : Controller
{
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly IBoilerGenerateSlipService _service;
    private readonly IBoilerGenerateSlipExportService _exports;

    public BoilerGenerateSlipController(IBoilerGenerateSlipService service, IBoilerGenerateSlipExportService exports)
    {
        _service = service;
        _exports = exports;
    }

    // ── Page entry (old Print_Boiler_Risk_Calc_Master.aspx?Info=&QuotationID=&QuoteId=) ──
    [HttpGet("")]
    [HttpGet("Index")]
    public IActionResult Index(long quoteId, long quotationId, int productId = 12, bool print = false)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest("quoteId and quotationId are required.");
        var target = $"/Boiler/boiler-generate-slip.html?Info={productId}&quoteId={quoteId}&quotationId={quotationId}";
        if (print) target += "&print=true";
        return Redirect(target);
    }

    [HttpGet("Data")]
    public async Task<IActionResult> Data(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "quoteId and quotationId are required." });

        var model = await LoadWithLinksAsync(quoteId, quotationId, productId, ct);
        if (model is null) return NotFound(new { message = "No Record found." });
        Response.Headers.CacheControl = "no-store";
        return Ok(model);
    }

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
        if (model is null) return NotFound("No Record found.");
        return File(_exports.BuildExcel(model), ExcelContentType, BoilerGenerateSlipService.ExcelFileName(model));
    }

    [HttpGet("ExportWord")]
    public async Task<IActionResult> ExportWord(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        var model = await LoadWithLinksAsync(quoteId, quotationId, productId, ct);
        if (model is null) return NotFound("No Record found.");
        return File(_exports.BuildWord(model), "application/msword", BoilerGenerateSlipService.WordFileName(model));
    }

    [HttpGet("ExportPdf")]
    public async Task<IActionResult> ExportPdf(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        var model = await LoadWithLinksAsync(quoteId, quotationId, productId, ct);
        if (model is null) return NotFound("No Record found.");
        return File(_exports.BuildPdf(model), "application/pdf", BoilerGenerateSlipService.PdfFileName(model));
    }

    // ── Server-side SMTP mail (same as CPM) ─────────────────────────────────
    [HttpPost("SendMail")]
    public async Task<IActionResult> SendMail([FromBody] BoilerGenerateSlipMailRequestDTO request, CancellationToken ct = default)
    {
        if (request is null) return BadRequest(new { success = false, message = "Request body is required." });

        var model = await LoadWithLinksAsync(request.QuoteId, request.QuotationId, request.ProductId, ct);
        if (model is null) return NotFound(new { success = false, message = "No Record found." });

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

    // ── Helpers ─────────────────────────────────────────────────────────────
    private int LocationId
    {
        get
        {
            if (HttpContext.Session.GetString("LocationID") is string s && int.TryParse(s, out int id) && id > 0) return id;
            if (Request.Headers.TryGetValue("X-Location-Id", out var v) && int.TryParse(v.FirstOrDefault(), out int hid) && hid > 0) return hid;
            return 0;
        }
    }

    private async Task<BoilerGenerateSlipDTO?> LoadWithLinksAsync(long quoteId, long quotationId, int productId, CancellationToken ct)
    {
        // The Boiler slip has no expiry-policy attachment (the old print page had none).
        return await _service.LoadAsync(quoteId, quotationId, productId, LocationId, ct);
    }

    private static bool ValidAddresses(string value) =>
        value.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
             .All(a => MailAddress.TryCreate(a, out _));
}
