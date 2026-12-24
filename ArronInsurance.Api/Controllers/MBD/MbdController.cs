using ArronInsurance.Api.DTOs.MBD;
using ArronInsurance.Api.Services.MBD;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers.MBD;

/// <summary>
/// MBD (Machinery Breakdown) API — replaces MBD/MBD.aspx.
/// Same conventions as CpmController (X-Login-Id / X-Location-Id headers, JSON results).
/// Client lookups (entities, company codes, insurance companies) come from the shared
/// /api/master and /api/common endpoints, exactly as on the CPM page.
/// </summary>
[ApiController]
[Route("api/mbd")]
[Authorize]
public sealed class MbdController : ControllerBase
{
    private readonly IMbdService _svc;
    private readonly ILogger<MbdController> _logger;

    public MbdController(IMbdService svc, ILogger<MbdController> logger)
    {
        _svc = svc;
        _logger = logger;
    }

    // ── Session helpers (same as CpmController) ──────────────────────────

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

    // ══════════════════════════════════════════════════════════════════════
    // LOOKUPS
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>Active descriptions from MBD_Desc_Master (description, risk code, rate).</summary>
    [HttpGet("lookups/descriptions")]
    public async Task<IActionResult> GetDescriptions() => Ok(await _svc.GetDescriptionsAsync());

    /// <summary>Active add-ons — SP_Get_MBD_Addon_master, with the computed rate.</summary>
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
    // EXCEL TEMPLATE + UPLOAD
    // ══════════════════════════════════════════════════════════════════════

    [HttpGet("template")]
    public async Task<IActionResult> DownloadTemplate()
    {
        var bytes = await _svc.BuildDescriptionTemplateAsync();
        return File(bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "MBD_Description_Template.xlsx");
    }

    private static readonly string[] ExcelExtensions = [".xlsx", ".xls", ".xlsm", ".xlsb", ".xltx", ".xltm"];

    /// <summary>Stores the section 3 Excel file as-is; its path is saved with the quotation.</summary>
    [HttpPost("description-file")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> UploadDescriptionFile(IFormFile file, [FromServices] IWebHostEnvironment env)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { success = false, message = "Please choose a file to upload." });

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!ExcelExtensions.Contains(ext))
            return BadRequest(new { success = false, message = "Only Excel files are accepted." });

        var safeName = new string(Path.GetFileNameWithoutExtension(Path.GetFileName(file.FileName))
            .Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' or '.' ? c : '_')
            .Take(120).ToArray()).Trim();
        if (safeName.Length == 0) safeName = "Description";

        var folder = Path.Combine(env.WebRootPath, "Uploads", "MBD", "Description");
        Directory.CreateDirectory(folder);
        var storedName = $"{DateTime.Now:yyyyMMddHHmmss}_{Guid.NewGuid():N}__{safeName}{ext}";
        await using (var stream = System.IO.File.Create(Path.Combine(folder, storedName)))
            await file.CopyToAsync(stream);

        return Ok(new { success = true, path = $"{MbdService.DescriptionUrlPrefix}{storedName}", fileName = safeName + ext });
    }

    [HttpPost("upload-descriptions")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> UploadDescriptions(IFormFile file)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { success = false, message = "Please upload a valid Excel file." });

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!ExcelExtensions.Contains(ext))
            return BadRequest(new { success = false, message = "Only Excel files are accepted." });

        try
        {
            await using var stream = file.OpenReadStream();
            return Ok(await _svc.ParseDescriptionUploadAsync(stream));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MBD upload-descriptions failed");
            return BadRequest(new { success = false, message = "Could not parse the Excel file: " + ex.Message });
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // QUOTES (read)
    // ══════════════════════════════════════════════════════════════════════

    [HttpGet("quotes")]
    public async Task<IActionResult> GetQuotes() => Ok(await _svc.GetQuotesAsync(LocationId));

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
    public async Task<IActionResult> Save([FromBody] SaveMbdQuotationRequest req)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        if (LoginId is null) return Unauthorized(new { message = "Login ID header missing." });

        var result = await _svc.SaveQuotationAsync(req, LocationId, LoginId.Value);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPut("quotation")]
    public async Task<IActionResult> Update([FromBody] SaveMbdQuotationRequest req)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        if (req.QuotationId <= 0)
            return BadRequest(new { success = false, message = "A valid QuotationId is required to update." });
        if (LoginId is null) return Unauthorized(new { message = "Login ID header missing." });

        var result = await _svc.UpdateQuotationAsync(req, LoginId.Value);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    // ══════════════════════════════════════════════════════════════════════
    // EXPIRY POLICY (ANNEXURE) UPLOAD — same as CpmController.UploadAnnexure
    // ══════════════════════════════════════════════════════════════════════

    private static readonly string[] AnnexureExtensions = [".doc", ".docx", ".pdf", ".xls", ".xlsx"];

    /// <summary>
    /// Saves the expiry-policy file under wwwroot/Uploads/MBD/ExpiryPolicy and returns its URL path.
    /// The page sends that path back on save/update; it is stored in MBD_Quotation_master.MBD_LocationFile.
    /// </summary>
    [HttpPost("annexure")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> UploadAnnexure(IFormFile file, [FromServices] IWebHostEnvironment env)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { success = false, message = "Please choose a file to upload." });

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AnnexureExtensions.Contains(ext))
            return BadRequest(new { success = false, message = "Only Word, PDF or Excel files are allowed." });

        // Keep the original name (sanitised) after "__" so it can be shown again on edit.
        var original = Path.GetFileName(file.FileName);
        var safeName = new string(Path.GetFileNameWithoutExtension(original)
            .Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' or '.' ? c : '_')
            .Take(120).ToArray()).Trim();
        if (safeName.Length == 0) safeName = "ExpiryPolicy";

        var folder = Path.Combine(env.WebRootPath, "Uploads", "MBD", "ExpiryPolicy");
        Directory.CreateDirectory(folder);
        var storedName = $"{DateTime.Now:yyyyMMddHHmmss}_{Guid.NewGuid():N}__{safeName}{ext}";
        await using (var stream = System.IO.File.Create(Path.Combine(folder, storedName)))
            await file.CopyToAsync(stream);

        return Ok(new
        {
            success = true,
            path = $"{MbdService.AnnexureUrlPrefix}{storedName}",
            fileName = safeName + ext,
            fileType = ext.TrimStart('.')
        });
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
