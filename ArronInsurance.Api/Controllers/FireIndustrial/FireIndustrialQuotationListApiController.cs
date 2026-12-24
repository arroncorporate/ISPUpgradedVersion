using System.Data;
using Dapper;
using IAR.MVC10.Models.FireIndustrial;
using IAR.MVC10.Services.FireIndustrial;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace IAR.MVC10.Controllers.FireIndustrial;

[ApiController]
[Route("FireIndustrialQuotation")]
[Authorize]
public sealed class FireIndustrialQuotationListApiController : ControllerBase
{
    private readonly IFireIndustrialQuotationListService _service;
    private readonly IConfiguration _configuration;
    public FireIndustrialQuotationListApiController(IFireIndustrialQuotationListService service, IConfiguration configuration)
    { _service = service; _configuration = configuration; }

    [HttpGet("ApiList")]
    public async Task<IActionResult> ApiList(int? locationId = null, CancellationToken ct = default)
    {
        if (!TryIdentity(out var loginId, out var loginType)) return Unauthorized(new { message = "Login session not found. Please log in again." });
        try { return Ok(await _service.GetAllAsync(loginId, loginType, loginType != 6, locationId ?? GetSessionInt("LocationID"), ct)); }
        catch (Exception ex) { return StatusCode(500, new { message = "Unable to load Fire Industrial quotations. " + ex.Message }); }
    }

    [HttpPost("ApiSearch")]
    public async Task<IActionResult> ApiSearch([FromBody] FireIndustrialQuotationListViewModel model, CancellationToken ct = default)
    {
        if (model is null) return BadRequest(new { message = "Search criteria are required." });
        if (!TryIdentity(out var loginId, out var loginType)) return Unauthorized(new { message = "Login session not found. Please log in again." });
        try { return Ok(await _service.SearchAsync(model, loginId, loginType, loginType != 6, ct)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return StatusCode(500, new { message = "Unable to search Fire Industrial quotations. " + ex.Message }); }
    }

    // Route renamed from "Locations": the old route clashed with another FireIndustrialQuotation endpoint (500 before the action ran)
    [HttpGet("LocationList")]
    public async Task<IActionResult> LocationList(CancellationToken ct)
    {
        try
        {
            await using var db = new SqlConnection(_configuration.GetConnectionString("InsuranceDb") ?? _configuration.GetConnectionString("DefaultConnection"));
            await db.OpenAsync(ct);
            var rows = await db.QueryAsync(new CommandDefinition("EXEC [C358413_imguru].[SP_Get_Location_Master]", commandType: CommandType.Text, cancellationToken: ct));
            return Ok(rows.Select(r => new
            {
                value = ReadColumn(r, "PK_LocatioID"),
                text = ReadColumn(r, "Location_Name")
            }));
        }
        catch (Exception ex) { return StatusCode(500, new { message = "Unable to load locations. " + ex.Message }); }
    }

    [HttpGet("Details/{quoteId:long}")]
    public async Task<IActionResult> Details(long quoteId, CancellationToken ct)
    {
        if (quoteId <= 0) return BadRequest(new { message = "A valid quoteId is required." });
        try { return Ok(await _service.GetDetailsAsync(quoteId, GetLoginType() != 6, ct)); }
        catch (Exception ex) { return StatusCode(500, new { message = "Unable to load quotation details. " + ex.Message }); }
    }

    [HttpGet("Latest/{quoteId:long}")]
    public async Task<IActionResult> Latest(long quoteId, CancellationToken ct)
    {
        if (quoteId <= 0) return BadRequest(new { message = "A valid quoteId is required." });
        try
        {
            var id = await _service.GetLatestQuotationIdAsync(quoteId, GetLoginType() != 6, ct);
            return id.HasValue ? Ok(new { quotationId = id.Value }) : NotFound(new { message = "This quotation has no saved details." });
        }
        catch (Exception ex) { return StatusCode(500, new { message = "Unable to open quotation. " + ex.Message }); }
    }

    [HttpDelete("Delete/{quoteId:long}")]
    public async Task<IActionResult> Delete(long quoteId, CancellationToken ct)
    {
        if (quoteId <= 0) return BadRequest(new { message = "A valid quoteId is required." });
        try { await _service.DeleteQuoteAsync(quoteId, ct); return Ok(new { success = true }); }
        catch (Exception ex) { return StatusCode(500, new { message = "Unable to delete quotation. " + ex.Message }); }
    }

    [HttpDelete("DeleteDetail/{quotationId:long}")]
    public async Task<IActionResult> DeleteDetail(long quotationId, long quoteId = 0, CancellationToken ct = default)
    {
        if (quotationId <= 0) return BadRequest(new { message = "A valid quotationId is required." });
        try
        {
            await _service.DeleteDetailAsync(quotationId, ct);
            if (quoteId > 0 && (await _service.GetDetailsAsync(quoteId, GetLoginType() != 6, ct)).Count == 0)
                await _service.DeleteQuoteAsync(quoteId, ct);
            return Ok(new { success = true });
        }
        catch (Exception ex) { return StatusCode(500, new { message = "Unable to delete quotation detail. " + ex.Message }); }
    }

    private static string ReadColumn(object row, string name)
    {
        if (row is IDictionary<string, object> values)
        {
            var key = values.Keys.FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));
            return key is null ? "" : Convert.ToString(values[key]) ?? "";
        }
        return "";
    }

    private int GetSessionInt(string key) => HttpContext.Session.GetInt32(key) ?? 0;
    private int GetLoginType() => HttpContext.Session.GetInt32("loginType") ?? (int.TryParse(Request.Headers["X-Login-Type"].ToString(), out var n) ? n : 1);
    private bool TryIdentity(out long loginId, out int loginType)
    {
        loginId = HttpContext.Session.GetInt32("LoginId") ?? HttpContext.Session.GetInt32("loginId") ?? 0;
        if (loginId <= 0) long.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out loginId);
        loginType = GetLoginType();
        return loginId > 0;
    }
}
