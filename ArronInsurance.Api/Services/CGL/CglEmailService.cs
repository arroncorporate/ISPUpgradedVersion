using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;

namespace ArronInsurance.Api.Services;

public sealed class lEmailService : ICglEmailService
{
    private readonly IConfiguration _configuration;

    public lEmailService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public async Task SendAsync(
        string to,
        string cc,
        string subject,
        string body,
        IReadOnlyList<CglGeneratedDocument> attachments,
        CancellationToken cancellationToken)
    {
        var host = _configuration["Smtp:Host"] ?? "smtp.office365.com";
        var port = _configuration.GetValue<int>("Smtp:Port", 587);
        var username = _configuration["Smtp:Username"];
        var password = _configuration["Smtp:Password"];
        var fromEmail = _configuration["Smtp:FromEmail"];
        var fromName = _configuration["Smtp:FromName"] ?? "Arron Insurance Portal";

        if (string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password) ||
            string.IsNullOrWhiteSpace(fromEmail))
            throw new InvalidOperationException("SMTP credentials and sender address are not configured.");

        using var mail = new MailMessage
        {
            From = new MailAddress(fromEmail, fromName),
            Subject = subject,
            IsBodyHtml = true,
            Body = $"<div style=\"font-family:Arial,sans-serif;font-size:14px;color:#111;\">{FormatBody(body)}</div>"
        };
        foreach (var address in SplitAddresses(to))
            mail.To.Add(new MailAddress(address));

        foreach (var address in SplitAddresses(cc))
            mail.CC.Add(new MailAddress(address));

        foreach (var attachment in attachments)
        {
            mail.Attachments.Add(new Attachment(
                new MemoryStream(attachment.Content, writable: false),
                attachment.FileName,
                attachment.ContentType));
        }

        using var smtp = new SmtpClient(host, port)
        {
            EnableSsl = true,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(username, password),
            DeliveryMethod = SmtpDeliveryMethod.Network
        };

        await smtp.SendMailAsync(mail, cancellationToken);
    }

    private static string FormatBody(string body)
        => WebUtility.HtmlEncode(body)
            .Replace("\r\n", "<br/>")
            .Replace("\n", "<br/>");

    private static string[] SplitAddresses(string addresses)
        => addresses.Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}
