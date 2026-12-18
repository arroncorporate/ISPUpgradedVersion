// Controllers/Boiler/BoilerQuotationController.cs
//
// Replaces Boiler/View_Boiler_Risk_Calc.aspx — same layout as CpmQuotationController:
//   • Page-entry redirects  (Index, Edit, Print, Slip)
//   • JSON API              (ApiList, ApiSearch, ApiDetail, Latest, DeleteHeader, DeleteDetail)
//
// Route prefix: "BoilerQuotation"
using ArronInsurance.Api.DTOs.Boiler;
using ArronInsurance.Api.Services.Boiler;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers.Boiler;

[Route("BoilerQuotation")]
[Authorize]
public sealed class BoilerQuotationController : Controller
{
    /// <summary>Old links use View_Boiler_Risk_Calc.aspx?Info=12.</summary>
    private const int DefaultProductId = 12;

    private readonly IBoilerQuotationService _service;

    public BoilerQuotationController(IBoilerQuotationService service) => _service = service;

    // =========================================================================
    // PAGE-ENTRY REDIRECTS
    // =========================================================================

    [HttpGet("")]
    [HttpGet("Index")]
    public IActionResult Index(int? info = DefaultProductId)
        => Redirect($"/Boiler/boiler-quotation.html?Info={info.GetValueOrDefault(DefaultProductId)}");

    [HttpGet("Edit/{quoteId:long}")]
    public async Task<IActionResult> Edit(long quoteId, int? productId, CancellationToken ct = default)
    {
        if (quoteId <= 0) return BadRequest("Invalid quotation.");
        int pid = productId.GetValueOrDefault(DefaultProductId);
        var quotationId = await _service.GetLatestQuotationIdAsync(quoteId, ResolveStatus(), ct);
        if (!quotationId.HasValue)
            return Redirect($"/Boiler/boiler-quotation.html?Info={pid}&error=" +
                Uri.EscapeDataString("This quotation has no saved details yet – open it in Premium Calculation and save first."));
        return Redirect($"/Boiler/boiler-premium-calc.html?Info={pid}&quoteId={quoteId}&quotationId={quotationId.Value}");
    }

    /// <summary>Old Print_Boiler_Risk_Calc_Master.aspx?Info=..&amp;QuotationID=..&amp;QuoteId=.. → Generate Slip page.</summary>
    [HttpGet("Print/{quotationId:long}")]
    public IActionResult Print(long quotationId, long quoteId, int? productId)
    {
        if (quotationId <= 0 || quoteId <= 0) return BadRequest("Valid quotationId and quoteId are required.");
        int pid = productId.GetValueOrDefault(DefaultProductId);
        return Redirect($"/Boiler/boiler-generate-slip.html?Info={pid}&quoteId={quoteId}&quotationId={quotationId}");
    }

    [HttpGet("Slip/{quoteId:long}")]
    public async Task<IActionResult> Slip(long quoteId, int? productId, CancellationToken ct = default)
    {
        if (quoteId <= 0) return BadRequest("Please save the quotation first before generating the slip.");
        int pid = productId.GetValueOrDefault(DefaultProductId);
        var quotationId = await _service.GetLatestQuotationIdAsync(quoteId, ResolveStatus(), ct);
        if (!quotationId.HasValue)
            return BadRequest("Quotation has no saved details yet – open it in Premium Calculation and save first.");
        return Redirect($"/Boiler/boiler-generate-slip.html?Info={pid}&quoteId={quoteId}&quotationId={quotationId.Value}");
    }

    // =========================================================================
    // JSON API
    // =========================================================================

    [HttpGet("ApiList")]
    public async Task<IActionResult> ApiList([FromQuery] int page = 1, CancellationToken ct = default)
    {
        if (!TryGetIdentity(out var loginId, out var loginType))
            return Unauthorized(new { message = "Login session not found. Please log in again." });
        try
        {
            var paged = await _service.GetAllAsync(loginId, loginType, loginType != 6, page, ct);
            Response.Headers.CacheControl = "private, max-age=30, stale-while-revalidate=60";
            return Ok(paged);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return StatusCode(499, new { message = "The request was cancelled." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to load Boiler quotations. " + ex.Message });
        }
    }

    [HttpPost("ApiSearch")]
    public async Task<IActionResult> ApiSearch([FromBody] BoilerQuotationSearchRequestDto model, CancellationToken ct = default)
    {
        if (model is null) return BadRequest(new { message = "Search payload is required." });
        if (!TryGetIdentity(out var loginId, out var loginType))
            return Unauthorized(new { message = "Login session not found. Please log in again." });
        try
        {
            var result = await _service.SearchAsync(model, loginId, loginType, loginType != 6, ct);
            if (!result.Success) return BadRequest(new { message = result.Error });
            Response.Headers.CacheControl = "no-store";
            return Ok(result.Paged);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return StatusCode(499, new { message = "The search request was cancelled." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to search Boiler quotations. " + ex.Message });
        }
    }

    [HttpGet("ApiDetail/{quoteId:long}")]
    public async Task<IActionResult> ApiDetail(long quoteId, CancellationToken ct = default)
    {
        if (quoteId <= 0) return BadRequest(new { message = "A valid quoteId is required." });
        try
        {
            Response.Headers.CacheControl = "no-store";
            return Ok(await _service.GetDetailByQuoteIdAsync(quoteId, ResolveStatus(), ct));
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to load quotation details. " + ex.Message });
        }
    }

    [HttpGet("Latest/{quoteId:long}")]
    public async Task<IActionResult> Latest(long quoteId, CancellationToken ct = default)
    {
        if (quoteId <= 0) return BadRequest(new { message = "A valid quoteId is required." });
        try
        {
            var latest = await _service.GetLatestQuotationIdAsync(quoteId, ResolveStatus(), ct);
            return latest.HasValue
                ? Ok(new { quotationId = latest.Value })
                : NotFound(new { message = "This quotation has no saved details yet. Open Premium Calculation and save first." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to open the quotation. " + ex.Message });
        }
    }

    [HttpDelete("DeleteHeader/{quoteId:long}")]
    public async Task<IActionResult> DeleteHeader(long quoteId, CancellationToken ct = default)
    {
        if (quoteId <= 0) return BadRequest(new { message = "A valid quoteId is required." });
        try
        {
            await _service.DeleteHeaderAsync(quoteId, ct);
            return Ok(new { success = true, message = "Information successfully deleted." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to delete the quotation. " + ex.Message });
        }
    }

    [HttpDelete("DeleteDetail/{quotationId:long}/{quoteId:long}")]
    public async Task<IActionResult> DeleteDetail(long quotationId, long quoteId, CancellationToken ct = default)
    {
        if (quotationId <= 0 || quoteId <= 0)
            return BadRequest(new { message = "Valid quotationId and quoteId are required." });
        try
        {
            await _service.DeleteDetailAsync(quotationId, quoteId, ResolveStatus(), ct);
            return Ok(new { success = true, message = "Information successfully deleted." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to delete the quotation detail. " + ex.Message });
        }
    }

    // =========================================================================
    // Helpers (same as CpmQuotationController)
    // =========================================================================

    private bool TryGetIdentity(out long loginId, out int loginType)
    {
        loginId = HttpContext.Session.GetInt32("LoginId") ?? HttpContext.Session.GetInt32("loginId") ?? 0;
        if (loginId <= 0)
            long.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out loginId);

        loginType = HttpContext.Session.GetInt32("loginType") ?? 0;
        if (loginType <= 0)
            int.TryParse(Request.Headers["X-Login-Type"].FirstOrDefault(), out loginType);
        if (loginType <= 0) loginType = 1;

        return loginId > 0;
    }

    /// <summary>Old page: marketing users (loginType 6) see Status = false, everyone else Status = true.</summary>
    private bool ResolveStatus()
    {
        TryGetIdentity(out _, out var loginType);
        return loginType != 6;
    }
}
