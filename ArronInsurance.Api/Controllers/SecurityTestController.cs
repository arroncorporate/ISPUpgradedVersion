using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers;

[ApiController]
[Route("api/security-test")]
[Authorize]
public class SecurityTestController : ControllerBase
{
    [HttpGet]
    public IActionResult Test()
    {
        return Ok(new
        {
            success = true,
            message = "JWT authentication is working."
        });
    }
}