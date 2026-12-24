using System.Security.Claims;
using ArronInsurance.Api.DTOs.OfficePackage;
using ArronInsurance.Api.Services.OfficePackage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Controllers.OfficePackage;

/// <summary>Office Package and Household. The Product ID in the request tells them apart.</summary>
[ApiController]
[Authorize]
[Route("api/package")]
[PackageErrors]
public sealed class PackageController : ControllerBase
{
    private readonly IPackageService _service;
    private readonly IPackageSlipExportService _exports;

    public PackageController(IPackageService service, IPackageSlipExportService exports)
    {
        _service = service;
        _exports = exports;
    }

    // Taken from the signed-in user's token, not from anything the page sends
    private long LoginId => long.TryParse(
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var id) ? id : 0;

    // Same source as CPM: the session, else the X-Location-Id header sent by the page
    private int LocationId
    {
        get
        {
            if (HttpContext.Session.GetString("LocationID") is string s && int.TryParse(s, out var id) && id > 0)
                return id;
            return Request.Headers.TryGetValue("X-Location-Id", out var v)
                   && int.TryParse(v.FirstOrDefault(), out var header) && header > 0 ? header : 0;
        }
    }

    // ── Masters ─────────────────────────────────────────────────────────────
    [HttpGet("masters")]
    public async Task<IActionResult> Masters(CancellationToken ct) => Ok(await _service.GetMastersAsync(ct));

    [HttpPost("risks")]
    public async Task<IActionResult> AddRisk(PackageNewRiskRequest request, CancellationToken ct)
        => Ok(new { id = await _service.AddRiskAsync(request, ct) });

    [HttpGet("location-rates")]
    public async Task<IActionResult> LocationRates(int riskId, int stateId, int districtId,
        DateTime? inceptionDate, CancellationToken ct)
    {
        var rates = await _service.GetLocationRatesAsync(riskId, stateId, districtId, inceptionDate ?? DateTime.Today, ct);
        return rates is null ? NotFound(new { message = "Unknown Risk Section." }) : Ok(rates);
    }

    // ── Quotations ──────────────────────────────────────────────────────────
    [HttpPost("quotation")]
    public async Task<IActionResult> Save(PackageSaveRequest request, CancellationToken ct)
    {
        if (LoginId <= 0) return Unauthorized(new { message = "Please log in again." });
        request.QuoteId = request.QuotationId = null;
        return Ok(await _service.SaveAsync(request, LoginId, LocationId, ct));
    }

    [HttpPut("quotation")]
    public async Task<IActionResult> Update(PackageSaveRequest request, CancellationToken ct)
    {
        if (LoginId <= 0) return Unauthorized(new { message = "Please log in again." });
        if (request.QuoteId is not > 0) return BadRequest(new { message = "Quotation not found." });
        return Ok(await _service.SaveAsync(request, LoginId, LocationId, ct));
    }

    [HttpGet("quotes")]
    public async Task<IActionResult> List([FromQuery] PackageListFilter filter, CancellationToken ct)
        => Ok(await _service.GetListAsync(filter, ct));

    [HttpGet("quotes/{quoteId:long}")]
    public async Task<IActionResult> Get(long quoteId, long? quotationId, CancellationToken ct)
    {
        var quotation = await _service.GetQuotationAsync(quoteId, quotationId, ct);
        return quotation is null ? NotFound(new { message = "Quotation not found." }) : Ok(quotation);
    }

    [HttpDelete("quotes/{quoteId:long}")]
    public async Task<IActionResult> DeleteQuote(long quoteId, CancellationToken ct)
    {
        await _service.DeleteQuoteAsync(quoteId, ct);
        return Ok(new { success = true });
    }

    [HttpDelete("quotes/{quoteId:long}/{quotationId:long}")]
    public async Task<IActionResult> DeleteQuotation(long quoteId, long quotationId, CancellationToken ct)
    {
        await _service.DeleteQuotationAsync(quoteId, quotationId, ct);
        return Ok(new { success = true });
    }

    [HttpPost("quotes/{quoteId:long}/{quotationId:long}/mark")]
    public async Task<IActionResult> Mark(long quoteId, long quotationId, string kind, CancellationToken ct)
    {
        await _service.MarkAsync(quoteId, quotationId, kind, ct);
        return Ok(new { success = true });
    }

    // ── Uploaded risk files ─────────────────────────────────────────────────
    [HttpPost("files")]
    [RequestSizeLimit(PackageService.MaxFileBytes + 64 * 1024)]
    public async Task<IActionResult> Upload(IFormFile file, CancellationToken ct)
        => Ok(await _service.SaveFileAsync(file, ct));

    [HttpGet("files/{storedName}")]
    public IActionResult Download(string storedName)
    {
        var path = _service.FindFile(storedName);
        return path is null ? NotFound(new { message = "File not found." })
            : PhysicalFile(path, "application/octet-stream", storedName);
    }

    /// <summary>Link written into an exported slip. The signature stands in for the login.</summary>
    [AllowAnonymous]
    [HttpGet("shared-files/{storedName}")]
    public IActionResult SharedDownload(string storedName, string name, long exp, string sig)
    {
        if (!_service.IsValidFileLink(storedName, name ?? "", exp, sig))
            return NotFound(new { message = "This download link has expired or is not valid." });
        var path = _service.FindFile(storedName);
        return path is null ? NotFound(new { message = "File not found." })
            : PhysicalFile(path, "application/octet-stream", string.IsNullOrWhiteSpace(name) ? storedName : name);
    }

    // ── Generate Slip ───────────────────────────────────────────────────────
    [HttpGet("quotes/{quoteId:long}/{quotationId:long}/export/{format}")]
    public async Task<IActionResult> Export(long quoteId, long quotationId, string format, CancellationToken ct)
    {
        var q = await _service.GetQuotationAsync(quoteId, quotationId, ct);
        if (q is null) return NotFound(new { message = "Quotation not found." });

        var files = new PackageExportFiles(_service.FindFile, item =>
            $"{Request.Scheme}://{Request.Host}{Request.PathBase}/api/package/shared-files/{item.FilePath}?"
            + _service.SignFileLink(item.FilePath!, item.FileName ?? item.FilePath!));

        return format switch
        {
            "excel" => File(_exports.BuildExcel(q, files), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                            _exports.FileName(q, "xlsx")),
            "word" => File(_exports.BuildWord(q, files), "application/msword", _exports.FileName(q, "doc")),
            "pdf" => File(_exports.BuildPdf(q, files), "application/pdf", _exports.FileName(q, "pdf")),
            _ => NotFound()
        };
    }
}
/// <summary>Turns expected failures into messages the page can show.</summary>
internal sealed class PackageErrorsAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        var (status, message) = context.Exception switch
        {
            ArgumentException e => (400, e.Message),
            // 50000 = RAISERROR text written for the user in 03_Package_Procedures.sql
            SqlException { Number: 50000 } e => (400, e.Message),
            _ => (500, "Something went wrong. Please try again.")
        };

        if (status >= 500)
            context.HttpContext.RequestServices.GetRequiredService<ILogger<PackageController>>()
                .LogError(context.Exception, "Package request failed");

        context.Result = new ObjectResult(new { success = false, message }) { StatusCode = status };
        context.ExceptionHandled = true;
    }
}
