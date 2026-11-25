using ArronInsurance.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace ArronInsurance.Api.Controllers;

using System.Security.Claims;
[ApiController]
[Route("api/portal/notifications")]
[Authorize]
public sealed class PortalNotificationController : ControllerBase
{
    private readonly IPortalNotificationService _service;

    public PortalNotificationController(
        IPortalNotificationService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<IActionResult> GetNotifications(
        CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
        {
            return Unauthorized(new
            {
                success = false,
                message = "Valid login is required."
            });
        }

        var notifications = await _service.GetNotificationsAsync(
            loginId,
            cancellationToken);

        return Ok(new
        {
            success = true,
            data = notifications
        });
    }

    private bool TryGetLoginId(out int loginId)
    {
        loginId = 0;

        var claimValue =
            User.FindFirst("LoginId")?.Value ??
            User.FindFirst("loginId")?.Value ??
            User.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
            User.FindFirst("sub")?.Value;

        return int.TryParse(claimValue, out loginId) && loginId > 0;
    }

    private bool TryGetLoginIdOld(out int loginId)
    {
        loginId = 0;

        var claimValue =
            User.FindFirst("LoginId")?.Value ??
            User.FindFirst("loginId")?.Value;

        return int.TryParse(claimValue, out loginId) && loginId > 0;
    }


    [HttpPut("{notificationId:long}/read")]
    public async Task<IActionResult> MarkAsRead(
        long notificationId,
        CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
        {
            return Unauthorized(new
            {
                success = false,
                message = "Valid login is required."
            });
        }

        if (notificationId <= 0 || notificationId > int.MaxValue)
        {
            return BadRequest(new
            {
                success = false,
                message = "Invalid notification ID."
            });
        }

        var updated = await _service.MarkAsReadAsync(
            (int)notificationId,
            loginId,
            cancellationToken);

        if (!updated)
        {
            return NotFound(new
            {
                success = false,
                message = "Notification not found for this user."
            });
        }

        return Ok(new
        {
            success = true,
            message = "Notification marked as read."
        });
    }

}