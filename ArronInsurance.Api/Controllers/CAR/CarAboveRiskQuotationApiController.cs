using IAR.MVC10.Models.CAR;
using IAR.MVC10.Services.CAR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers;

/// <summary>
/// JSON API consumed by /CAR/car-above-quotation.html.
/// Mirrors EngineeringAboveRiskQuotationApiController exactly, but uses CAR
/// stored procedures and the CarAboveRiskQuotationListViewModel.
/// </summary>
[ApiController]
[Route("CarAboveRiskQuotation")]
[Authorize]
public sealed class CarAboveRiskQuotationApiController : ControllerBase
{
    private readonly ICarAboveRiskQuotationService _service;

    public CarAboveRiskQuotationApiController(ICarAboveRiskQuotationService service)
        => _service = service;

    // ── GET /CarAboveRiskQuotation/ApiList ────────────────────────────────────

    /// <summary>Default grid load: every CAR Above quotation visible to the logged-in user.</summary>
    [HttpGet("ApiList")]
    public async Task<IActionResult> ApiList([FromQuery] int page = 1, CancellationToken ct = default)
    {
        if (!TryGetIdentity(out var loginId, out var loginType))
            return Unauthorized(new { message = "Login session not found. Please log in again." });

        try
        {
            // loginType == 6 → Marketing user → status = false (same logic as legacy ASPX).
            var rows = await _service.GetAllAsync(loginId, loginType, loginType != 6, ct);
            return Ok(CarAboveRiskQuotationPagedDto.From(rows, page));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return StatusCode(499, new { message = "The quotation request was cancelled." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to load CAR (Above) quotations. " + ex.Message });
        }
    }

    // ── GET /CarAboveRiskQuotation/ApiDiagnose ────────────────────────────────

    /// <summary>
    /// Troubleshooting endpoint: shows which login headers the page is using
    /// and how many rows the list SP returns for it.
    /// </summary>
    [HttpGet("ApiDiagnose")]
    public async Task<IActionResult> ApiDiagnose(CancellationToken ct = default)
    {
        var hasLogin = TryGetIdentity(out var loginId, out var loginType);
        if (!hasLogin)
            return Ok(new { hasLogin, message = "No X-Login-Id header. Log in again in this browser tab." });

        var rows = await _service.GetAllAsync(loginId, loginType, loginType != 6, ct);
        return Ok(new
        {
            hasLogin,
            loginId,
            loginType,
            status = loginType != 6,
            rowCount = rows.Count,
            firstRow = rows.FirstOrDefault()
        });
    }

    // ── POST /CarAboveRiskQuotation/ApiSearch ─────────────────────────────────

    /// <summary>
    /// Month / Name / Generate Date / Combined search.
    /// Accepts the same JSON shape as the EAR search endpoint so the JS client
    /// can reuse the same request builder.
    /// </summary>
    [HttpPost("ApiSearch")]
    public async Task<IActionResult> ApiSearch(
        [FromBody] CarAboveRiskQuotationListViewModel model,
        CancellationToken ct = default)
    {
        if (model == null)
            return BadRequest(new { message = "Search payload is required." });

        if (!TryGetIdentity(out var loginId, out var loginType))
            return Unauthorized(new { message = "Login session not found. Please log in again." });

        try
        {
            var result = await _service.SearchAsync(model, loginId, loginType, loginType != 6, ct);
            if (!result.Success)
                return BadRequest(new { message = result.Error });

            return Ok(CarAboveRiskQuotationPagedDto.From(result.Rows, model.Page));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return StatusCode(499, new { message = "The search request was cancelled." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to search CAR (Above) quotations. " + ex.Message });
        }
    }

    // ── GET /CarAboveRiskQuotation/Latest/{quoteId} ───────────────────────────

    /// <summary>
    /// Returns the latest saved QuotationID for a given QuoteID.
    /// Used by Edit and Generate Slip to navigate to the correct revision.
    /// </summary>
    [HttpGet("Latest/{quoteId:long}")]
    public async Task<IActionResult> Latest(long quoteId, CancellationToken ct = default)
    {
        if (quoteId <= 0)
            return BadRequest(new { message = "A valid quoteId is required." });

        TryGetIdentity(out _, out var loginType);

        try
        {
            var latest = await _service.GetLatestQuotationIdAsync(quoteId, loginType != 6, ct);
            return latest.HasValue
                ? Ok(new { quotationId = latest.Value })
                : NotFound(new { message = $"No saved quotation details found for QuoteId {quoteId}. Please open it in Premium Calculation and save the quotation first." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to open the quotation. " + ex.Message });
        }
    }

    // ── DELETE /CarAboveRiskQuotation/Delete/{quoteId} ───────────────────────

    [HttpDelete("Delete/{quoteId:long}")]
    public async Task<IActionResult> Delete(long quoteId, CancellationToken ct = default)
    {
        if (quoteId <= 0)
            return BadRequest(new { message = "A valid quoteId is required." });

        try
        {
            await _service.DeleteQuotationAsync(quoteId, ct);
            return Ok(new { success = true });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to delete the quotation. " + ex.Message });
        }
    }

    // ── Identity helper ───────────────────────────────────────────────────────

    /// <summary>
    /// Reads loginId and loginType from the ASP.NET session (set during OTP login)
    /// or from the X-Login-Id / X-Login-Type request headers (sent by the static HTML
    /// page, matching the pattern used by CGL / IAR / EAR pages).
    /// Returns false — and 401 should be returned to the caller — when loginId is missing.
    /// </summary>
    private bool TryGetIdentity(out long loginId, out int loginType)
    {
        loginId = HttpContext.Session.GetInt32("LoginId")
                  ?? HttpContext.Session.GetInt32("loginId")
                  ?? 0;
        if (loginId <= 0)
            long.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out loginId);

        loginType = HttpContext.Session.GetInt32("loginType") ?? 0;
        if (loginType <= 0)
            int.TryParse(Request.Headers["X-Login-Type"].FirstOrDefault(), out loginType);
        if (loginType <= 0)
            loginType = 1; // default: non-marketing

        return loginId > 0;
    }
}