using IAR.MVC10.Services.CAR;
using IAR.MVC10.Models.CAR;
using IAR.MVC10.Services.Engineering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IAR.MVC10.Controllers;

[Route("[controller]")]
[Authorize]
public sealed class CARAboveRiskController : Controller
{
    private readonly ICARAboveRiskService _service;
    private readonly ILogger<CARAboveRiskController> _logger;

    public CARAboveRiskController(ICARAboveRiskService service, ILogger<CARAboveRiskController> logger)
    {
        _service = service;
        _logger = logger;
    }

    // ── Entry point ───────────────────────────────────────────────────────────
    [HttpGet(""), HttpGet("Index")]
    public IActionResult Index(long quoteId = 0, long quotationId = 0, int productId = 0)
        => Redirect($"/CAR/car-calc.html?Info={productId}&quoteId={quoteId}&quotationId={quotationId}");

    // ── Form lookups ──────────────────────────────────────────────────────────
    // NOTE: Entities and Insurance Companies are intentionally NOT returned here.
    // The JS calls the shared common API endpoints directly (same as SAT):
    //   Entities          → /api/master/entity/listed-entities
    //   Company Codes     → /api/common/entities/{entityId}/companies
    //   Insurance Companies → /api/common/insurance-companies
    // FormLookups only returns CAR-specific masters: addons, clauses,
    // deductibles, special conditions, exclusions, and states.
    [HttpGet("FormLookups")]
    public async Task<IActionResult> FormLookups(CancellationToken ct = default)
    {
        try
        {
            var model = await _service.LoadFormLookupsAsync(ct);
            return Ok(new
            {
                addons = model.Addons,
                clauses = model.Clauses,
                deductibles = model.Deductibles,
                specialConditions = model.SpecialConditions,
                exclusions = model.Exclusions,
                states = model.States.Select(x => new { id = x.Value, name = x.Text })
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "CAR FormLookups failed. TraceId:{TraceId}", HttpContext.TraceIdentifier);
            return Problem(title: "Unable to load CAR form lookups.", statusCode: 500);
        }
    }

    [HttpGet("States")]
    public async Task<IActionResult> States(CancellationToken ct = default)
    {
        try
        {
            return Ok((await _service.GetStatesAsync(ct)).Select(x => new { id = x.Value, name = x.Text }));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "CAR States failed. TraceId:{TraceId}", HttpContext.TraceIdentifier);
            return Problem(title: "Unable to load states.", statusCode: 500);
        }
    }

    // ── Cascading dropdowns ───────────────────────────────────────────────────
    [HttpGet("CompanyCodes")]
    public async Task<IActionResult> CompanyCodes(int entityId, CancellationToken ct = default)
    {
        try { return Ok(await _service.GetCompanyCodesAsync(entityId, ct)); }
        catch (Exception ex)
        {
            _logger.LogError(ex, "CAR CompanyCodes failed. EntityId:{EntityId} TraceId:{TraceId}", entityId, HttpContext.TraceIdentifier);
            return Ok(Array.Empty<object>()); // return empty, not 500 – JS handles gracefully
        }
    }

    [HttpGet("Districts")]
    public async Task<IActionResult> Districts(int stateId, CancellationToken ct = default)
    {
        // FIX: was a one-liner with no error handling – any SP failure returned HTTP 500
        // which the JS surfaced as "Could not load districts: Unable to load districts."
        // Now returns an empty array on failure so the dropdown stays blank (not broken).
        try { return Ok(await _service.GetDistrictsAsync(stateId, ct)); }
        catch (Exception ex)
        {
            _logger.LogError(ex, "CAR Districts failed. StateId:{StateId} TraceId:{TraceId}", stateId, HttpContext.TraceIdentifier);
            return Ok(Array.Empty<object>());
        }
    }

    /// <summary>
    /// Header categories for the two-level risk description picker (DDLHeader).
    /// These are the static items that were hardcoded in the legacy ASPX markup –
    /// no database call is made.
    /// </summary>
    [HttpGet("DescriptionHeaders")]
    public async Task<IActionResult> DescriptionHeaders(CancellationToken ct = default)
        => Ok(await _service.GetDescriptionHeadersAsync(ct));
    // Note: returns immediately from an in-memory list; async kept for interface consistency.

    /// <summary>Descriptions within a chosen header (DDLDescription)</summary>
    [HttpGet("Descriptions")]
    public async Task<IActionResult> Descriptions(long headerId, CancellationToken ct = default)
        => Ok(await _service.GetDescriptionsByHeaderAsync(headerId, ct));

    /// <summary>
    /// Returns EQ zone/rate + CAR risk rates for occupancy + state/district.
    /// Called every time the user picks a description text or district.
    /// </summary>
    [HttpGet("LocationRates")]
    public async Task<IActionResult> LocationRates(
        string? occupancy, int stateId, int districtId,
        string? inceptionDate, int policyMonths = 12,
        CancellationToken ct = default)
        => Ok(await _service.GetLocationRatesAsync(
            occupancy ?? string.Empty, stateId, districtId, inceptionDate, policyMonths, ct));

    // ── Load saved quotation ──────────────────────────────────────────────────
    [HttpGet("Quotation")]
    public async Task<IActionResult> Quotation(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
        => Ok(await _service.LoadAsync(quoteId, quotationId, productId, ct));

    // ── Per-location calculation  (called by JS SaveLocation) ────────────────
    [HttpPost("SaveLocation")]
    public IActionResult SaveLocation([FromBody] CARLocationRequest request)
        => Ok(_service.CalculateLocation(request.Location, /* policyPeriod injected via header */ 12));

    // We allow the JS to post the period alongside the location
    [HttpPost("CalculateLocation")]
    public IActionResult CalculateLocation([FromBody] CARLocationCalculateRequest req)
        => Ok(_service.CalculateLocation(req.Location, req.PolicyPeriod));

    // ── Persist ───────────────────────────────────────────────────────────────
    [HttpPost("Save")]
    public async Task<IActionResult> Save([FromBody] CARAboveRiskViewModel model, CancellationToken ct = default)
        => Ok(await _service.SaveAsync(model, GetLoginId(), GetLocationId(), ct));

    [HttpPost("Update")]
    public async Task<IActionResult> Update([FromBody] CARAboveRiskViewModel model, CancellationToken ct = default)
        => Ok(await _service.UpdateAsync(model, GetLoginId(), GetLocationId(), ct));

    // ── Generate Slip ─────────────────────────────────────────────────────────
    [HttpGet("GenerateSlip")]
    public IActionResult GenerateSlip(long quoteId, long quotationId, int productId)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest("Please save the quotation first before generating the slip.");
        return RedirectToAction("Index", "CARAboveGenerateSlip", new { quoteId, quotationId, productId });
    }

    // ── Auth helpers ──────────────────────────────────────────────────────────
    private int GetLoginId()
    {
        var id = HttpContext.Session.GetInt32("loginId") ?? HttpContext.Session.GetInt32("LoginId") ?? 0;
        if (id <= 0) int.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out id);
        return id;
    }
    private int GetLocationId()
    {
        var id = HttpContext.Session.GetInt32("LocationID") ?? 0;
        if (id <= 0) int.TryParse(Request.Headers["X-Location-Id"].FirstOrDefault(), out id);
        return id;
    }
}

/// <summary>Payload for /CalculateLocation</summary>
public sealed class CARLocationCalculateRequest
{
    public CARLocationViewModel Location { get; set; } = new();
    public int PolicyPeriod { get; set; } = 12;
}