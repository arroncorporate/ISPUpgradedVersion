using ArronInsurance.Api.DTOs;

namespace ArronInsurance.Api.Services;

public interface IPortalNotificationService
{
    Task<IReadOnlyList<PortalNotificationDto>> GetNotificationsAsync(
        int loginId,
        CancellationToken cancellationToken = default);

    Task<bool> MarkAsReadAsync(
        int notificationId,
        int loginId,
        CancellationToken cancellationToken = default);
}