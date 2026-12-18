using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers;

[ApiController]
[Route("api/cpm")]
[Authorize]
public sealed class CpmController : ControllerBase
{
    private readonly ICpmService _svc;
    private readonly ILogger<CpmController> _logger;

    public CpmController(ICpmService svc, ILogger<CpmController> logger)
    {
        _svc = svc;
        _logger = logger;
    }

    // ── Session helpers ───────────────────────────────────────────────────

    private long? LoginId
    {
        get
        {
            if (Request.Headers.TryGetValue("X-Login-Id", out var v)
                && long.TryParse(v.FirstOrDefault(), out long id))
                return id;
            return null;
        }
    }

    private int LocationId
    {
        get
        {
            // Try session first (cookie-based login); fall back to X-Location-Id header
            // (JWT-based login never populates ASP.NET Session, so without the header
            //  fallback every insert stores FK_LocationID = 0 / NULL).
            if (HttpContext.Session.GetString("LocationID") is string s
                && int.TryParse(s, out int id) && id > 0)
                return id;
            if (Request.Headers.TryGetValue("X-Location-Id", out var v)
                && int.TryParse(v.FirstOrDefault(), out int hid) && hid > 0)
                return hid;
            return 0;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // LOOKUPS — same SP names as old CPM.aspx.cs
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>Risk descriptions with locked rates (for Excel template).</summary>
    [HttpGet("lookups/risk-descriptions")]
    public async Task<IActionResult> GetRiskDescriptions()
        => Ok(await _svc.GetRiskDescriptionsAsync());

    /// <summary>Add-on covers — sp_getAll_CPM_Addon_Master.</summary>
    [HttpGet("lookups/addons")]
    public async Task<IActionResult> GetAddons()
        => Ok(await _svc.GetAddonsAsync());

    /// <summary>Standard clauses — sp_getAll_CPM_Clauses_master (AddonId == 0).</summary>
    [HttpGet("lookups/clauses")]
    public async Task<IActionResult> GetClauses()
        => Ok(await _svc.GetClausesAsync());

    /// <summary>Excess options — Excess_Masters WHERE Page='CPM'.</summary>
    [HttpGet("lookups/excess")]
    public async Task<IActionResult> GetExcess()
        => Ok(await _svc.GetExcessAsync());

    /// <summary>
    /// Insurance companies — SP_Get_Insurance_Company_New.
    /// NOTE: The front-end also uses /api/common/insurance-companies (SAT route).
    /// This endpoint exists so the CPM page can be self-contained if needed.
    /// </summary>
    [HttpGet("lookups/insurance-companies")]
    public async Task<IActionResult> GetInsuranceCompanies()
        => Ok(await _svc.GetInsuranceCompaniesAsync());

    // ── States / Districts ────────────────────────────────────────────────

    /// <summary>All states — SelectState (same as old ASPX fillState).</summary>
    [HttpGet("lookups/states")]
    public async Task<IActionResult> GetStates()
        => Ok(await _svc.GetStatesAsync());

    /// <summary>Districts for a state — sp_get_District_byStateId (same as old ASPX fillDistricts).</summary>
    [HttpGet("lookups/districts/{stateId:int}")]
    public async Task<IActionResult> GetDistricts(int stateId)
    {
        if (stateId <= 0)
            return BadRequest(new { success = false, message = "Invalid stateId." });
        return Ok(await _svc.GetDistrictsAsync(stateId));
    }

    // ── Zone + EQ/STFI/GST rates ──────────────────────────────────────────

    /// <summary>
    /// Zone name + EQ/STFI/GST rates for given state/district/date.
    /// Uses sp_get_fireZone (same as old ASPX ddlDistricts_SelectedIndexChanged).
    /// </summary>
    [HttpGet("lookups/zone-rates")]
    public async Task<IActionResult> GetZoneRates(
        [FromQuery] int stateId,
        [FromQuery] int districtId,
        [FromQuery] string inceptionDate)
    {
        if (stateId <= 0 || districtId <= 0)
            return BadRequest(new { success = false, message = "stateId and districtId are required." });

        if (!DateTime.TryParse(inceptionDate, out var date))
            date = DateTime.Today;

        var dto = await _svc.GetZoneRatesAsync(stateId, districtId, date);
        return Ok(dto);
    }

    // ══════════════════════════════════════════════════════════════════════
    // EXCEL TEMPLATE + UPLOAD
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>Step 1 — Download rate template (Excel with locked rates).</summary>
    [HttpGet("template")]
    public async Task<IActionResult> DownloadTemplate()
    {
        var risks = await _svc.GetRiskDescriptionsAsync();
        // Sort by Risk Group in roman order (I, II, III, IV, V, VI…), then by description.
        var sorted = risks
            .OrderBy(r => RomanToInt(r.RiskGroup))
            .ThenBy(r => r.Description, StringComparer.OrdinalIgnoreCase)
            .ToList();
        byte[] bytes = _svc.BuildRateTemplate(sorted);
        return File(bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "CPM_Rate_Template.xlsx");
    }

    /// <summary>Step 2 — Upload filled template; returns rows with recalculated premiums.</summary>
    [HttpPost("upload-risks")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> UploadRisks(IFormFile file)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { success = false, message = "Please upload a valid Excel file." });

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not ".xlsx" and not ".xls")
            return BadRequest(new { success = false, message = "Only .xlsx files are accepted." });

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await _svc.ParseRiskUploadAsync(stream);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "CPM upload-risks failed");
            return BadRequest(new { success = false, message = "Could not parse the Excel file: " + ex.Message });
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // QUOTES (read)
    // ══════════════════════════════════════════════════════════════════════

    [HttpGet("quotes")]
    public async Task<IActionResult> GetQuotes()
        => Ok(await _svc.GetQuotesAsync(LocationId));

    [HttpGet("quotes/{quotationId:long}")]
    public async Task<IActionResult> GetQuotation(long quotationId)
    {
        var dto = await _svc.GetQuotationAsync(quotationId);
        return dto is null
            ? NotFound(new { message = "Quotation not found." })
            : Ok(dto);
    }

    // ══════════════════════════════════════════════════════════════════════
    // SAVE / UPDATE
    // ══════════════════════════════════════════════════════════════════════

    [HttpPost("quotation")]
    public async Task<IActionResult> Save([FromBody] SaveCpmQuotationRequest req)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        if (LoginId is null)
            return Unauthorized(new { message = "Login ID header missing." });

        var result = await _svc.SaveQuotationAsync(req, LocationId, LoginId.Value);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPut("quotation")]
    public async Task<IActionResult> Update([FromBody] SaveCpmQuotationRequest req)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        if (req.QuotationId <= 0)
            return BadRequest(new { success = false, message = "A valid QuotationId is required to update." });
        if (LoginId is null)
            return Unauthorized(new { message = "Login ID header missing." });

        var result = await _svc.UpdateQuotationAsync(req, LoginId.Value);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    // ══════════════════════════════════════════════════════════════════════
    // SLIP ACTIONS (mirrors SAT pattern)
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>Mark that a generate-slip document has been produced for this quotation.</summary>
    [HttpPost("quotation/{quotationId:long}/mark-slip-generated")]
    public async Task<IActionResult> MarkSlipGenerated(long quotationId)
    {
        if (quotationId <= 0)
            return BadRequest(new { success = false, message = "Invalid quotation ID." });

        await _svc.MarkSlipGeneratedAsync(quotationId);
        return Ok(new { success = true, message = "Generate Slip recorded." });
    }

    /// <summary>Mark that a placement-slip document has been produced for this quotation.</summary>
    [HttpPost("quotation/{quotationId:long}/mark-placement-generated")]
    public async Task<IActionResult> MarkPlacementGenerated(long quotationId)
    {
        if (quotationId <= 0)
            return BadRequest(new { success = false, message = "Invalid quotation ID." });

        await _svc.MarkPlacementGeneratedAsync(quotationId);
        return Ok(new { success = true, message = "Placement Slip recorded." });
    }

    // ══════════════════════════════════════════════════════════════════════
    // EXPIRY POLICY (annexure) FILE UPLOAD
    // ══════════════════════════════════════════════════════════════════════

    private static readonly string[] AnnexureExtensions = [".doc", ".docx", ".pdf", ".xls", ".xlsx"];

    /// <summary>
    /// Saves the expiry-policy (annexure) file under wwwroot/Uploads/CPM/ExpiryPolicy and returns
    /// its URL path. The page stores that path in AnnexurePath on save/update, so the file can
    /// be downloaded from the premium calculator, the Generate Slip page and the exports.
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

        var folder = Path.Combine(env.WebRootPath, "Uploads", "CPM", "ExpiryPolicy");
        Directory.CreateDirectory(folder);
        var storedName = $"{DateTime.Now:yyyyMMddHHmmss}_{Guid.NewGuid():N}{ext}";
        await using (var stream = System.IO.File.Create(Path.Combine(folder, storedName)))
            await file.CopyToAsync(stream);

        return Ok(new
        {
            success = true,
            path = $"/Uploads/CPM/ExpiryPolicy/{storedName}",
            fileName = Path.GetFileName(file.FileName),
            fileType = ext.TrimStart('.')
        });
    }

    /// <summary>Roman numeral → number for sorting risk groups (I, II, III…). Unknown values sort last.</summary>
    private static int RomanToInt(string? roman)
    {
        var map = new Dictionary<char, int> { ['I'] = 1, ['V'] = 5, ['X'] = 10, ['L'] = 50 };
        var s = (roman ?? "").Trim().ToUpperInvariant();
        if (s.Length == 0 || s.Any(c => !map.ContainsKey(c))) return int.MaxValue;
        int total = 0;
        for (int i = 0; i < s.Length; i++)
        {
            int v = map[s[i]];
            total += i + 1 < s.Length && map[s[i + 1]] > v ? -v : v;
        }
        return total;
    }
}