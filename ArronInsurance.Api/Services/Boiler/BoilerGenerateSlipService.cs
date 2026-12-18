using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using ArronInsurance.Api.DTOs.Boiler;
using ArronInsurance.Api.Models.Common;
using ArronInsurance.Api.Repositories.Boiler;

namespace ArronInsurance.Api.Services.Boiler;

/// <summary>Business logic for Boiler Generate Slip (old Print_Boiler_Risk_Calc_Master.aspx) — mirrors CPMGenerateSlipService.</summary>
public interface IBoilerGenerateSlipService
{
    Task<BoilerGenerateSlipDTO?> LoadAsync(long quoteId, long quotationId, int productId, int locationId, CancellationToken ct);
    Task<IReadOnlyList<EmailRecipientViewModel>> SearchEmailRecipientsAsync(string searchTerm, CancellationToken ct);
    Task SendMailAsync(BoilerGenerateSlipMailRequestDTO request, BoilerGenerateSlipDTO model, byte[]? excelBytes, byte[]? pdfBytes, CancellationToken ct);
}

public sealed class BoilerGenerateSlipService : IBoilerGenerateSlipService
{
    private readonly IBoilerGenerateSlipRepository _repository;
    private readonly IConfiguration _configuration;

    public BoilerGenerateSlipService(IBoilerGenerateSlipRepository repository, IConfiguration configuration)
    {
        _repository = repository;
        _configuration = configuration;
    }

    /// <summary>Loads the slip and marks the quotation as generated ('Yes'), same as CPM.</summary>
    public async Task<BoilerGenerateSlipDTO?> LoadAsync(long quoteId, long quotationId, int productId, int locationId, CancellationToken ct)
    {
        if (quoteId <= 0 || quotationId <= 0) return null;
        var model = await _repository.GetAsync(quoteId, quotationId, productId, locationId, ct);
        if (model is null) return null;
        await _repository.MarkGeneratedAsync(quotationId, ct);
        return model;
    }

    public Task<IReadOnlyList<EmailRecipientViewModel>> SearchEmailRecipientsAsync(string searchTerm, CancellationToken ct)
        => _repository.SearchEmailRecipientsAsync(searchTerm, ct);

    /// <summary>Server-side SMTP send using the "Smtp" config section (same as CPM / Engineering).</summary>
    public async Task SendMailAsync(
        BoilerGenerateSlipMailRequestDTO request, BoilerGenerateSlipDTO model,
        byte[]? excelBytes, byte[]? pdfBytes, CancellationToken ct)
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
            Subject = string.IsNullOrWhiteSpace(request.Subject) ? BoilerGenerateSlipMailRequestDTO.DefaultSubject : request.Subject.Trim(),
            IsBodyHtml = true,
            Body = "<div style='font-family:Arial,sans-serif;font-size:14px;color:#111;'>" + body + "</div>",
            From = new MailAddress(fromEmail, fromName)
        };
        foreach (var a in SplitRecipients(request.To)) mail.To.Add(a);
        foreach (var a in SplitRecipients(request.Cc)) mail.CC.Add(a);

        if (request.KeepExcel == "1" && excelBytes is { Length: > 0 })
            mail.Attachments.Add(new Attachment(new MemoryStream(excelBytes, writable: false), ExcelFileName(model),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
        if (request.KeepPdf == "1" && pdfBytes is { Length: > 0 })
            mail.Attachments.Add(new Attachment(new MemoryStream(pdfBytes, writable: false), PdfFileName(model),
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

    // Short names, same pattern as CPM Generate Slip.
    public static string ExcelFileName(BoilerGenerateSlipDTO m) => $"Boiler_RFQ_{m.QuoteId}.xlsx";
    public static string WordFileName(BoilerGenerateSlipDTO m) => $"Boiler_RFQ_{m.QuoteId}_{m.QuotationId}.doc";
    public static string PdfFileName(BoilerGenerateSlipDTO m) => $"Boiler_GenerateSlip_{m.QuoteId}_{m.QuotationId}.pdf";

    private static IEnumerable<string> SplitRecipients(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : text.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
