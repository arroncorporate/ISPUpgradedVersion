using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Security.Authentication;
using System.Threading;
using System.Threading.Tasks;
using ArronInsurance.Api.Models.Engineering;
using ArronInsurance.Api.Repositories.Engineering;
using Microsoft.Extensions.Configuration;

namespace ArronInsurance.Api.Services.Engineering;

public interface IEngineeringAboveGenerateSlipService
{
    Task<EngineeringAboveGenerateSlipViewModel?> LoadAsync(long quoteId, long quotationId, int productId, CancellationToken ct);
    Task SendMailAsync(EngineeringAboveGenerateSlipMailRequest request, EngineeringAboveGenerateSlipViewModel model, byte[]? excelBytes, byte[]? pdfBytes, CancellationToken ct);
    Task<IReadOnlyList<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>> SearchEmailRecipientsAsync(string searchTerm, CancellationToken ct);

    // Add To Compare page: the quotation as asked (read only - does NOT mark the slip as generated)
    Task<EngineeringAboveGenerateSlipViewModel?> LoadForCompareAsync(long quoteId, long quotationId, int productId, CancellationToken ct);
    // Add To Compare page: insurer responses of the EAR RFQ (one entry per insurance company)
    Task<IReadOnlyList<EngineeringAboveRfqCompanyDto>> GetRfqComparisonAsync(long quoteId, long quotationId, CancellationToken ct);
}

public sealed class EngineeringAboveGenerateSlipService : IEngineeringAboveGenerateSlipService
{
    private readonly IEngineeringAboveGenerateSlipRepository _repository;
    private readonly IEngineeringAboveGenerateSlipExportService _exports;
    private readonly IConfiguration _configuration;

    public EngineeringAboveGenerateSlipService(
        IEngineeringAboveGenerateSlipRepository repository,
        IEngineeringAboveGenerateSlipExportService exports,
        IConfiguration configuration)
    {
        _repository = repository;
        _exports = exports;
        _configuration = configuration;
    }

    public async Task<EngineeringAboveGenerateSlipViewModel?> LoadAsync(
        long quoteId, long quotationId, int productId, CancellationToken ct)
    {
        if (quoteId <= 0 || quotationId <= 0) return null;

        var model = await _repository.GetAsync(quoteId, quotationId, productId, ct);
        if (model == null) return null;

        await _repository.MarkGeneratedAsync(quotationId, ct);
        return model;
    }

    public Task<EngineeringAboveGenerateSlipViewModel?> LoadForCompareAsync(
        long quoteId, long quotationId, int productId, CancellationToken ct)
        => quoteId <= 0 || quotationId <= 0
            ? Task.FromResult<EngineeringAboveGenerateSlipViewModel?>(null)
            : _repository.GetAsync(quoteId, quotationId, productId, ct);

    public Task<IReadOnlyList<EngineeringAboveRfqCompanyDto>> GetRfqComparisonAsync(
        long quoteId, long quotationId, CancellationToken ct)
        => _repository.GetRfqComparisonAsync(quoteId, quotationId, ct);

    public Task<IReadOnlyList<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>> SearchEmailRecipientsAsync(
        string searchTerm, CancellationToken ct)
        => _repository.SearchEmailRecipientsAsync(searchTerm, ct);

    //public async Task SendMailAsync(
    //    EngineeringAboveGenerateSlipMailRequest request,
    //    EngineeringAboveGenerateSlipViewModel model,
    //    byte[]? excelBytes,
    //    byte[]? pdfBytes,
    //    CancellationToken ct)
    //{
    //    if (string.IsNullOrWhiteSpace(request.To))
    //        throw new ArgumentException("Recipient email is required.", nameof(request.To));

    //    var smtpHost = _configuration["SmtpServer"]
    //        ?? _configuration["Smtp:Server"];
    //    var smtpUser = _configuration["MailID"]
    //        ?? _configuration["Smtp:Username"];
    //    var smtpPass = _configuration["MailPassword"]
    //        ?? _configuration["Smtp:Password"];
    //    var mailFrom = _configuration["MailID"]
    //        ?? _configuration["Smtp:From"]
    //        ?? smtpUser;
    //    var smtpPort = int.TryParse(_configuration["SmtpPort"] ?? _configuration["Smtp:Port"], out var parsedPort)
    //        ? parsedPort : 587;

    //    if (string.IsNullOrWhiteSpace(smtpHost) || string.IsNullOrWhiteSpace(mailFrom))
    //        throw new InvalidOperationException("SMTP configuration is missing. Configure SmtpServer and MailID in appsettings.");

    //    using var mail = new MailMessage
    //    {
    //        Subject = request.Subject?.Trim() ?? "Engineering / Erection All Risk (EAR) - Quotation",
    //        IsBodyHtml = true,
    //        Body = $"<div style='font-family:Arial,sans-serif;font-size:14px;color:#111;'>{WebUtility.HtmlEncode(request.Body ?? string.Empty).Replace("\r\n", "<br/>").Replace("\n", "<br/>")}</div>",
    //        From = new MailAddress(mailFrom, "Adani Insurance Portal")
    //    };

    //    foreach (var address in SplitRecipients(request.To)) mail.To.Add(address);
    //    foreach (var address in SplitRecipients(request.Cc)) mail.CC.Add(address);

    //    if (string.Equals(request.KeepExcel, "1", StringComparison.Ordinal) && excelBytes is { Length: > 0 })
    //    {
    //        mail.Attachments.Add(new Attachment(
    //            new System.IO.MemoryStream(excelBytes, writable: false),
    //            $"EAR_RFQ_{model.QuoteId}.xlsx",
    //            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
    //    }

    //    if (string.Equals(request.KeepPdf, "1", StringComparison.Ordinal) && pdfBytes is { Length: > 0 })
    //    {
    //        mail.Attachments.Add(new Attachment(
    //            new System.IO.MemoryStream(pdfBytes, writable: false),
    //            $"EAR_GenerateSlip_{model.QuoteId}_{model.QuotationId}.pdf",
    //            MediaTypeNames.Application.Pdf));
    //    }

    //    using var smtp = new SmtpClient
    //    {
    //        Host = smtpHost,
    //        Port = smtpPort,
    //        EnableSsl = true,
    //        UseDefaultCredentials = false,
    //        DeliveryMethod = SmtpDeliveryMethod.Network,
    //        Credentials = string.IsNullOrWhiteSpace(smtpUser)
    //            ? null
    //            : new System.Net.NetworkCredential(smtpUser, smtpPass)
    //    };

    //    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
    //    ct.ThrowIfCancellationRequested();
    //    await smtp.SendMailAsync(mail);
    //}


    public async Task SendMailAsync(
    EngineeringAboveGenerateSlipMailRequest request,
    EngineeringAboveGenerateSlipViewModel model,
    byte[]? excelBytes,
    byte[]? pdfBytes,
    CancellationToken ct)
    {
        // =========================================================
        // VALIDATION
        // =========================================================

        if (request == null)
            throw new ArgumentNullException(nameof(request));

        if (string.IsNullOrWhiteSpace(request.To))
            throw new ArgumentException(
                "Recipient email is required.",
                nameof(request.To));

        if (model == null)
            throw new ArgumentNullException(nameof(model));

        // =========================================================
        // SMTP CONFIGURATION
        // Reads from:
        //
        // "Smtp": {
        //     "Host": "...",
        //     "Port": 587,
        //     "Username": "...",
        //     "Password": "...",
        //     "FromEmail": "...",
        //     "FromName": "..."
        // }
        // =========================================================

        var smtpSection = _configuration.GetSection("Smtp");

        string smtpHost =
            smtpSection["Host"] ?? string.Empty;

        int smtpPort = int.TryParse(
            smtpSection["Port"],
            out var configuredPort)
            ? configuredPort
            : 587;

        string smtpUsername =
            smtpSection["Username"] ?? string.Empty;

        string smtpPassword =
            smtpSection["Password"] ?? string.Empty;

        string fromEmail =
            smtpSection["FromEmail"]
            ?? smtpUsername;

        string fromName =
            smtpSection["FromName"]
            ?? "Adani Insurance Portal";

        // =========================================================
        // VALIDATE SMTP SETTINGS
        // =========================================================

        if (string.IsNullOrWhiteSpace(smtpHost))
        {
            throw new InvalidOperationException(
                "SMTP configuration is missing. Configure Smtp:Host in appsettings.json.");
        }

        if (string.IsNullOrWhiteSpace(smtpUsername))
        {
            throw new InvalidOperationException(
                "SMTP configuration is missing. Configure Smtp:Username in appsettings.json.");
        }

        if (string.IsNullOrWhiteSpace(smtpPassword))
        {
            throw new InvalidOperationException(
                "SMTP configuration is missing. Configure Smtp:Password in appsettings.json.");
        }

        if (string.IsNullOrWhiteSpace(fromEmail))
        {
            throw new InvalidOperationException(
                "SMTP configuration is missing. Configure Smtp:FromEmail in appsettings.json.");
        }

        // =========================================================
        // PREPARE EMAIL BODY
        // =========================================================

        string bodyText = WebUtility.HtmlEncode(
            request.Body ?? string.Empty);

        bodyText = bodyText
            .Replace("\r\n", "<br/>")
            .Replace("\n", "<br/>");

        // =========================================================
        // CREATE MAIL
        // =========================================================

        using var mail = new MailMessage
        {
            Subject = string.IsNullOrWhiteSpace(request.Subject)
                ? "Engineering / Erection All Risk (EAR) - Quotation"
                : request.Subject.Trim(),

            IsBodyHtml = true,

            Body =
                "<div style='font-family:Arial,sans-serif;" +
                "font-size:14px;color:#111;'>" +
                bodyText +
                "</div>",

            From = new MailAddress(
                fromEmail,
                fromName)
        };

        // =========================================================
        // TO RECIPIENTS
        // Supports:
        //
        // abc@gmail.com
        // abc@gmail.com;xyz@gmail.com
        // abc@gmail.com,xyz@gmail.com
        // =========================================================

        foreach (var address in SplitRecipients(request.To))
        {
            if (!string.IsNullOrWhiteSpace(address))
            {
                mail.To.Add(address);
            }
        }

        // =========================================================
        // CC RECIPIENTS
        // =========================================================

        foreach (var address in SplitRecipients(request.Cc))
        {
            if (!string.IsNullOrWhiteSpace(address))
            {
                mail.CC.Add(address);
            }
        }

        // =========================================================
        // EXCEL ATTACHMENT
        // =========================================================

        if (string.Equals(
                request.KeepExcel,
                "1",
                StringComparison.OrdinalIgnoreCase)
            && excelBytes != null
            && excelBytes.Length > 0)
        {
            var excelStream = new MemoryStream(
                excelBytes,
                writable: false);

            mail.Attachments.Add(
                new Attachment(
                    excelStream,
                    $"EAR_RFQ_{model.QuoteId}.xlsx",
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
        }

        // =========================================================
        // PDF ATTACHMENT
        // =========================================================

        if (string.Equals(
                request.KeepPdf,
                "1",
                StringComparison.OrdinalIgnoreCase)
            && pdfBytes != null
            && pdfBytes.Length > 0)
        {
            var pdfStream = new MemoryStream(
                pdfBytes,
                writable: false);

            mail.Attachments.Add(
                new Attachment(
                    pdfStream,
                    $"EAR_GenerateSlip_{model.QuoteId}_{model.QuotationId}.pdf",
                    MediaTypeNames.Application.Pdf));
        }

        // =========================================================
        // SMTP CLIENT
        // =========================================================

        using var smtp = new SmtpClient
        {
            Host = smtpHost,

            Port = smtpPort,

            EnableSsl = true,

            UseDefaultCredentials = false,

            DeliveryMethod =
                SmtpDeliveryMethod.Network,

            Credentials =
                new NetworkCredential(
                    smtpUsername,
                    smtpPassword)
        };

        // Gmail SMTP requires TLS 1.2+
        ServicePointManager.SecurityProtocol =
            SecurityProtocolType.Tls12;

        // =========================================================
        // CANCELLATION CHECK
        // =========================================================

        ct.ThrowIfCancellationRequested();

        // =========================================================
        // SEND EMAIL
        // =========================================================

        await smtp.SendMailAsync(
            mail,
            ct);
    }
    private static IEnumerable<string> SplitRecipients(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        foreach (var item in text.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var value = item.Trim();
            if (!string.IsNullOrWhiteSpace(value)) yield return value;
        }
    }
}