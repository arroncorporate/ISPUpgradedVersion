using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Threading;
using System.Threading.Tasks;
using ArronInsurance.Api.DTOs.CPM;
using ArronInsurance.Api.Models.Common;
using ArronInsurance.Api.Repositories.CPM;
using Microsoft.Extensions.Configuration;

namespace ArronInsurance.Api.Services.CPM;

/// <summary>Business logic for CPM Generate Slip (mirrors EngineeringAboveGenerateSlipService).</summary>
public interface ICPMGenerateSlipService
{
    Task<CPMGenerateSlipDTO?> LoadAsync(long quoteId, long quotationId, int productId, CancellationToken ct);
    Task<IReadOnlyList<EmailRecipientViewModel>> SearchEmailRecipientsAsync(string searchTerm, CancellationToken ct);
    Task SendMailAsync(CPMGenerateSlipMailRequestDTO request, CPMGenerateSlipDTO model, byte[]? excelBytes, byte[]? pdfBytes, CancellationToken ct);
}

public sealed class CPMGenerateSlipService : ICPMGenerateSlipService
{
    public const string DefaultSubject = "Contractor's Plant & Machinery (CPM) - Request for Quote";

    private readonly ICPMGenerateSlipRepository _repository;
    private readonly IConfiguration _configuration;

    public CPMGenerateSlipService(ICPMGenerateSlipRepository repository, IConfiguration configuration)
    {
        _repository = repository;
        _configuration = configuration;
    }

    /// <summary>Loads slip data and marks the quotation as generated ('Yes'), like Engineering.</summary>
    public async Task<CPMGenerateSlipDTO?> LoadAsync(long quoteId, long quotationId, int productId, CancellationToken ct)
    {
        if (quoteId <= 0 || quotationId <= 0) return null;

        var model = await _repository.GetAsync(quoteId, quotationId, productId, ct);
        if (model is null) return null;

        await _repository.MarkGeneratedAsync(quotationId, ct);
        return model;
    }

    public Task<IReadOnlyList<EmailRecipientViewModel>> SearchEmailRecipientsAsync(string searchTerm, CancellationToken ct)
        => _repository.SearchEmailRecipientsAsync(searchTerm, ct);

    /// <summary>Server-side SMTP send using the "Smtp" config section (same as Engineering).</summary>
    public async Task SendMailAsync(
        CPMGenerateSlipMailRequestDTO request,
        CPMGenerateSlipDTO model,
        byte[]? excelBytes,
        byte[]? pdfBytes,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(model);
        if (string.IsNullOrWhiteSpace(request.To))
            throw new ArgumentException("Recipient email is required.", nameof(request.To));

        var smtp = _configuration.GetSection("Smtp");
        var host = smtp["Host"] ?? "";
        var port = int.TryParse(smtp["Port"], out var p) ? p : 587;
        var username = smtp["Username"] ?? "";
        var password = smtp["Password"] ?? "";
        var fromEmail = smtp["FromEmail"] ?? username;
        var fromName = smtp["FromName"] ?? "Adani Insurance Portal";

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(fromEmail))
            throw new InvalidOperationException(
                "SMTP configuration is missing. Configure Smtp:Host, Username, Password and FromEmail in appsettings.json.");

        var body = WebUtility.HtmlEncode(request.Body ?? "").Replace("\r\n", "<br/>").Replace("\n", "<br/>");

        using var mail = new MailMessage
        {
            Subject = string.IsNullOrWhiteSpace(request.Subject) ? DefaultSubject : request.Subject.Trim(),
            IsBodyHtml = true,
            Body = "<div style='font-family:Arial,sans-serif;font-size:14px;color:#111;'>" + body + "</div>",
            From = new MailAddress(fromEmail, fromName)
        };

        foreach (var address in SplitRecipients(request.To)) mail.To.Add(address);
        foreach (var address in SplitRecipients(request.Cc)) mail.CC.Add(address);

        if (request.KeepExcel == "1" && excelBytes is { Length: > 0 })
            mail.Attachments.Add(new Attachment(
                new MemoryStream(excelBytes, writable: false),
                ExcelFileName(model),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));

        if (request.KeepPdf == "1" && pdfBytes is { Length: > 0 })
            mail.Attachments.Add(new Attachment(
                new MemoryStream(pdfBytes, writable: false),
                PdfFileName(model),
                MediaTypeNames.Application.Pdf));

        using var client = new SmtpClient
        {
            Host = host,
            Port = port,
            EnableSsl = true,
            UseDefaultCredentials = false,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Credentials = new NetworkCredential(username, password)
        };

        ct.ThrowIfCancellationRequested();
        await client.SendMailAsync(mail, ct);
    }

    // File names shared with the controller/export service.
    public static string ExcelFileName(CPMGenerateSlipDTO m) => $"CPM_RFQ_{m.QuoteId}.xlsx";
    public static string WordFileName(CPMGenerateSlipDTO m) => $"CPM_RFQ_{m.QuoteId}_{m.QuotationId}.doc";
    public static string PdfFileName(CPMGenerateSlipDTO m) => $"CPM_GenerateSlip_{m.QuoteId}_{m.QuotationId}.pdf";

    private static IEnumerable<string> SplitRecipients(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        foreach (var item in text.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            yield return item;
    }
}
