using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ArronInsurance.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/dashboard")]
public class DashboardController : ControllerBase
{
    private readonly IDashboardService _dashboardService;

    public DashboardController(IDashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    [HttpGet]
    public async Task<IActionResult> GetDashboard(
        [FromQuery] long userId,
        [FromQuery] int loginType,
        [FromQuery] int locationId)
    {

        // Get UserId from JWT
        var tokenUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                          ?? User.FindFirstValue("sub");

        if (!long.TryParse(tokenUserId, out var jwtUserId) || jwtUserId <= 0)
            return Unauthorized(new
            {
                success = false,
                message = "Invalid or missing user identity."
            });

        if (userId <= 0)
            return BadRequest(new { success = false, message = "Invalid userId." });

        // Use authenticated user from JWT
        userId = jwtUserId;

        var result = await _dashboardService.GetDashboardAsync(
            userId,
            loginType,
            locationId);

        return Ok(result);

        //var result = await _dashboardService.GetDashboardAsync(userId, loginType, locationId);
        //return Ok(result);
    }

    [HttpPost("create-quote")]
    public async Task<IActionResult> CreateQuote([FromBody] CreateQuoteRequest request)
    {
        var tokenUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                         ?? User.FindFirstValue("sub");

        if (!long.TryParse(tokenUserId, out var jwtUserId) || jwtUserId <= 0)
        {
            return Unauthorized(new
            {
                success = false,
                message = "Invalid or missing user identity."
            });
        }


        if (request.UserId <= 0 || request.MarketingClientId <= 0 || request.CallId <= 0)
            return BadRequest(new { success = false, message = "Required quote information is missing." });
        request.UserId = (int)jwtUserId;
        var result = await _dashboardService.CreateQuoteAsync(request);
        return Ok(result);
    }


    // Dashboard

    // AGEL - total + product counts + entity (insured name) counts  (rights wise)
    [HttpGet("agel-counts")]
    public async Task<IActionResult> GetAgelCounts()
    {
        var tokenUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                          ?? User.FindFirstValue("sub");

        if (!long.TryParse(tokenUserId, out var jwtUserId) || jwtUserId <= 0)
        {
            return Unauthorized(new
            {
                success = false,
                message = "Invalid or missing user identity."
            });
        }

        var result = await _dashboardService.GetAgelSummaryAsync(jwtUserId);
        return Ok(result);
    }

    // AGEL - all products (IAR, CGL, Marine, EAR, PEEI, SAT)  (rights wise)
    // entity = AEL / APSEZ / ATGL / AESL / APPL / APL / ACC / Ambuja / NDTV / Others (empty = all)
    [HttpGet("agel-products")]
    public async Task<IActionResult> GetAgelProducts(
        [FromQuery] string? search,
        [FromQuery] string? product,
        [FromQuery] string? entity,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10)
    {
        var tokenUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                          ?? User.FindFirstValue("sub");

        if (!long.TryParse(tokenUserId, out var jwtUserId) || jwtUserId <= 0)
        {
            return Unauthorized(new
            {
                success = false,
                message = "Invalid or missing user identity."
            });
        }

        var result = await _dashboardService.GetAgelProductsAsync(jwtUserId, search, product, entity, pageNumber, pageSize);
        return Ok(result);
    }
}
