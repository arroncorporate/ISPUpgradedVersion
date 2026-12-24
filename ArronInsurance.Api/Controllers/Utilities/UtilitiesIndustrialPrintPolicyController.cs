using IAR.MVC10.Models.Utilities;
using IAR.MVC10.Services.Utilities;
using iTextSharp.text.log;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.Extensions.Logging;
namespace IAR.MVC10.Controllers.Utilities;

[ApiController]
[Route("api/utilities/print-policy")]
public sealed class UtilitiesIndustrialPrintPolicyController : ControllerBase
{
    private readonly IUtilitiesIndustrialPrintPolicyService _service;
    private readonly IConfiguration _configuration;
    private readonly ILogger<UtilitiesIndustrialPrintPolicyController> _logger;

    public UtilitiesIndustrialPrintPolicyController(IUtilitiesIndustrialPrintPolicyService service, IConfiguration configuration, ILogger<UtilitiesIndustrialPrintPolicyController> logger)
    {
        _service = service;
        _configuration = configuration;
        _logger = logger;
    }

    //[HttpGet]
    //public async Task<IActionResult> Get(long quoteId, long quotationId, int productId = 0, int? locationId = null, CancellationToken ct = default)
    //{
    //    if (quoteId <= 0 || quotationId <= 0)
    //        return BadRequest(new { success = false, message = "quoteId and quotationId are required." });

    //    var locId = locationId ?? ReadSessionInt("LocationID");
    //    var model = await _service.GetAsync(quoteId, quotationId, productId, locId, ct);
    //    if (model is null) return NotFound(new { success = false, message = "No quotation record found." });
    //    return Ok(model);
    //}

    [HttpGet]
    public async Task<IActionResult> Get(
    long quoteId,
    long quotationId,
    int productId = 0,
    int? locationId = null,
    CancellationToken ct = default)
    {
        try
        {
            if (quoteId <= 0 || quotationId <= 0)
                return BadRequest(new
                {
                    success = false,
                    message = "quoteId and quotationId are required."
                });

            var locId = locationId ?? ReadSessionInt("LocationID");

            var model = await _service.GetAsync(
                quoteId, quotationId, productId, locId, ct);

            if (model is null)
                return NotFound(new
                {
                    success = false,
                    message = "No quotation record found."
                });

            return Ok(model);
        }
        catch (Exception ex)
        {
                _logger.LogError(ex,
                "Utilities Print Policy failed. QuoteId={QuoteId}, QuotationId={QuotationId}",
                quoteId, quotationId);

            return StatusCode(500, new
            {
                success = false,
                message = "Unable to load Utilities print policy.",
                error = ex.Message
            });
        }
    }
    [HttpGet("ExportWord")]
    public async Task<IActionResult> ExportWord(long quoteId, long quotationId, int productId = 0, int? locationId = null, CancellationToken ct = default)
    {
        var model = await _service.GetAsync(quoteId, quotationId, productId, locationId ?? ReadSessionInt("LocationID"), ct);
        if (model is null) return NotFound("No quotation record found.");
        return File(UtilitiesPrintPolicyExportBuilder.BuildWord(model), "application/msword", $"Utilities_QuoteSlip_{quoteId}_{quotationId}.doc");
    }

    [HttpGet("ExportExcel")]
    public async Task<IActionResult> ExportExcel(long quoteId, long quotationId, int productId = 0, int? locationId = null, CancellationToken ct = default)
    {
        var model = await _service.GetAsync(quoteId, quotationId, productId, locationId ?? ReadSessionInt("LocationID"), ct);
        if (model is null) return NotFound("No quotation record found.");
        return File(UtilitiesPrintPolicyExportBuilder.BuildExcel(model), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Utilities_QuoteSlip_{quoteId}_{quotationId}.xlsx");
    }

    [HttpGet("ExportPdf")]
    public async Task<IActionResult> ExportPdf(long quoteId, long quotationId, int productId = 0, int? locationId = null, CancellationToken ct = default)
    {
        var model = await _service.GetAsync(quoteId, quotationId, productId, locationId ?? ReadSessionInt("LocationID"), ct);
        if (model is null) return NotFound("No quotation record found.");
        return File(UtilitiesPrintPolicyExportBuilder.BuildPdf(model), "application/pdf", $"Utilities_QuoteSlip_{quoteId}_{quotationId}.pdf");
    }

    [HttpPost("SendMail")]
    public async Task<IActionResult> SendMail([FromBody] UtilitiesPrintPolicyMailRequest request, CancellationToken ct)
    {
        if (request.QuoteId <= 0 || request.QuotationId <= 0)
            return BadRequest(new { success = false, message = "quoteId and quotationId are required." });
        // "To" may hold one or several addresses separated by ',' or ';' (Send Quotation popup).
        var toAddresses = (request.To ?? string.Empty).Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (toAddresses.Length == 0)
            return BadRequest(new { success = false, message = "A valid recipient email address is required." });

        var model = await _service.GetAsync(request.QuoteId, request.QuotationId, request.ProductId, request.LocationId ?? ReadSessionInt("LocationID"), ct);
        if (model is null) return NotFound(new { success = false, message = "No quotation record found." });

        var host = _configuration["Smtp:Host"];
        var fromText = _configuration["Smtp:From"];
        if (string.IsNullOrWhiteSpace(host) || !MailAddress.TryCreate(fromText, out var from))
            return StatusCode(500, new { success = false, message = "SMTP settings are missing. Configure Smtp:Host and Smtp:From in appsettings.json." });

        using var message = new MailMessage
        {
            From = from,
            Subject = string.IsNullOrWhiteSpace(request.Subject) ? $"Utilities Industrial Quote Slip - {model.InsuredName}" : request.Subject.Trim(),
            Body = string.IsNullOrWhiteSpace(request.Body) ? $"Please find the Utilities Industrial quotation slip for {model.InsuredName} attached in the message body." : request.Body,
            IsBodyHtml = true
        };
        foreach (var address in toAddresses)
        {
            if (!MailAddress.TryCreate(address, out var recipient)) return BadRequest(new { success = false, message = $"Invalid recipient email address: {address}" });
            message.To.Add(recipient);
        }
        if (!string.IsNullOrWhiteSpace(request.Cc))
        {
            foreach (var address in request.Cc.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!MailAddress.TryCreate(address, out var cc)) return BadRequest(new { success = false, message = $"Invalid CC email address: {address}" });
                message.CC.Add(cc);
            }
        }
        message.Body += "<hr/>" + BuildSlipHtml(model);
        using var smtp = new SmtpClient(host, int.TryParse(_configuration["Smtp:Port"], out var port) ? port : 25)
        {
            EnableSsl = bool.TryParse(_configuration["Smtp:EnableSsl"], out var ssl) && ssl,
            DeliveryMethod = SmtpDeliveryMethod.Network
        };
        var user = _configuration["Smtp:Username"];
        var password = _configuration["Smtp:Password"];
        if (!string.IsNullOrWhiteSpace(user)) smtp.Credentials = new NetworkCredential(user, password);
        await smtp.SendMailAsync(message, ct);
        return Ok(new { success = true, message = "Quotation slip emailed successfully." });
    }

    private int ReadSessionInt(string key) => int.TryParse(HttpContext.Session.GetString(key), out var value) ? value : 0;

    private static string BuildSlipHtml(UtilitiesIndustrialPrintPolicyViewModel m)
        => UtilitiesPrintPolicyExportBuilder.BuildWordHtml(m);
}

public sealed class UtilitiesPrintPolicyMailRequest
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public int ProductId { get; set; }
    public int? LocationId { get; set; }
    public string? To { get; set; }
    public string? Cc { get; set; }
    public string? Subject { get; set; }
    public string? Body { get; set; }
}
