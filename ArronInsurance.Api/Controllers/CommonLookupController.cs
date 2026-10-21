using ArronInsurance.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers;

[ApiController]
[Route("api/common")]
public class CommonLookupController : ControllerBase
{
    private readonly ICommonLookupService _commonLookupService;

    public CommonLookupController(ICommonLookupService commonLookupService)
    {
        _commonLookupService = commonLookupService;
    }

    [HttpGet("entities/{listedEntityId:int}/companies")]
    public async Task<IActionResult> GetCompanies(
        [FromRoute] int listedEntityId,
        CancellationToken cancellationToken)
    {
        if (listedEntityId <= 0)
            return BadRequest(new
            {
                success = false,
                message = "Invalid entity ID."
            });

        var companies = await _commonLookupService.GetCompaniesAsync(listedEntityId, cancellationToken);
        return Ok(companies);
    }

    [HttpGet("insurance-companies")]
    public async Task<IActionResult> GetInsuranceCompanies(CancellationToken cancellationToken)
    {
        var companies = await _commonLookupService.GetInsuranceCompaniesAsync(cancellationToken);
        return Ok(companies);
    }
}
