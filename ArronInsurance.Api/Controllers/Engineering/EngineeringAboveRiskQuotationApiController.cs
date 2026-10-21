using IAR.MVC10.Models.Engineering;
using IAR.MVC10.Services.Engineering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers;

[ApiController]
[Route("EngineeringAboveRiskQuotation")]
[Authorize]
public sealed class EngineeringAboveRiskQuotationApiController : ControllerBase
{
    private readonly IEngineeringAboveRiskQuotationService _service;

    public EngineeringAboveRiskQuotationApiController(IEngineeringAboveRiskQuotationService service)
        => _service = service;

    // Default grid load: every quotation for the logged-in user (LocationID = 0 => All Location).
    [HttpGet("ApiList")]
    public async Task<IActionResult> ApiList(CancellationToken ct = default)
    {
        if (!TryGetIdentity(out var loginId, out var loginType))
            return Unauthorized(new { message = "Login session not found. Please log in again." });

        try
        {
            var rows = await _service.GetAllAsync(loginId, loginType, loginType != 6, ct);
            return Ok(rows);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return StatusCode(499, new { message = "The quotation request was cancelled." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to load Engineering (Above) quotations. " + ex.Message });
        }
    }

    // Troubleshooting: GET /EngineeringAboveRiskQuotation/ApiDiagnose shows which login the page
    // is really using and how many rows the list stored procedure returns for it.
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

    // Month / Name / Generate Date / Combined search - handled by the service layer.
    [HttpPost("ApiSearch")]
    public async Task<IActionResult> ApiSearch([FromBody] EngineeringAboveRiskQuotationListViewModel model, CancellationToken ct = default)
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

            return Ok(result.Rows);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return StatusCode(499, new { message = "The search request was cancelled." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to search Engineering (Above) quotations. " + ex.Message });
        }
    }

    // Latest saved quotation id of a quote - used by Edit and Generate Slip.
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
                : NotFound(new { message = "This quotation has no saved details yet. Open Premium Calculation and save first." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to open the quotation. " + ex.Message });
        }
    }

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

    // Identity comes from the same headers the CGL / IAR pages send (X-Login-Id, X-Login-Type).
    // No silent default user: a missing login returns 401 instead of an empty grid.
    private bool TryGetIdentity(out long loginId, out int loginType)
    {
        loginId = HttpContext.Session.GetInt32("LoginId") ?? HttpContext.Session.GetInt32("loginId") ?? 0;
        if (loginId <= 0)
            long.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out loginId);

        loginType = HttpContext.Session.GetInt32("loginType") ?? 0;
        if (loginType <= 0)
            int.TryParse(Request.Headers["X-Login-Type"].FirstOrDefault(), out loginType);
        if (loginType <= 0)
            loginType = 1;

        return loginId > 0;
    }
}
