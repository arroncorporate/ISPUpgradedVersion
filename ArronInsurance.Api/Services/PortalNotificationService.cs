using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.Repositories;

namespace ArronInsurance.Api.Services;

public sealed class PortalNotificationService
    : IPortalNotificationService
{
    private readonly IPortalNotificationRepository _repository;

    public PortalNotificationService(
        IPortalNotificationRepository repository)
    {
        _repository = repository;
    }

    public async Task<IReadOnlyList<PortalNotificationDto>>
        GetNotificationsAsync(
            int loginId,
            CancellationToken cancellationToken = default)
    {
        return await _repository.GetNotificationsAsync(
            loginId,
            cancellationToken);
    }


    public async Task<bool> MarkAsReadAsync(
       int notificationId,
       int loginId,
       CancellationToken cancellationToken = default)
    {
        return await _repository.MarkAsReadAsync(
            notificationId,
            loginId,
            cancellationToken);
    }
}