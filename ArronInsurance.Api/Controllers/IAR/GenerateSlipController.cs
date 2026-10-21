using System;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using IAR.MVC10.Models.IAR;
using IAR.MVC10.Services.IAR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace IAR.MVC10.Controllers;
[Route("[controller]")]
[Route("api/generate-slip")]
[Authorize]
public sealed class GenerateSlipController : Controller
{
    private readonly IGenerateSlipRepository _repository;
    private readonly IGenerateSlipExportService _exports;
    private readonly IConfiguration _configuration;

    public GenerateSlipController(
        IGenerateSlipRepository repository,
        IGenerateSlipExportService exports,
        IConfiguration configuration)
    {
        _repository = repository;
        _exports = exports;
        _configuration = configuration;
    }

    //[HttpGet("")]
    //[HttpGet("Index")]
    //public async Task<IActionResult> Index(
    //    long quoteId,
    //    long quotationId,
    //    int productId = 0,
    //    bool print = false,
    //    CancellationToken ct = default)
    //{
    //    if (!IsLoggedIn())
    //        return Unauthorized();

    //    if (quoteId <= 0 || quotationId <= 0)
    //        return BadRequest("quoteId and quotationId are required.");

    //    var model = await _repository.GetAsync(
    //        quoteId,
    //        quotationId,
    //        productId,
    //        ct);

    //    if (model == null)
    //    {
    //        return NotFound("No quotation record found.");
    //    }

    //    ViewBag.AutoPrint = print;
    //    return View(model);
    //}

    [HttpGet("/api/generate-slip")]
    public async Task<IActionResult> ApiGet(
        long quoteId,
        long quotationId,
        int productId = 0,
        CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { success = false, message = "quoteId and quotationId are required." });

        var model = await _repository.GetAsync(quoteId, quotationId, productId, ct);
        if (model == null)
            return NotFound(new { success = false, message = "No quotation record found." });

        return Ok(model);
    }

    [HttpGet("/GenerateSlip")]
    [HttpGet("/GenerateSlip/Index")]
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

        var model = await _repository.GetAsync(
            quoteId,
            quotationId,
            productId,
            ct);

        if (model == null)
            return NotFound("No quotation record found.");

        return Redirect($"/IAR/GenerateSlip.html?quoteId={quoteId}&quotationId={quotationId}&productId={productId}&print={(print ? "1" : "0")}&mailsent={(mailsent ? "1" : "0")}&to={Uri.EscapeDataString(to ?? "")}");
    }

    [HttpGet("email-recipients")]
    public async Task<IActionResult> SearchEmailRecipients(
        [FromQuery] string searchTerm, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(searchTerm) || searchTerm.Trim().Length < 2)
            return Ok(Array.Empty<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>());

        return Ok(await _repository.SearchEmailRecipientsAsync(searchTerm, ct));
    }

    [HttpGet("ExportExcel")]
    public async Task<IActionResult> ExportExcel(
        long quoteId,
        long quotationId,
        int productId = 0,
        CancellationToken ct = default)
    {
        //if (!IsLoggedIn())
        //    return Unauthorized();

        var model = await LoadModel(quoteId, quotationId, productId, ct);
        if (model == null)
            return NotFound("No quotation record found.");

        byte[] bytes = _exports.BuildExcel(model);

        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"IAR_GenerateSlip_{quoteId}.xlsx");
    }

    [HttpGet("ExportWord")]
    public async Task<IActionResult> ExportWord(
        long quoteId,
        long quotationId,
        int productId = 0,
        CancellationToken ct = default)
    {
        var model = await LoadModel(quoteId, quotationId, productId, ct);
        if (model == null)
            return NotFound("No quotation record found.");

        byte[] bytes = _exports.BuildWord(model);

        return File(
            bytes,
            "application/msword",
            $"GenerateSlip_{quoteId}_{quotationId}.doc");
    }

    [HttpGet("ExportPdf")]
    public async Task<IActionResult> ExportPdf(
        long quoteId,
        long quotationId,
        int productId = 0,
        CancellationToken ct = default)
    {
        var model = await LoadModel(quoteId, quotationId, productId, ct);
        if (model == null)
            return NotFound("No quotation record found.");

        byte[] bytes = _exports.BuildPdf(model);

        return File(
            bytes,
            "application/pdf",
            $"IAR_GenerateSlip_{quoteId}_{quotationId}.pdf");
    }

    [HttpPost("SendMail")]
    public async Task<IActionResult> SendMail(
        [FromForm] GenerateSlipMailRequest request,
        CancellationToken ct = default)
    {
        if (request == null)
            return BadRequest(new { success = false, message = "Mail request is required." });

        var model = await LoadModel(request.QuoteId, request.QuotationId, request.ProductId, ct);
        if (model == null)
            return NotFound(new { success = false, message = "No quotation record found." });

        request.MailTo = request.MailTo?.Trim() ?? string.Empty;
        request.MailCC = request.MailCC?.Trim() ?? string.Empty;
        request.MailSubject = request.MailSubject?.Trim() ?? string.Empty;
        request.MailBody ??= string.Empty;

        if (string.IsNullOrWhiteSpace(request.MailTo))
            return BadRequest(new { success = false, message = "Recipient email is required." });

        if (!ValidAddresses(request.MailTo))
            return BadRequest(new { success = false, message = "Please enter a valid recipient email address." });

        if (!string.IsNullOrWhiteSpace(request.MailCC) && !ValidAddresses(request.MailCC))
            return BadRequest(new { success = false, message = "Please enter a valid CC email address." });

        if (string.IsNullOrWhiteSpace(request.MailSubject))
            request.MailSubject = "Industrial All Risk (IAR) - Quotation";

        try
        {
            using var mail = new MailMessage
            {
                Subject = request.MailSubject,
                IsBodyHtml = true,
                Body = "<div style='font-family:Arial,sans-serif;font-size:14px;color:#111;'>" +
                       WebUtility.HtmlEncode(request.MailBody)
                           .Replace("\r\n", "<br/>")
                           .Replace("\n", "<br/>") +
                       "</div>"
            };

            AddAddresses(mail.To, request.MailTo);
            AddAddresses(mail.CC, request.MailCC);

            if (request.AttachExcel)
            {
                var bytes = _exports.BuildExcel(model);
                if (bytes.Length > 0)
                    mail.Attachments.Add(new Attachment(
                        new System.IO.MemoryStream(bytes, writable: false),
                        $"IAR_GenerateSlip_{request.QuoteId}.xlsx",
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
            }

            if (request.AttachPdf)
            {
                var bytes = _exports.BuildPdf(model);
                if (bytes.Length > 0)
                    mail.Attachments.Add(new Attachment(
                        new System.IO.MemoryStream(bytes, writable: false),
                        $"IAR_GenerateSlip_{request.QuoteId}_{request.QuotationId}.pdf",
                        MediaTypeNames.Application.Pdf));
            }

            var smtp = _configuration.GetSection("Smtp");
            string host = smtp["Host"] ?? string.Empty;
            int port = int.TryParse(smtp["Port"], out var configuredPort) ? configuredPort : 587;
            string username = smtp["Username"] ?? string.Empty;
            string password = smtp["Password"] ?? string.Empty;
            string from = smtp["FromEmail"] ?? smtp["From"] ?? username;
            string displayName = smtp["FromName"] ?? smtp["DisplayName"] ?? "Arron Insurance Portal";

            if (string.IsNullOrWhiteSpace(host))
                return StatusCode(500, new { success = false, message = "SMTP configuration is missing: Smtp:Host." });
            if (string.IsNullOrWhiteSpace(username))
                return StatusCode(500, new { success = false, message = "SMTP configuration is missing: Smtp:Username." });
            if (string.IsNullOrWhiteSpace(password) || password == "YOUR_GMAIL_APP_PASSWORD")
                return StatusCode(500, new { success = false, message = "SMTP password is not configured. Set Smtp:Password to the Gmail App Password in appsettings.json or user secrets." });
            if (string.IsNullOrWhiteSpace(from))
                return StatusCode(500, new { success = false, message = "SMTP sender address is not configured: Smtp:FromEmail." });

            mail.From = new MailAddress(from, displayName);

            using var client = new SmtpClient(host, port)
            {
                EnableSsl = true,
                UseDefaultCredentials = false,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Credentials = new NetworkCredential(username, password)
            };

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            ct.ThrowIfCancellationRequested();
            await client.SendMailAsync(mail, ct);

            return Ok(new
            {
                success = true,
                message = $"Quotation mail sent successfully to {request.MailTo}.",
                quoteId = request.QuoteId,
                quotationId = request.QuotationId
            });
        }
        catch (SmtpException ex)
        {
            return StatusCode(502, new { success = false, message = "SMTP could not send the quotation mail: " + ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "Failed to send quotation mail: " + ex.Message });
        }
    }

    [HttpGet("Back")]
    public IActionResult Back(long productId = 0)
    {
        // This replaces Response.Redirect to the old .aspx page.
        return RedirectToAction(
            "PremiumCalc",
            "IAR",
            new { quoteId = 0, quotationId = 0 });
    }

    private async Task<GenerateSlipViewModel?> LoadModel(
        long quoteId,
        long quotationId,
        int productId,
        CancellationToken ct)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return null;

        return await _repository.GetAsync(
            quoteId,
            quotationId,
            productId,
            ct);
    }

    private bool IsLoggedIn()
    {
        // Supports the session names used by the legacy application.
        string? loginId = HttpContext.Session.GetString("loginId")
                       ?? HttpContext.Session.GetString("LoginId");

        if (!string.IsNullOrWhiteSpace(loginId))
            return true;

        return HttpContext.Session.GetInt32("loginId").HasValue
            || HttpContext.Session.GetInt32("LoginId").HasValue;
    }

    private static bool ValidAddresses(string value)
    {
        foreach (var address in value
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim()))
        {
            try
            {
                _ = new MailAddress(address);
            }
            catch
            {
                return false;
            }
        }

        return true;
    }

    private static void AddAddresses(
        MailAddressCollection collection,
        string addresses)
    {
        foreach (var address in addresses
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim()))
        {
            collection.Add(address);
        }
    }
}
