// Controllers/CpmQuotationController.cs
//
// Single combined controller:
//   • Page-entry redirects  (Index, Edit, Print, Comparison, Slip)
//   • REST / JSON API       (ApiList, ApiSearch, ApiDetail, Latest, DeleteHeader, DeleteDetail, ApiDiagnose)
//
// Route prefix: "CpmQuotation"

using IAR.MVC10.DTOs.CPM;
using IAR.MVC10.Services.CPM;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers;

[Route("CpmQuotation")]
[Authorize]
public sealed class CpmQuotationController : Controller
{
    private readonly ICpmQuotationService _service;
    private const int DefaultProductId = 9;

    public CpmQuotationController(ICpmQuotationService service)
        => _service = service;

    // =========================================================================
    // PAGE-ENTRY REDIRECTS
    // =========================================================================

    [HttpGet("")]
    [HttpGet("Index")]
    public IActionResult Index(int? info = DefaultProductId)
        => Redirect($"/CPM/cpm-quotation.html?Info={info.GetValueOrDefault(DefaultProductId)}");

    [HttpGet("Edit/{quoteId:long}")]
    public async Task<IActionResult> Edit(
        long quoteId, int? productId, bool status = true, CancellationToken ct = default)
    {
        if (quoteId <= 0) return BadRequest("Invalid quotation.");
        int pid = productId.GetValueOrDefault(DefaultProductId);
        var quotationId = await _service.GetLatestQuotationIdAsync(quoteId, ResolveStatus(status), ct);
        if (!quotationId.HasValue)
            return Redirect($"/CPM/cpm-quotation.html?Info={pid}&error=" +
                Uri.EscapeDataString("This quotation has no saved details yet – open it in Premium Calculation and save first."));
        return Redirect($"/CPM/cpm-premium-calc.html?Info={pid}&quoteId={quoteId}&quotationId={quotationId.Value}&productId={pid}");
    }

    [HttpGet("Print/{quotationId:long}")]
    public IActionResult Print(long quotationId, long quoteId, int? productId)
    {
        if (quotationId <= 0 || quoteId <= 0) return BadRequest("Valid quotationId and quoteId are required.");
        int pid = productId.GetValueOrDefault(DefaultProductId);
        return Redirect($"/CPM/cpm-print-policy.html?Info={pid}&quotationId={quotationId}&quoteid={quoteId}");
    }

    [HttpGet("Comparison/{quoteId:long}")]
    public IActionResult Comparison(long quoteId, int? productId)
    {
        if (quoteId <= 0) return BadRequest("Valid quoteId is required.");
        int pid = productId.GetValueOrDefault(DefaultProductId);
        return Redirect($"/CPM/cpm-comparison.html?Info={pid}&quoteid={quoteId}");
    }

    [HttpGet("Slip/{quoteId:long}")]
    public async Task<IActionResult> Slip(
        long quoteId, int? productId, bool status = true, CancellationToken ct = default)
    {
        if (quoteId <= 0) return BadRequest("Please save the quotation first before generating the slip.");
        int pid = productId.GetValueOrDefault(DefaultProductId);
        var quotationId = await _service.GetLatestQuotationIdAsync(quoteId, ResolveStatus(status), ct);
        if (!quotationId.HasValue)
            return BadRequest("Quotation has no saved details yet – open it in Premium Calculation and save first.");
        return Redirect($"/CPM/cpm-generate-slip.html?quoteId={quoteId}&quotationId={quotationId.Value}&productId={pid}");
    }

    // =========================================================================
    // JSON / REST API
    // =========================================================================

    /// <summary>
    /// GET /CpmQuotation/ApiList?page=1
    /// Default grid load – paginated header rows for the logged-in user.
    /// No location filter (removed per requirements).
    /// Response is cached for 30 s client-side via Cache-Control to avoid
    /// repeated identical fetches while still reflecting fresh data on page
    /// changes and after mutations.
    /// </summary>
    [HttpGet("ApiList")]
    public async Task<IActionResult> ApiList(
        [FromQuery] int page = 1,
        CancellationToken ct = default)
    {
        if (!TryGetIdentity(out var loginId, out var loginType))
            return Unauthorized(new { message = "Login session not found. Please log in again." });

        try
        {
            bool status = loginType != 6;
            var paged = await _service.GetAllAsync(loginId, loginType, status, page, ct);

            // Short cache: stale-while-revalidate keeps the page snappy without
            // ever showing data more than 30 s old.
            Response.Headers.CacheControl = "private, max-age=30, stale-while-revalidate=60";
            return Ok(paged);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return StatusCode(499, new { message = "The request was cancelled." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to load CPM quotations. " + ex.Message });
        }
    }

    /// <summary>
    /// POST /CpmQuotation/ApiSearch
    /// Month / Name / Date / Combined search with pagination.
    /// Search results are not cached (mutations or new data must always show).
    /// </summary>
    [HttpPost("ApiSearch")]
    public async Task<IActionResult> ApiSearch(
        [FromBody] CpmQuotationSearchRequestDto model,
        CancellationToken ct = default)
    {
        if (model is null)
            return BadRequest(new { message = "Search payload is required." });

        if (!TryGetIdentity(out var loginId, out var loginType))
            return Unauthorized(new { message = "Login session not found. Please log in again." });

        try
        {
            bool status = loginType != 6;
            var result = await _service.SearchAsync(model, loginId, loginType, status, ct);
            if (!result.Success)
                return BadRequest(new { message = result.Error });

            Response.Headers.CacheControl = "no-store";
            return Ok(result.Paged);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return StatusCode(499, new { message = "The search request was cancelled." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to search CPM quotations. " + ex.Message });
        }
    }

    /// <summary>
    /// GET /CpmQuotation/ApiDetail/{quoteId}
    /// Sub-detail rows for the inner drill-down panel.
    /// </summary>
    [HttpGet("ApiDetail/{quoteId:long}")]
    public async Task<IActionResult> ApiDetail(long quoteId, CancellationToken ct = default)
    {
        if (quoteId <= 0) return BadRequest(new { message = "A valid quoteId is required." });

        TryGetIdentity(out _, out var loginType);
        bool status = loginType != 6;

        try
        {
            var rows = await _service.GetDetailByQuoteIdAsync(quoteId, status, ct);
            return Ok(rows);
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to load quotation details. " + ex.Message });
        }
    }

    /// <summary>
    /// GET /CpmQuotation/Latest/{quoteId}
    /// Most recent CPM_QuotationId for edit / print / slip.
    /// </summary>
    [HttpGet("Latest/{quoteId:long}")]
    public async Task<IActionResult> Latest(long quoteId, CancellationToken ct = default)
    {
        if (quoteId <= 0) return BadRequest(new { message = "A valid quoteId is required." });

        TryGetIdentity(out _, out var loginType);
        bool status = loginType != 6;

        try
        {
            var latest = await _service.GetLatestQuotationIdAsync(quoteId, status, ct);
            return latest.HasValue
                ? Ok(new { quotationId = latest.Value })
                : NotFound(new { message = "This quotation has no saved details yet. Open Premium Calculation and save first." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to open the quotation. " + ex.Message });
        }
    }

    /// <summary>DELETE /CpmQuotation/DeleteHeader/{quoteId}</summary>
    [HttpDelete("DeleteHeader/{quoteId:long}")]
    public async Task<IActionResult> DeleteHeader(long quoteId, CancellationToken ct = default)
    {
        if (quoteId <= 0) return BadRequest(new { message = "A valid quoteId is required." });

        try
        {
            await _service.DeleteHeaderAsync(quoteId, ct);
            return Ok(new { success = true });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to delete the quotation. " + ex.Message });
        }
    }

    /// <summary>
    /// DELETE /CpmQuotation/DeleteDetail/{quotationId}/{quoteId}
    /// Cascades to header removal when last detail is removed.
    /// </summary>
    [HttpDelete("DeleteDetail/{quotationId:long}/{quoteId:long}")]
    public async Task<IActionResult> DeleteDetail(
        long quotationId, long quoteId, CancellationToken ct = default)
    {
        if (quotationId <= 0 || quoteId <= 0)
            return BadRequest(new { message = "Valid quotationId and quoteId are required." });

        TryGetIdentity(out _, out var loginType);
        bool status = loginType != 6;

        try
        {
            await _service.DeleteDetailAsync(quotationId, quoteId, status, ct);
            return Ok(new { success = true });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Unable to delete the quotation detail. " + ex.Message });
        }
    }

    /// <summary>GET /CpmQuotation/ApiDiagnose — troubleshooting endpoint.</summary>
    [HttpGet("ApiDiagnose")]
    public async Task<IActionResult> ApiDiagnose(CancellationToken ct = default)
    {
        var hasLogin = TryGetIdentity(out var loginId, out var loginType);
        if (!hasLogin)
            return Ok(new { hasLogin, message = "No X-Login-Id header. Log in again in this browser tab." });

        bool status = loginType != 6;
        var paged = await _service.GetAllAsync(loginId, loginType, status, ct: ct);
        return Ok(new { hasLogin, loginId, loginType, status, rowCount = paged.Rows.Count, totalRows = paged.TotalRows, firstRow = paged.Rows.FirstOrDefault() });
    }

    // =========================================================================
    // Shared private helpers
    // =========================================================================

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

    private bool ResolveStatus(bool fallback)
    {
        TryGetIdentity(out _, out var loginType);
        return loginType == 6 ? false : fallback;
    }
}