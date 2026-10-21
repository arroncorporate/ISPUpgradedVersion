namespace ArronInsurance.Api.Services;

public interface ICglEmailService
{
    Task SendAsync(
        string to,
        string cc,
        string subject,
        string body,
        IReadOnlyList<CglGeneratedDocument> attachments,
        CancellationToken cancellationToken);
}
