namespace ArronInsurance.Api.Services;

public interface ISatEmailService
{
    Task SendAsync(
        string to,
        string cc,
        string subject,
        string body,
        IReadOnlyList<SatGeneratedDocument> attachments,
        CancellationToken cancellationToken);
}