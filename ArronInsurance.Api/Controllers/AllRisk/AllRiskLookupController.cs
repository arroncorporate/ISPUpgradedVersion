using ArronInsurance.Api.DTOs.AllRisk;
using ArronInsurance.Api.Services.AllRisk;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers.AllRisk;

[ApiController]
[Route("api/all-risk/lookups")]
public sealed class AllRiskLookupController : ControllerBase
{
    private readonly IAllRiskLookupService _allRiskLookupService;

    public AllRiskLookupController(IAllRiskLookupService allRiskLookupService)
    {
        _allRiskLookupService = allRiskLookupService;
    }

    [HttpGet("products")]
    [ProducesResponseType<IReadOnlyList<AllRiskProductLookupDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AllRiskProductLookupDto>>> GetProducts(
        CancellationToken cancellationToken)
    {
        var products = await _allRiskLookupService.GetProductsAsync(cancellationToken);
        return Ok(products);
    }
}
