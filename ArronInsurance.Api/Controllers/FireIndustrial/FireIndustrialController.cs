using System.Security.Cryptography; using System.Globalization; using IAR.MVC10.Models.FireIndustrial; using IAR.MVC10.Services.FireIndustrial; using Microsoft.AspNetCore.Mvc; using Microsoft.Data.SqlClient; using Dapper;
namespace IAR.MVC10.Controllers.FireIndustrial;
[ApiController][Route("api/fire-industrial")]
public sealed class FireIndustrialController : ControllerBase { readonly IFireIndustrialService _s; readonly IConfiguration _cfg; public FireIndustrialController(IFireIndustrialService s,IConfiguration cfg){_s=s;_cfg=cfg;}
 [HttpGet("premium-calc")] public async Task<IActionResult> Get(long quotationId=0,long quoteId=0,CancellationToken ct=default){if(quotationId>0&&quoteId>0){var x=await _s.GetAsync(quoteId,quotationId,ct);return x==null?NotFound(new{message="Fire Industrial quotation not found"}):Ok(x);}return Ok(new FireIndustrialQuotationViewModel());}
 [HttpPost("save")] public async Task<IActionResult> Save([FromBody] FireIndustrialQuotationViewModel m,CancellationToken ct){if(string.IsNullOrWhiteSpace(m.InsuredName))return BadRequest(new{message="Insured Name is required."});m.UniqueNumber = await GenerateUniqueNumberAsync(m.EntityName, CompanyCodeOf(m), ct); var id=await _s.SaveAsync(m,HttpContext.Session.GetInt32("loginId") ?? (int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId) ? loginId : 0),HttpContext.Session.GetInt32("LocationID")??0,ct);return Ok(new{success=true,quoteId=m.QuoteId,quotationId=id,uniqueNumber=m.UniqueNumber,redirectUrl=$"/Fire_Industrial/PremiumCalc.html?quoteId={m.QuoteId}&quotationId={id}"});}
 [HttpPost("update")] public async Task<IActionResult> Update([FromBody] FireIndustrialQuotationViewModel m,CancellationToken ct){if(m.QuoteId<=0||m.QuotationId<=0)return BadRequest(new{message="QuoteId and QuotationId are required."});if(string.IsNullOrWhiteSpace(m.UniqueNumber)){var saved=await _s.GetAsync(m.QuoteId,m.QuotationId,ct);if(saved==null)return NotFound(new{message="Fire Industrial quotation not found"});m.UniqueNumber=string.IsNullOrWhiteSpace(saved.UniqueNumber)?await GenerateUniqueNumberAsync(string.IsNullOrWhiteSpace(m.EntityName)?saved.EntityName:m.EntityName,CompanyCodeOf(m),ct):saved.UniqueNumber;}await _s.UpdateAsync(m,HttpContext.Session.GetInt32("loginId") ?? (int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId) ? loginId : 0),HttpContext.Session.GetInt32("LocationID")??0,ct);return Ok(new{success=true,quoteId=m.QuoteId,quotationId=m.QuotationId,uniqueNumber=m.UniqueNumber});}
 [HttpGet("/FireIndustrialQuotation/Locations")] public IActionResult ListLocations()=>Ok(Array.Empty<object>());
 [HttpGet("list")] public async Task<IActionResult> List(CancellationToken ct)=>Ok(await _s.ListAsync(ct));
 [HttpGet("districts")]
 public async Task<IActionResult> Districts(int stateId, CancellationToken ct)
 {
     if (stateId <= 0) return Ok(Array.Empty<object>());
     await using var db = new SqlConnection(_cfg.GetConnectionString("InsuranceDb") ?? _cfg.GetConnectionString("DefaultConnection"));
     var rows = await db.QueryAsync(new CommandDefinition(
         "EXEC [C358413_imguru].[sp_get_District_byStateId] @p0",
         new { p0 = stateId }, cancellationToken: ct));
     return Ok(rows.Select(x => new {
         Value = Convert.ToString(Read(x, "PK_DistrictId")) ?? "",
         Text = Convert.ToString(Read(x, "DistrictName")) ?? ""
     }).Where(x => !string.IsNullOrWhiteSpace(x.Value)));
 }
 [HttpGet("building-rate")]
 public async Task<IActionResult> BuildingRate(long buildingTypeId, CancellationToken ct)
 {
     if (buildingTypeId <= 0) return BadRequest(new { message = "Select an occupancy." });
     await using var db = new SqlConnection(_cfg.GetConnectionString("InsuranceDb") ?? _cfg.GetConnectionString("DefaultConnection"));
     var row = await db.QueryFirstOrDefaultAsync(new CommandDefinition(
         "EXEC [C358413_imguru].[sp_get_Fire_Industrial_RiskDiscription_byId] @p0",
         new { p0 = buildingTypeId }, cancellationToken: ct));
     return Ok(new { rate = ToDecimal(Read(row, "fire_BuildingRate")) });
 }
 
 [HttpGet("lookups")]
 public async Task<IActionResult> Lookups(CancellationToken ct)
 {
     await using var db = new SqlConnection(_cfg.GetConnectionString("InsuranceDb") ?? _cfg.GetConnectionString("DefaultConnection"));
     await db.OpenAsync(ct);

     var companies = await db.QueryAsync(new CommandDefinition(
         "EXEC [C358413_imguru].[SP_Get_Insurance_Company_New]", cancellationToken: ct));
     var addons = await db.QueryAsync(new CommandDefinition(
         "EXEC [C358413_imguru].[sp_getAll_Fire_Addon_Master]", commandTimeout: 60, cancellationToken: ct));
     var clauses = await db.QueryAsync(new CommandDefinition(
         "EXEC [C358413_imguru].[sp_getAll_fire_Clauses_master]", commandTimeout: 60, cancellationToken: ct));
     var occupancies = await db.QueryAsync(new CommandDefinition(
         "EXEC [C358413_imguru].[sp_get_All_Fire_Industrial_RiskDiscription_Master]", commandTimeout: 60, cancellationToken: ct));
     var states = await db.QueryAsync(new CommandDefinition(
         "EXEC [dbo].[SelectState]", cancellationToken: ct));

     return Ok(new {
       InsuranceCompanies = companies.Select(x => new {
         Value = Convert.ToString(Read(x, "PK_CompanyID")) ?? "",
         Text = Convert.ToString(Read(x, "CompanyName")) ?? ""
       }).Where(x => x.Value != ""),
       Addons = addons.Select(x => new {
         AddonId = ToInt(Read(x, "fire_AddonId")),
         AddonName = Convert.ToString(Read(x, "fire_AddonName")) ?? "",
         AddonType = Convert.ToString(Read(x, "fire_Addon_Type")) ?? "",
         Rate = 0m, Amount = 0m, Value = AddonValueOf(x), Selected = true
       }).Where(x => x.AddonId > 0 && x.AddonName != ""),
       StandardClauses = clauses.Where(x => ToInt(Read(x, "fire_AddonId")) == 0).Select(x => new {
         Value = Convert.ToString(Read(x, "fire_ClauseId")) ?? "",
         Text = Convert.ToString(Read(x, "fire_ClauseName")) ?? ""
       }).Where(x => x.Value != "" && x.Text != ""),
       Occupancies = occupancies.Select(x => new {
         Value = Convert.ToString(Read(x, "fire_descriptionId")) ?? "",
         Text = Convert.ToString(Read(x, "fire_description")) ?? ""
       }).Where(x => x.Value != "" && x.Text != ""),
       States = states.Select(x => new {
         Value = Convert.ToString(Read(x, "PK_StateID")) ?? "",
         Text = Convert.ToString(Read(x, "Statename")) ?? ""
       }).Where(x => x.Value != "" && x.Text != "")
     });
 }

 private static object? Read(object? row, string name)
 {
     if (row is IDictionary<string, object> d)
     {
         var key = d.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
         return key == null ? null : d[key];
     }
     var prop = row?.GetType().GetProperties().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
     return prop?.GetValue(row);
 }
 // Default text of an add-on from the master (fire_Addon_Value), whatever the stored procedure calls the column.
 private static string AddonValueOf(object? row)
 {
     foreach (var n in new[] { "fire_Addon_Value", "fire_AddonValue", "Fire_Addon_Value", "Addon_Value", "AddonValue" })
     { var v = Convert.ToString(Read(row, n)); if (!string.IsNullOrWhiteSpace(v)) return v.Trim(); }
     if (row is IDictionary<string, object> d)
     {
         var key = d.Keys.FirstOrDefault(k => k.Contains("addon", StringComparison.OrdinalIgnoreCase) && k.Contains("value", StringComparison.OrdinalIgnoreCase));
         if (key != null) return (Convert.ToString(d[key]) ?? "").Trim();
     }
     return "";
 }
 private static decimal ToDecimal(object? value) => decimal.TryParse(Convert.ToString(value), out var n) ? n : 0m;
 private static int ToInt(object? value) => int.TryParse(Convert.ToString(value), out var n) ? n : 0;

 [HttpGet("slip-data")] public async Task<IActionResult> Slip(long quoteId,long quotationId,CancellationToken ct){var x=await _s.GetAsync(quoteId,quotationId,ct);return x==null?NotFound():Ok(x);}


 [HttpGet("generate-unique-number")] public async Task<IActionResult> GenerateUniqueNumber(string? entityName, string? companyCode, CancellationToken ct) => Ok(new { uniqueNumber = await GenerateUniqueNumberAsync(entityName, companyCode, ct) });
 // First selected company code; Entity ID when none is selected (same as IAR).
 private static string CompanyCodeOf(FireIndustrialQuotationViewModel m) => (m.SelectedCompanyCodes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? (string.IsNullOrWhiteSpace(m.EntityId) ? "0" : m.EntityId.Trim());
 // Format: <year><entity><first company code>IND<4 digits>
 private async Task<string> GenerateUniqueNumberAsync(string? entityName, string? companyCode, CancellationToken ct) { await using var db=new SqlConnection(_cfg.GetConnectionString("InsuranceDb")??_cfg.GetConnectionString("DefaultConnection")); var entity=new string((entityName??string.Empty).Where(char.IsLetterOrDigit).ToArray()); var code=(companyCode??string.Empty).Trim(); if(code.Length>35) code=code[..35]; if(string.IsNullOrWhiteSpace(entity) || entity=="0") throw new InvalidOperationException("Select an Entity before generating the unique quote number."); if(entity.Length>20) entity=entity[..20]; for(int i=0;i<10000;i++){var suffix=RandomNumberGenerator.GetInt32(0,10000).ToString("D4",CultureInfo.InvariantCulture);var number=string.Concat(DateTime.Now.Year.ToString(CultureInfo.InvariantCulture), entity, code, "IND", suffix); var exists=await db.ExecuteScalarAsync<int>(new CommandDefinition("SELECT COUNT(1) FROM [C358413_imguru].[Fire_Industrial_QuotationHeader_Master] WHERE UniqueNumber=@number",new{number},cancellationToken:ct)); if(exists==0)return number;} throw new InvalidOperationException("Unable to generate a unique quotation number. Please retry."); }
}
