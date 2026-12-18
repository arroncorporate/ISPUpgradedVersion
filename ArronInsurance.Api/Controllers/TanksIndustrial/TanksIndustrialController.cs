using System.Security.Cryptography; using System.Globalization; using IAR.MVC10.Models.TanksIndustrial; using IAR.MVC10.Services.TanksIndustrial; using Microsoft.AspNetCore.Mvc; using Microsoft.Data.SqlClient; using Dapper;
namespace IAR.MVC10.Controllers.TanksIndustrial;
[ApiController][Route("api/tanks-industrial")]
public sealed class TanksIndustrialController : ControllerBase { readonly ITanksIndustrialService _s; readonly IConfiguration _cfg; public TanksIndustrialController(ITanksIndustrialService s,IConfiguration cfg){_s=s;_cfg=cfg;}
 [HttpGet("premium-calc")] public async Task<IActionResult> Get(long quotationId=0,long quoteId=0,CancellationToken ct=default){if(quotationId>0&&quoteId>0){var x=await _s.GetAsync(quoteId,quotationId,ct);return x==null?NotFound(new{message="Tanks Industrial quotation not found"}):Ok(x);}return Ok(await _s.GetNewAsync(ct));}
 [HttpPost("save")] public async Task<IActionResult> Save([FromBody] TanksIndustrialQuotationViewModel m,CancellationToken ct){if(string.IsNullOrWhiteSpace(m.InsuredName))return BadRequest(new{message="Insured Name is required."});m.UniqueNumber=await GenerateUniqueNumberAsync(m.EntityName,CompanyCodeOf(m),ct);var id=await _s.SaveAsync(m,SaveLoginId(),SaveLocationId(),ct);return Ok(new{success=true,quoteId=m.QuoteId,quotationId=id,uniqueNumber=m.UniqueNumber,redirectUrl=$"/Tanks_Industrial/PremiumCalc.html?quoteId={m.QuoteId}&quotationId={id}"});}
 [HttpPost("update")] public async Task<IActionResult> Update([FromBody] TanksIndustrialQuotationViewModel m,CancellationToken ct){if(m.QuoteId<=0||m.QuotationId<=0)return BadRequest(new{message="QuoteId and QuotationId are required."});var saved=await _s.GetAsync(m.QuoteId,m.QuotationId,ct);if(saved==null)return NotFound(new{message="Tanks Industrial quotation not found"});m.UniqueNumber=string.IsNullOrWhiteSpace(saved.UniqueNumber)?await GenerateUniqueNumberAsync(string.IsNullOrWhiteSpace(m.EntityName)?saved.EntityName:m.EntityName,CompanyCodeOf(m),ct):saved.UniqueNumber;await _s.UpdateAsync(m,SaveLoginId(),SaveLocationId(),ct);return Ok(new{success=true,quoteId=m.QuoteId,quotationId=m.QuotationId,uniqueNumber=m.UniqueNumber});}
 [HttpGet("list")] public async Task<IActionResult> List(CancellationToken ct)=>Ok(await _s.ListAsync(ct));

 [HttpGet("districts")]
 public async Task<IActionResult> Districts(int stateId, CancellationToken ct)
 {
     if (stateId <= 0) return Ok(Array.Empty<object>());
     await using var db = new SqlConnection(_cfg.GetConnectionString("InsuranceDb") ?? _cfg.GetConnectionString("DefaultConnection"));
     var rows = await db.QueryAsync(new CommandDefinition("EXEC [C358413_imguru].[sp_get_District_byStateId] @p0", new { p0 = stateId }, cancellationToken: ct));
     return Ok(rows.Select(x => new { Value = Convert.ToString(Read(x, "PK_DistrictId")) ?? "", Text = Convert.ToString(Read(x, "DistrictName")) ?? "" }).Where(x => !string.IsNullOrWhiteSpace(x.Value)));
 }
    [HttpGet("building-rate")]
    public async Task<IActionResult> BuildingRate(long buildingTypeId, CancellationToken ct)
    {
        if (buildingTypeId <= 0)
            return BadRequest(new { message = "Select an occupancy." });

        await using var db = new SqlConnection(
            _cfg.GetConnectionString("InsuranceDb")
            ?? _cfg.GetConnectionString("DefaultConnection")
        );

        var row = await db.QueryFirstOrDefaultAsync(
            new CommandDefinition(
                "EXEC [C358413_imguru].[sp_get_Tanks_Industrial_Risk_ById] @p0",
                new { p0 = buildingTypeId },
                cancellationToken: ct
            )
        );

        decimal rate = 0m;

        var rateValue = Convert.ToString(Read(row, "tanks_BuildingRate"));

        if (!decimal.TryParse(rateValue, out rate))
        {
            rate = 0m;
        }

        return Ok(new { rate });
    }

    [HttpGet("lookups")]
 public async Task<IActionResult> Lookups(CancellationToken ct)
 {
     var m = await _s.GetNewAsync(ct);
     return Ok(new { m.InsuranceCompanies, m.Addons, m.StandardClauses, m.Occupancies, m.States });
 }
 private static object? Read(object? row, string name)
 {
     if (row is IDictionary<string, object> d) { var key = d.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)); return key == null ? null : d[key]; }
     var prop = row?.GetType().GetProperties().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
     return prop?.GetValue(row);
 }
 // Auto unique quote number: <year><entity><first company code>TANK<4 digits>, checked against the header table when it has a UniqueNumber column.
 [HttpGet("generate-unique-number")] public async Task<IActionResult> GenerateUniqueNumber(string? entityName, string? companyCode, CancellationToken ct) => Ok(new { uniqueNumber = await GenerateUniqueNumberAsync(entityName, companyCode, ct) });
 // First selected company code; Entity ID when none is selected (same as IAR).
 private static string CompanyCodeOf(TanksIndustrialQuotationViewModel m) => (m.SelectedCompanyCodes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? (string.IsNullOrWhiteSpace(m.EntityId) ? "0" : m.EntityId.Trim());
 private async Task<string> GenerateUniqueNumberAsync(string? entityName, string? companyCode, CancellationToken ct)
 {
     await using var db = new SqlConnection(_cfg.GetConnectionString("InsuranceDb") ?? _cfg.GetConnectionString("DefaultConnection"));
     var entity = new string((entityName ?? "").Where(char.IsLetterOrDigit).ToArray());
     if (entity.Length > 20) entity = entity[..20];
     var code = (companyCode ?? "").Trim();
     if (code.Length > 35) code = code[..35];
     var hasColumn = await db.ExecuteScalarAsync<int>(new CommandDefinition("SELECT COUNT(1) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA='C358413_imguru' AND TABLE_NAME='Tanks_Industrial_QuotationHeader_Master' AND COLUMN_NAME='UniqueNumber'", cancellationToken: ct)) > 0;
     for (int i = 0; i < 10000; i++)
     {
         var number = string.Concat(DateTime.Now.Year.ToString(CultureInfo.InvariantCulture), entity, code, "TANK", RandomNumberGenerator.GetInt32(0, 10000).ToString("D4", CultureInfo.InvariantCulture));
         if (!hasColumn) return number;
         var exists = await db.ExecuteScalarAsync<int>(new CommandDefinition("SELECT COUNT(1) FROM [C358413_imguru].[Tanks_Industrial_QuotationHeader_Master] WHERE UniqueNumber=@number", new { number }, cancellationToken: ct));
         if (exists == 0) return number;
     }
     throw new InvalidOperationException("Unable to generate a unique quotation number. Please retry.");
 }
 [HttpGet("slip")] public async Task<IActionResult> Slip(long quoteId,long quotationId,CancellationToken ct){var x=await _s.GetAsync(quoteId,quotationId,ct);return x==null?NotFound():Ok(x);}
 [HttpGet("slip/ExportExcel")] public async Task<IActionResult> SlipExportExcel(long quoteId,long quotationId,int productId=0,CancellationToken ct=default){var x=await _s.GetAsync(quoteId,quotationId,ct);return x==null?NotFound("No quotation record found."):File(TanksIndustrialSlipExportService.BuildExcel(x),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",$"Tanks_Industrial_{quoteId}_{quotationId}.xlsx");}
 [HttpGet("slip/ExportWord")] public async Task<IActionResult> SlipExportWord(long quoteId,long quotationId,int productId=0,CancellationToken ct=default){var x=await _s.GetAsync(quoteId,quotationId,ct);return x==null?NotFound("No quotation record found."):File(TanksIndustrialSlipExportService.BuildWord(x),"application/msword",$"Tanks_Industrial_{quoteId}_{quotationId}.doc");}
 [HttpGet("slip/ExportPdf")] public async Task<IActionResult> SlipExportPdf(long quoteId,long quotationId,int productId=0,CancellationToken ct=default){var x=await _s.GetAsync(quoteId,quotationId,ct);return x==null?NotFound("No quotation record found."):File(TanksIndustrialSlipExportService.BuildPdf(x),"application/pdf",$"Tanks_Industrial_{quoteId}_{quotationId}.pdf");}


 // ===== View_Tanks_Industrial_Detail.html : list / filter / locations / details / latest / delete =====
 // Status flag as in the ASPX page: false for marketing users (loginType 6), true for everybody else.
 private int SessionInt(string key) => HttpContext.Session.GetInt32(key) ?? 0;
 private int LoginTypeValue() => HttpContext.Session.GetInt32("loginType") ?? (int.TryParse(Request.Headers["X-Login-Type"].ToString(), out var n) ? n : 1);
 private bool TryIdentity(out long loginId, out int loginType)
 {
     loginId = HttpContext.Session.GetInt32("LoginId") ?? HttpContext.Session.GetInt32("loginId") ?? 0;
     if (loginId <= 0) long.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out loginId);
     loginType = LoginTypeValue();
     return loginId > 0;
 }

 [HttpGet("/TanksIndustrialQuotation/ApiList")]
 public async Task<IActionResult> ApiList(int? locationId = null, CancellationToken ct = default)
 {
     if (!TryIdentity(out var loginId, out var loginType)) return Unauthorized(new { message = "Login session not found. Please log in again." });
     try { return Ok(await _s.GetQuotationListAsync(loginId, loginType, loginType != 6, locationId ?? SessionInt("LocationID"), ct)); }
     catch (Exception ex) { return StatusCode(500, new { message = "Unable to load Tanks quotations. " + ex.Message }); }
 }

 [HttpPost("/TanksIndustrialQuotation/ApiSearch")]
 public async Task<IActionResult> ApiSearch([FromBody] TanksIndustrialListSearchModel model, CancellationToken ct = default)
 {
     if (model is null) return BadRequest(new { message = "Search criteria are required." });
     if (!TryIdentity(out var loginId, out var loginType)) return Unauthorized(new { message = "Login session not found. Please log in again." });
     try { return Ok(await _s.SearchQuotationListAsync(model, loginId, loginType, loginType != 6, ct)); }
     catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
     catch (Exception ex) { return StatusCode(500, new { message = "Unable to search Tanks quotations. " + ex.Message }); }
 }

 [HttpGet("/TanksIndustrialQuotation/Locations")]
 public async Task<IActionResult> ListLocations(CancellationToken ct)
 {
     try { return Ok(await _s.GetLocationsAsync(ct)); }
     catch (Exception ex) { return StatusCode(500, new { message = "Unable to load locations. " + ex.Message }); }
 }

 [HttpGet("/TanksIndustrialQuotation/Details/{quoteId:long}")]
 public async Task<IActionResult> Details(long quoteId, CancellationToken ct)
 {
     if (quoteId <= 0) return BadRequest(new { message = "A valid quoteId is required." });
     try { return Ok(await _s.GetQuotationDetailsAsync(quoteId, LoginTypeValue() != 6, ct)); }
     catch (Exception ex) { return StatusCode(500, new { message = "Unable to load quotation details. " + ex.Message }); }
 }

 [HttpGet("/TanksIndustrialQuotation/Latest/{quoteId:long}")]
 public async Task<IActionResult> Latest(long quoteId, CancellationToken ct)
 {
     if (quoteId <= 0) return BadRequest(new { message = "A valid quoteId is required." });
     try
     {
         var id = await _s.GetLatestQuotationIdAsync(quoteId, LoginTypeValue() != 6, ct);
         return id.HasValue ? Ok(new { quotationId = id.Value }) : NotFound(new { message = "This quotation has no saved details." });
     }
     catch (Exception ex) { return StatusCode(500, new { message = "Unable to open quotation. " + ex.Message }); }
 }

 [HttpDelete("/TanksIndustrialQuotation/Delete/{quoteId:long}")]
 public async Task<IActionResult> Delete(long quoteId, CancellationToken ct)
 {
     if (quoteId <= 0) return BadRequest(new { message = "A valid quoteId is required." });
     try { await _s.DeleteQuoteAsync(quoteId, ct); return Ok(new { success = true }); }
     catch (Exception ex) { return StatusCode(500, new { message = "Unable to delete quotation. " + ex.Message }); }
 }

 [HttpDelete("/TanksIndustrialQuotation/DeleteDetail/{quotationId:long}")]
 public async Task<IActionResult> DeleteDetail(long quotationId, long quoteId = 0, CancellationToken ct = default)
 {
     if (quotationId <= 0) return BadRequest(new { message = "A valid quotationId is required." });
     try { await _s.DeleteQuotationDetailAsync(quotationId, quoteId, LoginTypeValue() != 6, ct); return Ok(new { success = true }); }
     catch (Exception ex) { return StatusCode(500, new { message = "Unable to delete quotation detail. " + ex.Message }); }
 }

 // Same identity lookup for Save / Update as for the list: session (either key spelling) first, then the X-Login-Id header the pages send.
 // Without it fk_LoginId / FK_LocationID were saved as 0 and the list stored procedure did not return those quotations.
 private int SaveLoginId()
 {
     var id = HttpContext.Session.GetInt32("loginId") ?? HttpContext.Session.GetInt32("LoginId") ?? 0;
     if (id <= 0 && int.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out var h)) id = h;
     return id;
 }
 private int SaveLocationId()
 {
     var id = HttpContext.Session.GetInt32("LocationID") ?? HttpContext.Session.GetInt32("locationID") ?? HttpContext.Session.GetInt32("locationId") ?? 0;
     if (id <= 0 && int.TryParse(Request.Headers["X-Location-Id"].FirstOrDefault(), out var h)) id = h;
     return id;
 }

}
