//using ArronInsurance.Api.Master.UserPermission.DTOs;
//using ArronInsurance.Api.Master.UserPermission.Services;
//using Microsoft.AspNetCore.Mvc;

//namespace ArronInsurance.Api.Master.UserPermission.Controllers;

//[ApiController]
//[Route("api/master/user-permission")]
//public sealed class UserPermissionController : ControllerBase
//{
//    private readonly IUserPermissionService _service;

//    public UserPermissionController(IUserPermissionService service)
//    {
//        _service = service;
//    }

//    [HttpGet("users")]
//    public async Task<IActionResult> Users([FromQuery] int locationId, CancellationToken cancellationToken)
//    {
//        if (locationId <= 0) return BadRequest(new { message = "Valid locationId is required." });
//        return Ok(await _service.GetUsersAsync(locationId, cancellationToken));
//    }

//    [HttpGet("modules")]
//    public async Task<IActionResult> Modules(CancellationToken cancellationToken)
//        => Ok(await _service.GetModulesAsync(cancellationToken));

//    [HttpGet("list")]
//    public async Task<IActionResult> List([FromQuery] int userId, [FromQuery] int locationId, [FromQuery] string mode = "old", CancellationToken cancellationToken = default)
//    {
//        if (userId < 0 || locationId <= 0) return BadRequest(new { message = "Valid userId and locationId are required." });
//        return Ok(await _service.GetPermissionsAsync(userId, locationId, mode, cancellationToken));
//    }

//    [HttpPost("save")]
//    public async Task<IActionResult> Save([FromBody] SaveUserPermissionRequest request, CancellationToken cancellationToken)
//    {
//        if (request.UserId <= 0) return BadRequest(new { message = "Please select a user." });
//        if (request.LocationId <= 0) return BadRequest(new { message = "Valid locationId is required." });

//        await _service.SaveAsync(request, cancellationToken);
//        return Ok(new { success = true, message = "Information successfully saved." });
//    }
//}



using ArronInsurance.Api.Master.UserPermission.DTOs;
using ArronInsurance.Api.Master.UserPermission.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Master.UserPermission.Controllers;

[ApiController]
[Route("api/master/user-permission")]
public sealed class UserPermissionController : ControllerBase
{
    private readonly IUserPermissionService _service;

    public UserPermissionController(IUserPermissionService service)
    {
        _service = service;
    }

    [HttpGet("users")]
    public async Task<IActionResult> Users(
        CancellationToken cancellationToken = default)
    {
        return Ok(
            await _service.GetUsersAsync(cancellationToken)
        );
    }

    [HttpGet("modules")]
    public async Task<IActionResult> Modules(
        CancellationToken cancellationToken = default)
    {
        return Ok(
            await _service.GetModulesAsync(cancellationToken)
        );
    }

    [HttpGet("list")]
    public async Task<IActionResult> List(
        [FromQuery] int userId,
        [FromQuery] string mode = "old",
        CancellationToken cancellationToken = default)
    {
        if (userId <= 0)
        {
            return BadRequest(new
            {
                message = "Please select a valid user."
            });
        }

        return Ok(
            await _service.GetPermissionsAsync(
                userId,
                mode,
                cancellationToken
            )
        );
    }

    [HttpPost("save")]
    public async Task<IActionResult> Save(
        [FromBody] SaveUserPermissionRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.UserId <= 0)
        {
            return BadRequest(new
            {
                message = "Please select a user."
            });
        }

        await _service.SaveAsync(
            request,
            cancellationToken
        );

        return Ok(new
        {
            success = true,
            message = "Information successfully saved."
        });
    }
}