using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Threading;
using System.Threading.Tasks;
using ArronInsurance.Api.Models.CAR;
using ArronInsurance.Api.Models.Common;
using ArronInsurance.Api.Repositories.CAR;
using Microsoft.Extensions.Configuration;

namespace ArronInsurance.Api.Services.CAR;

// ─────────────────────────────────────────────────────────────────────────────
// SERVICE INTERFACE
// ─────────────────────────────────────────────────────────────────────────────

public interface ICARAboveGenerateSlipService
{
    Task<CARAboveGenerateSlipViewModel?> LoadAsync(
        long quoteId, long quotationId, int productId, CancellationToken ct);

    Task SendMailAsync(
        CARAboveGenerateSlipMailRequest   request,
        CARAboveGenerateSlipViewModel     model,
        byte[]?                           excelBytes,
        byte[]?                           pdfBytes,
        CancellationToken                 ct);

    Task<IReadOnlyList<EmailRecipientViewModel>> SearchEmailRecipientsAsync(
        string searchTerm, CancellationToken ct);
}

// ─────────────────────────────────────────────────────────────────────────────
// SERVICE IMPLEMENTATION
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Business-logic layer for CAR Above Risk Generate Slip.
/// Mirrors EngineeringAboveGenerateSlipService but uses CAR-specific types
/// so that EAR code is never touched.
/// </summary>
public sealed class CARAboveGenerateSlipService : ICARAboveGenerateSlipService
{
    private readonly ICARAboveGenerateSlipRepository _repository;
    private readonly ICARAboveGenerateSlipExportService _exports;
    private readonly IConfiguration _configuration;

    public CARAboveGenerateSlipService(
        ICARAboveGenerateSlipRepository    repository,
        ICARAboveGenerateSlipExportService exports,
        IConfiguration                     configuration)
    {
        _repository    = repository;
        _exports       = exports;
        _configuration = configuration;
    }

    // ── Load ──────────────────────────────────────────────────────────────

    public async Task<CARAboveGenerateSlipViewModel?> LoadAsync(
        long quoteId, long quotationId, int productId, CancellationToken ct)
    {
        if (quoteId <= 0 || quotationId <= 0) return null;

        var model = await _repository.GetAsync(quoteId, quotationId, productId, ct);
        if (model == null) return null;

        await _repository.MarkGeneratedAsync(quoteId, quotationId, ct);
        return model;
    }

    // ── Email recipient search ────────────────────────────────────────────

    public Task<IReadOnlyList<EmailRecipientViewModel>> SearchEmailRecipientsAsync(
        string searchTerm, CancellationToken ct)
        => _repository.SearchEmailRecipientsAsync(searchTerm, ct);

    // ── Send mail ─────────────────────────────────────────────────────────

    public async Task SendMailAsync(
        CARAboveGenerateSlipMailRequest request,
        CARAboveGenerateSlipViewModel   model,
        byte[]?                         excelBytes,
        byte[]?                         pdfBytes,
        CancellationToken               ct)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (model   == null) throw new ArgumentNullException(nameof(model));
        if (string.IsNullOrWhiteSpace(request.To))
            throw new ArgumentException("Recipient email is required.", nameof(request.To));

        // ── SMTP configuration ────────────────────────────────────────────
        // Reads from appsettings.json:
        // "Smtp": { "Host":"...", "Port":587, "Username":"...",
        //           "Password":"...", "FromEmail":"...", "FromName":"..." }
        // ─────────────────────────────────────────────────────────────────

        var smtp = _configuration.GetSection("Smtp");

        string smtpHost     = smtp["Host"]      ?? string.Empty;
        int    smtpPort     = int.TryParse(smtp["Port"], out var p) ? p : 587;
        string smtpUsername = smtp["Username"]  ?? string.Empty;
        string smtpPassword = smtp["Password"]  ?? string.Empty;
        string fromEmail    = smtp["FromEmail"] ?? smtpUsername;
        string fromName     = smtp["FromName"]  ?? "Adani Insurance Portal";

        if (string.IsNullOrWhiteSpace(smtpHost))
            throw new InvalidOperationException(
                "SMTP configuration missing: Smtp:Host not set in appsettings.json.");
        if (string.IsNullOrWhiteSpace(smtpUsername))
            throw new InvalidOperationException(
                "SMTP configuration missing: Smtp:Username not set in appsettings.json.");
        if (string.IsNullOrWhiteSpace(smtpPassword))
            throw new InvalidOperationException(
                "SMTP configuration missing: Smtp:Password not set in appsettings.json.");
        if (string.IsNullOrWhiteSpace(fromEmail))
            throw new InvalidOperationException(
                "SMTP configuration missing: Smtp:FromEmail not set in appsettings.json.");

        // ── Build email body ──────────────────────────────────────────────
        string bodyHtml =
            "<div style='font-family:Arial,sans-serif;font-size:14px;color:#111;'>" +
            WebUtility.HtmlEncode(request.Body ?? string.Empty)
                .Replace("\r\n", "<br/>")
                .Replace("\n",   "<br/>") +
            "</div>";

        // ── Compose mail ──────────────────────────────────────────────────
        using var mail = new MailMessage
        {
            Subject    = string.IsNullOrWhiteSpace(request.Subject)
                             ? "Engineering / Contractors All Risk (CAR) - Quotation"
                             : request.Subject.Trim(),
            IsBodyHtml = true,
            Body       = bodyHtml,
            From       = new MailAddress(fromEmail, fromName),
        };

        foreach (var addr in SplitRecipients(request.To))   mail.To.Add(addr);
        foreach (var addr in SplitRecipients(request.Cc))   mail.CC.Add(addr);

        // Excel attachment
        if (string.Equals(request.KeepExcel, "1", StringComparison.OrdinalIgnoreCase)
            && excelBytes is { Length: > 0 })
        {
            mail.Attachments.Add(new Attachment(
                new System.IO.MemoryStream(excelBytes, writable: false),
                $"CAR_RFQ_{model.QuoteId}.xlsx",
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
        }

        // PDF attachment
        if (string.Equals(request.KeepPdf, "1", StringComparison.OrdinalIgnoreCase)
            && pdfBytes is { Length: > 0 })
        {
            mail.Attachments.Add(new Attachment(
                new System.IO.MemoryStream(pdfBytes, writable: false),
                $"CAR_GenerateSlip_{model.QuoteId}_{model.QuotationId}.pdf",
                MediaTypeNames.Application.Pdf));
        }

        // ── SMTP client ───────────────────────────────────────────────────
        using var smtpClient = new SmtpClient
        {
            Host                  = smtpHost,
            Port                  = smtpPort,
            EnableSsl             = true,
            UseDefaultCredentials = false,
            DeliveryMethod        = SmtpDeliveryMethod.Network,
            Credentials           = new System.Net.NetworkCredential(smtpUsername, smtpPassword),
        };

        System.Net.ServicePointManager.SecurityProtocol =
            System.Security.Authentication.SslProtocols.Tls12 == 0
                ? System.Net.SecurityProtocolType.Tls12
                : System.Net.SecurityProtocolType.Tls12;

        ct.ThrowIfCancellationRequested();
        await smtpClient.SendMailAsync(mail, ct);
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static IEnumerable<string> SplitRecipients(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        foreach (var item in text.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var v = item.Trim();
            if (!string.IsNullOrWhiteSpace(v)) yield return v;
        }
    }
}
