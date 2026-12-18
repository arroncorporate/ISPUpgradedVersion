using System.Globalization; using System.Net; using System.Net.Mail; using System.Net.Mime; using System.Text.Json; using System.Security.Cryptography; using IAR.MVC10.Models.FireNonIndustrial; using IAR.MVC10.Services.FireNonIndustrial; using Microsoft.AspNetCore.Mvc; using Microsoft.Data.SqlClient; using Dapper;
namespace IAR.MVC10.Controllers.FireNonIndustrial;
[ApiController][Route("api/fire-non-industrial")]
public sealed class FireNonIndustrialController : ControllerBase { readonly IFireNonIndustrialService _s; readonly IConfiguration _cfg; public FireNonIndustrialController(IFireNonIndustrialService s,IConfiguration cfg){_s=s;_cfg=cfg;}
 [HttpGet("premium-calc")] public async Task<IActionResult> Get(long quotationId=0,long quoteId=0,CancellationToken ct=default){if(quotationId>0&&quoteId>0){var x=await _s.GetAsync(quoteId,quotationId,ct);return x==null?NotFound(new{message="Fire Non-Industrial quotation not found"}):Ok(x);}return Ok(await _s.GetNewAsync(ct));}
 [HttpPost("save")] public async Task<IActionResult> Save([FromBody] FireNonIndustrialQuotationViewModel m,CancellationToken ct){if(string.IsNullOrWhiteSpace(m.InsuredName))return BadRequest(new{message="Insured Name is required."});if(string.IsNullOrWhiteSpace(m.UniqueNumber))m.UniqueNumber=await GenerateUniqueNumberAsync(m.EntityName,CompanyCodeOf(m),ct);if(m.ProductId<=0)m.ProductId=QueryInt("productId","Info");var id=await _s.SaveAsync(m,SessionInt(new[]{"loginId","LoginId"},"X-Login-Id"),SessionInt(new[]{"LocationID","locationId"},"X-Location-Id"),ct);return Ok(new{success=true,quoteId=m.QuoteId,quotationId=id,uniqueNumber=m.UniqueNumber,redirectUrl=$"/Fire_NonIndustrial/PremiumCalc.html?quoteId={m.QuoteId}&quotationId={id}"});}
 [HttpPost("update")] public async Task<IActionResult> Update([FromBody] FireNonIndustrialQuotationViewModel m,CancellationToken ct){if(m.QuoteId<=0||m.QuotationId<=0)return BadRequest(new{message="QuoteId and QuotationId are required."});if(m.ProductId<=0)m.ProductId=QueryInt("productId","Info");if(string.IsNullOrWhiteSpace(m.UniqueNumber)){var saved=await _s.GetAsync(m.QuoteId,m.QuotationId,ct);if(saved==null)return NotFound(new{message="Fire Non-Industrial quotation not found"});m.UniqueNumber=string.IsNullOrWhiteSpace(saved.UniqueNumber)?await GenerateUniqueNumberAsync(string.IsNullOrWhiteSpace(m.EntityName)?saved.EntityName:m.EntityName,CompanyCodeOf(m),ct):saved.UniqueNumber;}await _s.UpdateAsync(m,SessionInt(new[]{"loginId","LoginId"},"X-Login-Id"),SessionInt(new[]{"LocationID","locationId"},"X-Location-Id"),ct);return Ok(new{success=true,quoteId=m.QuoteId,quotationId=m.QuotationId,uniqueNumber=m.UniqueNumber});}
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
    public async Task<IActionResult> BuildingRate(
        long buildingTypeId,
        CancellationToken ct)
    {
        if (buildingTypeId <= 0)
            return BadRequest(new { message = "Select an occupancy." });

        await using var db = new SqlConnection(
            _cfg.GetConnectionString("InsuranceDb")
            ?? _cfg.GetConnectionString("DefaultConnection"));

        var row = await db.QueryFirstOrDefaultAsync(
            new CommandDefinition(
                "EXEC [C358413_imguru].[sp_get_Fire_Industrial_RiskDiscription_byId] @p0",
                new { p0 = buildingTypeId },
                cancellationToken: ct));

        decimal rate = 0m;

        string rateText = Convert.ToString(
            Read(row, "fire_BuildingRate"),
            CultureInfo.InvariantCulture) ?? "";

        if (!decimal.TryParse(
            rateText,
            NumberStyles.Any,
            CultureInfo.InvariantCulture,
            out rate))
        {
            rate = 0m;
        }

        return Ok(new { rate });
    }

    //// Risk (fire) rate of the selected occupancy - same SP / column as getBasicRate() in the ASPX page.
    //[HttpGet("building-rate")]
    //public async Task<IActionResult> BuildingRate(long buildingTypeId, CancellationToken ct)
    //{
    //    if (buildingTypeId <= 0) return BadRequest(new { message = "Select an occupancy." });
    //    await using var db = new SqlConnection(_cfg.GetConnectionString("InsuranceDb") ?? _cfg.GetConnectionString("DefaultConnection"));
    //    var row = await db.QueryFirstOrDefaultAsync(new CommandDefinition("EXEC [C358413_imguru].[sp_get_Fire_Industrial_RiskDiscription_byId] @p0", new { p0 = buildingTypeId }, cancellationToken: ct));

    //    decimal rate = 0m;
    //    if (!decimal.TryParse(Convert.ToString(Read(row, "fire_BuildingRate"), CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out rate))
    //        rate = 0m;

    //    return Ok(new { rate });
    //}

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

 // Auto unique quote number: <year><entity><first company code>NONIND<4 digits>, checked against the header table when it has a UniqueNumber column (same logic as Tanks).
 private const string UniqueNumberSuffix = "NONIND";
 [HttpGet("generate-unique-number")] public async Task<IActionResult> GenerateUniqueNumber(string? entityName, string? companyCode, CancellationToken ct) => Ok(new { uniqueNumber = await GenerateUniqueNumberAsync(entityName, companyCode, ct) });
 // First selected company code; Entity ID when none is selected (same as IAR).
 private static string CompanyCodeOf(FireNonIndustrialQuotationViewModel m) => (m.SelectedCompanyCodes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? (string.IsNullOrWhiteSpace(m.EntityId) ? "0" : m.EntityId.Trim());
 private async Task<string> GenerateUniqueNumberAsync(string? entityName, string? companyCode, CancellationToken ct)
 {
     await using var db = new SqlConnection(_cfg.GetConnectionString("InsuranceDb") ?? _cfg.GetConnectionString("DefaultConnection"));
     var entity = new string((entityName ?? "").Where(char.IsLetterOrDigit).ToArray());
     if (entity.Length > 20) entity = entity[..20];
     var code = (companyCode ?? "").Trim();
     if (code.Length > 35) code = code[..35];
     var hasColumn = await db.ExecuteScalarAsync<int>(new CommandDefinition("SELECT COUNT(1) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA='C358413_imguru' AND TABLE_NAME='Fire_NonIndustrial_PremiumCalc_Master' AND COLUMN_NAME='UniqueNumber'", cancellationToken: ct)) > 0;
     for (int i = 0; i < 10000; i++)
     {
         var number = string.Concat(DateTime.Now.Year.ToString(CultureInfo.InvariantCulture), entity, code, UniqueNumberSuffix, RandomNumberGenerator.GetInt32(0, 10000).ToString("D4", CultureInfo.InvariantCulture));
         if (!hasColumn) return number;
         var exists = await db.ExecuteScalarAsync<int>(new CommandDefinition("SELECT COUNT(1) FROM [C358413_imguru].[Fire_NonIndustrial_PremiumCalc_Master] WHERE UniqueNumber=@number", new { number }, cancellationToken: ct));
         if (exists == 0) return number;
     }
     throw new InvalidOperationException("Unable to generate a unique quotation number. Please retry.");
 }
 [HttpGet("slip")] public async Task<IActionResult> Slip(long quoteId,long quotationId,CancellationToken ct){var x=await _s.GetAsync(quoteId,quotationId,ct);return x==null?NotFound():Ok(x);}

 // ------------------------------------------------------------------
 // GENERATE SLIP - page data, Excel / Word / PDF export and Send Mail.
 // The existing "slip" endpoint above is unchanged.
 // ------------------------------------------------------------------
 private static readonly JsonSerializerOptions SlipJson = new(JsonSerializerDefaults.Web);   // camelCase, independent of global JSON settings

 [HttpGet("slip/data")]
 public async Task<IActionResult> SlipData(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
 {
     if (quoteId <= 0 || quotationId <= 0) return BadRequest(new { message = "quoteId and quotationId are required." });
     var slip = await _s.GetSlipAsync(quoteId, quotationId, productId, ct);
     return slip == null ? NotFound(new { message = "Fire Non-Industrial quotation not found for the supplied QuoteId and QuotationId." }) : new JsonResult(slip, SlipJson);
 }

 [HttpGet("slip/ExportExcel")]
 public async Task<IActionResult> SlipExportExcel(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
 {
     var slip = await LoadSlip(quoteId, quotationId, productId, ct);
     if (slip == null) return NotFound("No quotation record found.");
     return File(FireNonIndustrialSlipExport.BuildExcel(slip), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Fire_NonIndustrial_QuoteSlip_{quoteId}_{quotationId}.xlsx");
 }

 [HttpGet("slip/ExportWord")]
 public async Task<IActionResult> SlipExportWord(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
 {
     var slip = await LoadSlip(quoteId, quotationId, productId, ct);
     if (slip == null) return NotFound("No quotation record found.");
     return File(FireNonIndustrialSlipExport.BuildWord(slip), "application/msword", $"Fire_NonIndustrial_QuoteSlip_{quoteId}_{quotationId}.doc");
 }

 [HttpGet("slip/ExportPdf")]
 public async Task<IActionResult> SlipExportPdf(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
 {
     var slip = await LoadSlip(quoteId, quotationId, productId, ct);
     if (slip == null) return NotFound("No quotation record found.");
     return File(FireNonIndustrialSlipExport.BuildPdf(slip), "application/pdf", $"Fire_NonIndustrial_QuoteSlip_{quoteId}_{quotationId}.pdf");
 }

 [HttpPost("slip/SendMail")]
 public async Task<IActionResult> SlipSendMail([FromBody] FireNonIndustrialSlipMailRequest request, CancellationToken ct = default)
 {
     if (request == null) return BadRequest(new { success = false, message = "Mail request is required." });
     var slip = await LoadSlip(request.QuoteId, request.QuotationId, request.ProductId, ct);
     if (slip == null) return NotFound(new { success = false, message = "No quotation record found." });

     var to = (request.To ?? "").Trim(); var cc = (request.Cc ?? "").Trim(); var subject = (request.Subject ?? "").Trim();
     if (to == "") return BadRequest(new { success = false, message = "Recipient email is required." });
     if (!ValidAddresses(to)) return BadRequest(new { success = false, message = "Please enter a valid recipient email address." });
     if (cc != "" && !ValidAddresses(cc)) return BadRequest(new { success = false, message = "Please enter a valid CC email address." });
     if (subject == "") subject = "Fire Non-Industrial - Quotation";

     var smtp = _cfg.GetSection("Smtp");
     var host = smtp["Host"] ?? ""; var port = int.TryParse(smtp["Port"], out var p) ? p : 587;
     var username = smtp["Username"] ?? ""; var password = smtp["Password"] ?? "";
     var from = smtp["FromEmail"] ?? smtp["From"] ?? username; var displayName = smtp["FromName"] ?? smtp["DisplayName"] ?? "Arron Insurance Portal";
     if (host == "") return StatusCode(500, new { success = false, message = "SMTP configuration is missing: Smtp:Host." });
     if (username == "") return StatusCode(500, new { success = false, message = "SMTP configuration is missing: Smtp:Username." });
     if (password == "" || password == "YOUR_GMAIL_APP_PASSWORD") return StatusCode(500, new { success = false, message = "SMTP password is not configured. Set Smtp:Password in appsettings.json or user secrets." });
     if (from == "") return StatusCode(500, new { success = false, message = "SMTP sender address is not configured: Smtp:FromEmail." });

     try
     {
         // The page may send line breaks as <br>; encode everything, then restore those breaks.
         var htmlBody = WebUtility.HtmlEncode(request.Body ?? "").Replace("&lt;br&gt;", "\n").Replace("&lt;br/&gt;", "\n").Replace("&lt;br /&gt;", "\n").Replace("\r\n", "<br/>").Replace("\n", "<br/>");
         using var mail = new MailMessage { From = new MailAddress(from, displayName), Subject = subject, IsBodyHtml = true, Body = "<div style='font-family:Arial,sans-serif;font-size:14px;color:#111;'>" + htmlBody + "</div>" };
         AddAddresses(mail.To, to); AddAddresses(mail.CC, cc);

         if (request.AttachExcel)
         {
             var bytes = FireNonIndustrialSlipExport.BuildExcel(slip);
             if (bytes.Length > 0) mail.Attachments.Add(new Attachment(new MemoryStream(bytes, writable: false), $"Fire_NonIndustrial_QuoteSlip_{request.QuoteId}_{request.QuotationId}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
         }
         if (request.AttachPdf)
         {
             var bytes = FireNonIndustrialSlipExport.BuildPdf(slip);
             if (bytes.Length > 0) mail.Attachments.Add(new Attachment(new MemoryStream(bytes, writable: false), $"Fire_NonIndustrial_QuoteSlip_{request.QuoteId}_{request.QuotationId}.pdf", MediaTypeNames.Application.Pdf));
         }

         using var client = new SmtpClient(host, port) { EnableSsl = true, UseDefaultCredentials = false, DeliveryMethod = SmtpDeliveryMethod.Network, Credentials = new NetworkCredential(username, password) };
         ct.ThrowIfCancellationRequested();
         await client.SendMailAsync(mail, ct);
         return Ok(new { success = true, message = $"Quotation mail sent successfully to {to}.", quoteId = request.QuoteId, quotationId = request.QuotationId });
     }
     catch (SmtpException ex) { return StatusCode(502, new { success = false, message = "SMTP could not send the quotation mail: " + ex.Message }); }
     catch (Exception ex) { return StatusCode(500, new { success = false, message = "Failed to send quotation mail: " + ex.Message }); }
 }

 private Task<FireNonIndustrialSlipViewModel?> LoadSlip(long quoteId, long quotationId, int productId, CancellationToken ct)
     => quoteId <= 0 || quotationId <= 0 ? Task.FromResult<FireNonIndustrialSlipViewModel?>(null) : _s.GetSlipAsync(quoteId, quotationId, productId, ct);

 private static bool ValidAddresses(string value)
 {
     var parts = value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
     if (parts.Length == 0) return false;
     foreach (var a in parts) { try { _ = new MailAddress(a); } catch { return false; } }
     return true;
 }

 private static void AddAddresses(MailAddressCollection collection, string addresses)
 {
     foreach (var a in addresses.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) collection.Add(a);
 }


 // =====================================================================================================
 //  VIEW QUOTATIONS PAGE  (View_Fire_NonIndustrial_Detail.html)  -  same stored procedures / rules as View_NonIndustrial_Detail.aspx.cs
 // =====================================================================================================
 private const string Sch = "[C358413_imguru]";
 private SqlConnection NewDb() => new SqlConnection(_cfg.GetConnectionString("InsuranceDb") ?? _cfg.GetConnectionString("DefaultConnection"));
 private const int PageRows = 50;   // the SPs page 50 rows at a time (1-50, 51-100 ...)

 private static List<Dictionary<string, object?>> Rows(IEnumerable<dynamic> rows) =>
     rows.Select(r => ((IDictionary<string, object>)r).ToDictionary(k => k.Key, k => (object?)(k.Value is DBNull ? null : k.Value))).ToList();

 // login id / type: session first, then the X-Login-Id / X-Login-Type headers the page sends
 private (long LoginId, int LoginType) Who() => (SessionInt(new[] { "loginId", "LoginId" }, "X-Login-Id"), SessionInt(new[] { "loginType", "LoginType" }, "X-Login-Type"));
 // aspx rule: marketing user (type 6) => false; others => false when the URL carries 2 query-string values (marketing view), else true
 private static bool QuoteStatus(int loginType, int qs) => loginType == 6 ? false : qs != 2;


 // Session values may have been stored as int OR as text by the login page, so both are read; the X-* headers sent by the page are the fallback.
 private int SessionInt(string[] keys, string header)
 {
     foreach (var k in keys)
     {
         string? t = null; try { t = HttpContext.Session.GetString(k); } catch { }
         if (int.TryParse(t, out var a) && a > 0) return a;
         var i = HttpContext.Session.GetInt32(k); if (i.HasValue && i.Value > 0) return i.Value;
     }
     return int.TryParse(Request.Headers[header].FirstOrDefault(), out var h) && h > 0 ? h : 0;
 }
 private int QueryInt(params string[] names)
 {
     foreach (var n in names) if (int.TryParse(Request.Query[n].FirstOrDefault(), out var v) && v > 0) return v;
     return 0;
 }
 private static object? Pick(Dictionary<string, object?> r, params string[] names)
 { foreach (var n in names) { var k = r.Keys.FirstOrDefault(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase)); if (k != null && r[k] != null) return r[k]; } return null; }

 private static List<Dictionary<string, object?>> SortByDate(List<Dictionary<string, object?>> rows) =>
     rows.OrderByDescending(r => Pick(r, "Fire_CDate") is DateTime d ? d : DateTime.MinValue).ToList();

 // reads every 50-row page of an SP so the page can keep its own client-side pager
 private static async Task<List<Dictionary<string, object?>>> AllPagesAsync(Func<int, int, Task<IEnumerable<dynamic>>> fetch)
 {
     var all = new List<Dictionary<string, object?>>();
     for (int start = 1, i = 0; i < 400; start += PageRows, i++)
     {
         var page = Rows(await fetch(start, start + PageRows - 1));
         all.AddRange(page);
         if (page.Count < PageRows) break;
     }
     return SortByDate(all);
 }

 // One page only: asks the SP for rows (page-1)*size+1 .. page*size+1 (one extra row tells us whether a next page exists).
 private async Task<IActionResult> PageResultAsync(SqlConnection db, Func<int, int, Task<IEnumerable<dynamic>>> fetch, int page, int pageSize, CancellationToken ct)
 {
     pageSize = pageSize <= 0 ? PageRows : Math.Min(pageSize, 200);
     var start = (page - 1) * pageSize + 1;
     var rows = Rows(await fetch(start, start + pageSize));        // pageSize + 1 rows
     var hasMore = rows.Count > pageSize;
     if (hasMore) rows = rows.Take(pageSize).ToList();
     rows = SortByDate(rows);
     await AddUniqueNumbersAsync(db, rows, ct);
     return Ok(new { rows, page, pageSize, hasMore });
 }

 // The list / filter SPs may not return UniqueNumber: read it from the header table [Fire_NonIndustrial_PremiumCalc_Master] and add it to every row.
 private static readonly string[] QuoteKeys = { "PK_Fire_PreCalcID", "Fire_QuoteId", "QuoteId", "fire_NonIndustrial_QuoteId" };
 private async Task AddUniqueNumbersAsync(SqlConnection db, List<Dictionary<string, object?>> rows, CancellationToken ct)
 {
     long IdOf(Dictionary<string, object?> r) => long.TryParse(Convert.ToString(Pick(r, QuoteKeys), CultureInfo.InvariantCulture), out var v) ? v : 0;
     var ids = rows.Where(r => string.IsNullOrWhiteSpace(Convert.ToString(Pick(r, "UniqueNumber")))).Select(IdOf).Where(i => i > 0).Distinct().ToList();
     if (ids.Count == 0) return;
     var map = new Dictionary<long, string>();
     foreach (var chunk in ids.Chunk(1000))   // stay below SQL Server's 2100 parameter limit
         foreach (var x in await db.QueryAsync<(long Id, string? Un)>(new CommandDefinition($"SELECT PK_Fire_PreCalcID AS Id, UniqueNumber AS Un FROM {Sch}.[Fire_NonIndustrial_PremiumCalc_Master] WHERE PK_Fire_PreCalcID IN @ids", new { ids = chunk }, cancellationToken: ct)))
             if (!string.IsNullOrWhiteSpace(x.Un)) map[x.Id] = x.Un!;
     foreach (var r in rows)
     {
         var existing = r.Keys.FirstOrDefault(k => string.Equals(k, "UniqueNumber", StringComparison.OrdinalIgnoreCase));
         if (map.TryGetValue(IdOf(r), out var un)) r[existing ?? "UniqueNumber"] = un;
     }
 }

 [HttpGet("/FireNonIndustrialQuotation/Locations")]
 public async Task<IActionResult> ListLocations(CancellationToken ct)
 {
     await using var db = NewDb();
     var rows = Rows(await db.QueryAsync(new CommandDefinition($"EXEC {Sch}.[SP_Get_Location_Master]", cancellationToken: ct)));
     return Ok(rows.Select(r => new { Value = Convert.ToString(Pick(r, "PK_LocatioID", "PK_LocationID")) ?? "", Text = Convert.ToString(Pick(r, "Location_Name")) ?? "" }).Where(x => x.Value != ""));
 }
 [HttpGet("/FireNonIndustrialQuotation/MyLocation")]
 public IActionResult MyLocation() => Ok(new { locationId = HttpContext.Session.GetInt32("LocationID") ?? 0 });

 [HttpGet("/FireNonIndustrialQuotation/ApiList")]
 public async Task<IActionResult> ApiList(int locationId = 0, int qs = 1, int page = 0, int pageSize = PageRows, CancellationToken ct = default)
 {
     var (loginId, loginType) = Who(); var status = QuoteStatus(loginType, qs);
     await using var db = NewDb();
     Func<int, int, Task<IEnumerable<dynamic>>> fetch = (a, b) => db.QueryAsync(new CommandDefinition($"EXEC {Sch}.[SP_Get_Fire_NonIndustrial_PremiumCalc] @p0,@p1,@p2,@p3,@p4,@p5",
         new { p0 = loginId, p1 = loginType, p2 = status, p3 = a, p4 = b, p5 = locationId }, cancellationToken: ct));
     if (page > 0) return await PageResultAsync(db, fetch, page, pageSize, ct);   // paged: only the requested 50 rows
     var list = await AllPagesAsync(fetch);                                      // no page given: old behaviour
     await AddUniqueNumbersAsync(db, list, ct);
     return Ok(list);
 }

 public sealed class NiSearch { public string SearchMode { get; set; } = ""; public bool CombineFilters { get; set; } public int Month { get; set; } public int Year { get; set; } public string Name { get; set; } = ""; public string GenerateDate { get; set; } = ""; public int LocationId { get; set; } public int Qs { get; set; } = 1; public int Page { get; set; } public int PageSize { get; set; } = 50; }

 [HttpPost("/FireNonIndustrialQuotation/ApiSearch")]
 public async Task<IActionResult> ApiSearch([FromBody] NiSearch f, CancellationToken ct)
 {
     var (loginId, loginType) = Who(); var status = QuoteStatus(loginType, f.Qs);
     // same flag rules as GetFilteredData(): 1 month+year, 5 year only, 2 name, 3 date, 4 all three together
     int flag = 0, month = 0, year = 0; string name = ""; DateTime from = new(1800, 1, 1), to = new(1800, 1, 1);
     DateTime? day = DateTime.TryParseExact(f.GenerateDate?.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d0) ? d0.Date : null;
     if (f.CombineFilters)
     {
         if (f.Month <= 0 || string.IsNullOrWhiteSpace(f.Name) || day == null) return BadRequest(new { message = "Please fill minimum requirement...!!" });
         flag = 4; month = f.Month; year = f.Year; name = "%" + f.Name.Trim() + "%"; from = day.Value; to = day.Value.AddDays(1);
     }
     else switch ((f.SearchMode ?? "").ToLowerInvariant())
     {
         case "month":
             if (f.Month > 0) { flag = 1; month = f.Month; year = f.Year; } else if (f.Year > 0) { flag = 5; year = f.Year; }
             else return BadRequest(new { message = "Please fill minimum requirement...!!" });
             break;
         case "name":
             if (string.IsNullOrWhiteSpace(f.Name)) return BadRequest(new { message = "Please fill minimum requirement...!!" });
             flag = 2; name = "%" + f.Name.Trim() + "%"; break;
         case "date":
             if (day == null) return BadRequest(new { message = "Please fill minimum requirement...!!" });
             flag = 3; from = day.Value; to = day.Value.AddDays(1); break;
         default: return BadRequest(new { message = "Please select filter Option to search...!!!" });
     }
     await using var db = NewDb();
     Func<int, int, Task<IEnumerable<dynamic>>> fetch = (a, b) => db.QueryAsync(new CommandDefinition($"EXEC {Sch}.[sp_get_Filtered_Fire_NonIndustrial] @p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11",
         new { p0 = flag, p1 = month, p2 = year, p3 = name, p4 = from, p5 = to, p6 = loginId, p7 = loginType, p8 = status, p9 = a, p10 = b, p11 = f.LocationId }, cancellationToken: ct));
     if (f.Page > 0) return await PageResultAsync(db, fetch, f.Page, f.PageSize, ct);   // paged: only the requested 50 rows
     var list = await AllPagesAsync(fetch);
     await AddUniqueNumbersAsync(db, list, ct);
     return Ok(list);
 }

 // quotations (detail rows) of one quote: Date / Time / Insurance Company / Premium  -  SP_Get_Fire_NonIndustrial_PremiumCalc_DetailByID
 private async Task<List<Dictionary<string, object?>>> DetailRowsAsync(SqlConnection db, long quoteId, int qs, CancellationToken ct)
 {
     var (_, loginType) = Who();
     return Rows(await db.QueryAsync(new CommandDefinition($"EXEC {Sch}.[SP_Get_Fire_NonIndustrial_PremiumCalc_DetailByID] @p0,@p1", new { p0 = quoteId, p1 = QuoteStatus(loginType, qs) }, cancellationToken: ct)));
 }
 [HttpGet("/FireNonIndustrialQuotation/Details/{quoteId:long}")]
 public async Task<IActionResult> Details(long quoteId, int qs = 1, CancellationToken ct = default)
 {
     await using var db = NewDb();
     var rows = await DetailRowsAsync(db, quoteId, qs, ct);
     // no quotation left under this quote -> the quote itself is removed (as the aspx page does)
     if (rows.Count == 0) await db.ExecuteAsync(new CommandDefinition($"EXEC {Sch}.[SP_Delete_Fire_NonIndustrial_PremiumCalc_Master] @p0,@p1", new { p0 = quoteId, p1 = false }, cancellationToken: ct));
     return Ok(rows);
 }
 [HttpGet("/FireNonIndustrialQuotation/Latest/{quoteId:long}")]
 public async Task<IActionResult> Latest(long quoteId, int qs = 1, CancellationToken ct = default)
 {
     await using var db = NewDb();
     var rows = await DetailRowsAsync(db, quoteId, qs, ct);
     var ids = rows.Select(r => Convert.ToInt64(Pick(r, "PK_Fire_CalsDetailID", "Fire_QuotationId", "QuotationId", "fire_NonIndustrial_QuotationId") ?? 0)).Where(i => i > 0).ToList();
     return ids.Count > 0 ? Ok(new { quotationId = ids.Max() }) : NotFound(new { message = "No saved quotation details." });
 }
 [HttpDelete("/FireNonIndustrialQuotation/DeleteDetail/{quotationId:long}")]
 public async Task<IActionResult> DeleteDetail(long quotationId, long quoteId = 0, int qs = 1, CancellationToken ct = default)
 {
     await using var db = NewDb();
     await db.ExecuteAsync(new CommandDefinition($"EXEC {Sch}.[SP_Delete_Fire_NonIndustrial_PremiumCalc_Detail] @p0,@p1", new { p0 = quotationId, p1 = false }, cancellationToken: ct));
     if (quoteId > 0 && (await DetailRowsAsync(db, quoteId, qs, ct)).Count == 0)
         await db.ExecuteAsync(new CommandDefinition($"EXEC {Sch}.[SP_Delete_Fire_NonIndustrial_PremiumCalc_Master] @p0,@p1", new { p0 = quoteId, p1 = false }, cancellationToken: ct));
     return Ok(new { success = true });
 }
 [HttpDelete("/FireNonIndustrialQuotation/Delete/{quoteId:long}")]
 public async Task<IActionResult> Delete(long quoteId, CancellationToken ct)
 {
     await using var db = NewDb();
     await db.ExecuteAsync(new CommandDefinition($"EXEC {Sch}.[SP_Delete_Fire_NonIndustrial_PremiumCalc_Master] @p0,@p1", new { p0 = quoteId, p1 = false }, cancellationToken: ct));
     return Ok(new { success = true });
 }
}
