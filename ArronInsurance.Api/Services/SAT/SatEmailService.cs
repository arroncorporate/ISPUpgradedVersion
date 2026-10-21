using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;

namespace ArronInsurance.Api.Services;

/// <summary>
/// Sends SAT Generate Slip emails over SMTP. This is a from-scratch implementation —
/// it does NOT reference ICglEmailService/CglEmailService in any way (those live in a
/// separate project and cannot be depended on). It uses only System.Net.Mail, which
/// ships with the .NET runtime (no NuGet package required).
///
/// Body is kept as PLAIN TEXT (IsBodyHtml = false), matching the legacy
/// SAT_GenerateSlip.aspx.cs btnSendMail_Click behavior exactly — this is a deliberate
/// difference from CGL's HTML-formatted email body.
///
/// Reads the same "Smtp:*" configuration keys used by the main project's email
/// service (Smtp:Host, Smtp:Port, Smtp:Username, Smtp:Password, Smtp:FromEmail,
/// Smtp:FromName). CONFIRM this section exists in SAT's own appsettings.json —
/// see Open Question #2 below if it uses a different key name in your SAT project.
/// </summary>
public sealed class SatEmailService : ISatEmailService
{
    private readonly IConfiguration _configuration;

    public SatEmailService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public async Task SendAsync(
        string to,
        string cc,
        string subject,
        string body,
        IReadOnlyList<SatGeneratedDocument> attachments,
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
            IsBodyHtml = false,
            Body = body,
            Priority = MailPriority.Normal
        };

        // Same anti-spam headers as the legacy ASPX's btnSendMail_Click.
        mail.Headers.Add("X-Mailer", "Arron Insurance Portal");
        mail.Headers.Add("X-Priority", "3");
        mail.Headers.Add("X-MSMail-Priority", "Normal");
        mail.Headers.Add("Importance", "Normal");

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

    private static string[] SplitAddresses(string addresses)
        => addresses.Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}