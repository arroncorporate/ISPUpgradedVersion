using ArronInsurance.Api.DTOs;

namespace ArronInsurance.Api.Services;

public interface ISatEmailDirectoryService
{
    Task<IReadOnlyList<SatEmailRecipientDto>> SearchRecipientsAsync(
        string searchTerm, CancellationToken cancellationToken = default);
}