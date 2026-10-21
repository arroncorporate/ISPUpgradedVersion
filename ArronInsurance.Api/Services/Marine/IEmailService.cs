namespace ArronInsurance.Api.Services;

public interface IEmailService
{
    Task SendAsync(
        string to,
        string cc,
        string subject,
        string body,
        IReadOnlyList<GeneratedDocument> attachments,
        CancellationToken cancellationToken);
}
