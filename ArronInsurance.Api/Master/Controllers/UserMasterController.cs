using ArronInsurance.Api.Master.DTOs;
using ArronInsurance.Api.Master.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Master.Controllers;

[ApiController]
[Route("api/master/user")]
[Authorize]
public class UserMasterController : ControllerBase
{
    private readonly IUserMasterService _service;

    public UserMasterController(IUserMasterService service)
    {
        _service = service;
    }

    // Replace this with your JWT/session user ID once authentication middleware is connected.
    private int CurrentLoginId
    {
        get
        {
            if (int.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out var id))
                return id;
            return 0;
        }
    }

    [HttpGet("locations")]
    public async Task<IActionResult> Locations()
        => Ok(await _service.GetLocationsAsync());

    [HttpGet("list")]
    public async Task<IActionResult> List([FromQuery] int locationId = 1)
        => Ok(await _service.GetUsersAsync(locationId));

    [HttpGet("under-accounts")]
    public async Task<IActionResult> UnderAccounts([FromQuery] int locationId = 1)
        => Ok(await _service.GetUnderAccountsAsync(locationId));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var result = await _service.GetByIdAsync(id, CurrentLoginId);
        return result == null ? NotFound(new { message = "User not found or access denied." }) : Ok(result);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] UserMasterRequest request)
    {
        var result = await _service.SaveAsync(request, CurrentLoginId);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UserMasterRequest request)
    {
        request.UserId = id;
        var result = await _service.UpdateAsync(request, CurrentLoginId);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await _service.DeleteAsync(id, CurrentLoginId);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpGet("insurance-companies")]
    public async Task<IActionResult> GetInsuranceCompanies()
    {
        var companies = await _service.GetInsuranceCompaniesAsync();

        return Ok(companies);
    }
}
