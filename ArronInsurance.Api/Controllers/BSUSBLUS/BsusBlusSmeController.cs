using IAR.MVC10.Models.BSUSBLUS;
using IAR.MVC10.Services.BSUSBLUS;
using Microsoft.AspNetCore.Mvc;

namespace IAR.MVC10.Controllers.BSUSBLUS;

/// <summary>
/// SME lookups for the BSUS / BLUS premium page. Everything here is driven by the legacy
/// Fire_SME_PremiumCalc.aspx / .aspx.cs page (same stored procedures, same rules) and is shared by BSUS (ProductId 65)
/// and BLUS (ProductId 64). The existing <see cref="BsusBlusController"/> routes are not changed.
/// </summary>
[ApiController]
[Route("api/bsus-blus/sme")]
public sealed class BsusBlusSmeController : ControllerBase
{
    private readonly IBsusBlusService _service;

    public BsusBlusSmeController(IBsusBlusService service) => _service = service;

    /// <summary>
    /// One call for everything the page needs on load:
    ///  - Categories            : sp_get_Fire_Department_Product_List  (legacy ddlFireProduct)
    ///  - Standard Coverages    : sp_getAll_BSUS_Addon_Master, bsus_IsOptional = 0 (always ticked, no value box)
    ///  - Additional Coverages  : sp_getAll_BSUS_Addon_Master, bsus_IsOptional = 1 (tick + value box)
    ///  - Standard Clauses      : sp_getAll_fire_Clauses_master, fire_AddonId = 0 (GridStandard)
    ///  - Add-on Clauses        : sp_getAll_fire_Clauses_master, fire_AddonId &lt;&gt; 0 (attached automatically when the add-on is ticked)
    /// </summary>
    [HttpGet("lookups")]
    public async Task<IActionResult> Lookups(CancellationToken ct) => Ok(await _service.GetSmeLookupsAsync(ct));

    /// <summary>Occupancy list for a category (legacy FillOccupancy). categoryId = 0 gives the default IAR / BSUS list.</summary>
    [HttpGet("occupancies")]
    public async Task<IActionResult> Occupancies(long categoryId = 0, CancellationToken ct = default)
        => Ok(await _service.GetOccupanciesAsync(categoryId, ct));

    /// <summary>Basic fire rate (and STFI rate where the category has its own) for category + occupancy (legacy getBasicRate).</summary>
    [HttpGet("rate")]
    public async Task<IActionResult> Rate(long categoryId, long occupancyId, string? storageType = null, CancellationToken ct = default)
    {
        if (occupancyId <= 0) return BadRequest(new { message = "Select an occupancy." });
        try
        {
            var rate = await _service.GetRateAsync(categoryId, occupancyId, storageType, ct);
            return Ok(new { found = rate.Found, rate = rate.Rate, stfiRate = rate.StfiRate, riskCode = rate.RiskCode, rateCode = rate.RateCode });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
