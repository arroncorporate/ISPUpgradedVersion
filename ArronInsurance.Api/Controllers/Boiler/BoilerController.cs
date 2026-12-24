using ArronInsurance.Api.DTOs.Boiler;
using ArronInsurance.Api.Services.Boiler;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers.Boiler;

/// <summary>
/// Boiler &amp; Pressure Plant API — replaces Boiler/Boiler_Risk_Calc_Master.aspx.
/// Same conventions as MbdController / CpmController (X-Login-Id / X-Location-Id / X-Login-Type headers,
/// JSON results). Client lookups (entities, company codes, insurance companies) come from the shared
/// /api/master and /api/common endpoints, exactly as on the CPM page.
/// </summary>
[ApiController]
[Route("api/boiler")]
[Authorize]
public sealed class BoilerController : ControllerBase
{
    private readonly IBoilerService _svc;

    public BoilerController(IBoilerService svc) => _svc = svc;

    // ── Session helpers (same as MbdController) ──────────────────────────

    private long? LoginId =>
        Request.Headers.TryGetValue("X-Login-Id", out var v) && long.TryParse(v.FirstOrDefault(), out long id)
            ? id : null;

    private int LocationId
    {
        get
        {
            if (HttpContext.Session.GetString("LocationID") is string s && int.TryParse(s, out int id) && id > 0)
                return id;
            if (Request.Headers.TryGetValue("X-Location-Id", out var v) && int.TryParse(v.FirstOrDefault(), out int hid) && hid > 0)
                return hid;
            return 0;
        }
    }

    /// <summary>Session loginType, else the X-Login-Type header (6 = marketing user).</summary>
    private int LoginType
    {
        get
        {
            var t = HttpContext.Session.GetInt32("loginType") ?? 0;
            if (t <= 0 && Request.Headers.TryGetValue("X-Login-Type", out var v)) int.TryParse(v.FirstOrDefault(), out t);
            return t <= 0 ? 1 : t;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // LOOKUPS
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>Active descriptions from Boiler_Risk_Desc_Master (auto-complete list with rates).</summary>
    [HttpGet("lookups/descriptions")]
    public async Task<IActionResult> GetDescriptions() => Ok(await _svc.GetDescriptionsAsync());

    /// <summary>Basic / stipulated rate for one description — old TxtDescription_TextChanged.</summary>
    [HttpGet("lookups/description-rates")]
    public async Task<IActionResult> GetDescriptionRates([FromQuery] string? description)
    {
        var d = await _svc.GetDescriptionRatesAsync(description ?? "");
        return d is null
            ? NotFound(new { message = "Description not found in the Boiler description master." })
            : Ok(d);
    }

    /// <summary>Active add-ons — SP_Get_Boiler_Risk_Desc_Addon_Master.</summary>
    [HttpGet("lookups/addons")]
    public async Task<IActionResult> GetAddons() => Ok(await _svc.GetAddonsAsync());

    /// <summary>GST % applicable on the inception date (ServiceTax_master).</summary>
    [HttpGet("lookups/service-tax")]
    public async Task<IActionResult> GetServiceTax([FromQuery] string? inceptionDate)
    {
        var date = DateTime.TryParse(inceptionDate, out var d) ? d : DateTime.Today;
        return Ok(await _svc.GetServiceTaxAsync(date));
    }

    // ══════════════════════════════════════════════════════════════════════
    // PREMIUM PREVIEW + DUPLICATE CHECK
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>Runs the old page's calculation on the server (rows come back with rates and premiums).</summary>
    [HttpPost("calculate")]
    public async Task<IActionResult> Calculate([FromBody] BoilerCalculateRequest req)
    {
        req.Categories ??= [];
        req.Addons ??= [];
        var totals = await _svc.CalculateAsync(req.Categories, req.Addons, req.DiscountPercent, req.ServiceTaxRate);
        return Ok(new { totals, categories = req.Categories, addons = req.Addons });
    }

    /// <summary>Old CheckDuplication(): same client / insurer / previous policy, inception ± 30 days.</summary>
    [HttpPost("check-duplicate")]
    public async Task<IActionResult> CheckDuplicate([FromBody] BoilerDuplicateCheckRequest req)
        => Ok(await _svc.CheckDuplicationAsync(req));

    // ══════════════════════════════════════════════════════════════════════
    // QUOTES (read)
    // ══════════════════════════════════════════════════════════════════════

    [HttpGet("quotes/{quotationId:long}")]
    public async Task<IActionResult> GetQuotation(long quotationId)
    {
        var dto = await _svc.GetQuotationAsync(quotationId);
        return dto is null ? NotFound(new { message = "Quotation not found." }) : Ok(dto);
    }

    // ══════════════════════════════════════════════════════════════════════
    // SAVE / UPDATE
    // ══════════════════════════════════════════════════════════════════════

    [HttpPost("quotation")]
    public async Task<IActionResult> Save([FromBody] SaveBoilerQuotationRequest req)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        if (LoginId is null) return Unauthorized(new { message = "Login ID header missing." });

        var result = await _svc.SaveQuotationAsync(req, LocationId, LoginId.Value, LoginType);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPut("quotation")]
    public async Task<IActionResult> Update([FromBody] SaveBoilerQuotationRequest req)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        if (req.QuotationId <= 0)
            return BadRequest(new { success = false, message = "A valid QuotationId is required to update." });
        if (LoginId is null) return Unauthorized(new { message = "Login ID header missing." });

        var result = await _svc.UpdateQuotationAsync(req, LoginId.Value, LoginType);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("quotation/{quotationId:long}/mark-slip-generated")]
    public async Task<IActionResult> MarkSlipGenerated(long quotationId)
    {
        if (quotationId <= 0)
            return BadRequest(new { success = false, message = "Invalid quotation ID." });
        await _svc.MarkSlipGeneratedAsync(quotationId);
        return Ok(new { success = true, message = "Generate Slip recorded." });
    }
}
