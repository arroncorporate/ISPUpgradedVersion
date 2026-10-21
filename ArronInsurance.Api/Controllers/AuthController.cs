using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers;

[ApiController]
[Route("api/auth")]
[AllowAnonymous]
public class AuthController : ControllerBase
{
    private readonly IAuthService _auth;
    private readonly IOtpService _otp;

    public AuthController(IAuthService auth, IOtpService otp)
    {
        _auth = auth;
        _otp = otp;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
        var result = await _auth.LoginAsync(request, ip);

        if (!result.Success)
        {
            if (result.Message == "IP_DENIED")
                return StatusCode(403, result);

            return Unauthorized(result);
        }

        return Ok(result);
    }

    [HttpPost("request-otp")]
    public async Task<IActionResult> RequestOtp(OtpRequest request)
    {
        return Ok(await _otp.RequestOtpAsync(request.UserId, request.Email));
    }

    [HttpPost("verify-otp")]
    public async Task<IActionResult> VerifyOtp(OtpVerifyRequest request)
    {
        return Ok(await _otp.VerifyOtpAsync(request.UserId, request.Otp));
    }
}
