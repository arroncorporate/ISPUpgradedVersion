using System.Security.Cryptography;
using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text.Json;
using IAR.MVC10.Models.StorageFire;
using IAR.MVC10.Services.StorageFire;
using IAR.MVC10.Repositories.StorageFire;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Dapper;

namespace IAR.MVC10.Controllers.StorageFire;

[ApiController]
[Route("api/storage-fire")]
public sealed class StorageFireController : ControllerBase
{
    private readonly IStorageFireService _service;
    private readonly IConfiguration _cfg;
    private const string S = "C358413_imguru";
    public StorageFireController(IStorageFireService service, IConfiguration cfg) { _service = service; _cfg = cfg; }
    private SqlConnection Conn() => new(_cfg.GetConnectionString("InsuranceDb") ?? _cfg.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Missing InsuranceDb connection string"));

    [HttpGet("premium-calc")]
    public async Task<IActionResult> Get(long quotationId = 0, long quoteId = 0, CancellationToken ct = default)
    {
        if (quotationId > 0 && quoteId > 0)
        {
            var item = await _service.GetAsync(quoteId, quotationId, ct);
            return item == null ? NotFound(new { message = "Storage Fire quotation not found." }) : Ok(item);
        }
        return Ok(new StorageFireQuotationViewModel());
    }

    [HttpGet("slip")]
    public async Task<IActionResult> Slip(long quoteId, long quotationId, CancellationToken ct)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "quoteId and quotationId are required." });

        var item = await _service.GetAsync(quoteId, quotationId, ct);
        return item == null
            ? NotFound(new { message = "Storage Fire quotation not found for the supplied QuoteId and QuotationId." })
            : Ok(item);
    }

    // ------------------------------------------------------------------
    // GENERATE SLIP - page data, Excel / Word / PDF export and Send Mail.
    // Modelled on IAR's GenerateSlipController. The existing "slip" endpoint above is unchanged.
    // ------------------------------------------------------------------
    private static readonly JsonSerializerOptions SlipJson = new(JsonSerializerDefaults.Web);   // camelCase, independent of global JSON settings

    [HttpGet("slip/data")]
    public async Task<IActionResult> SlipData(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "quoteId and quotationId are required." });
        var slip = await _service.GetSlipAsync(quoteId, quotationId, productId, ct);
        return slip == null
            ? NotFound(new { message = "Storage Fire quotation not found for the supplied QuoteId and QuotationId." })
            : new JsonResult(slip, SlipJson);
    }

    [HttpGet("slip/ExportExcel")]
    public async Task<IActionResult> SlipExportExcel(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        var slip = await LoadSlip(quoteId, quotationId, productId, ct);
        if (slip == null) return NotFound("No quotation record found.");
        return File(StorageFireSlipExport.BuildExcel(slip),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"Storage_Fire_QuoteSlip_{quoteId}_{quotationId}.xlsx");
    }

    [HttpGet("slip/ExportWord")]
    public async Task<IActionResult> SlipExportWord(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        var slip = await LoadSlip(quoteId, quotationId, productId, ct);
        if (slip == null) return NotFound("No quotation record found.");
        return File(StorageFireSlipExport.BuildWord(slip), "application/msword", $"Storage_Fire_QuoteSlip_{quoteId}_{quotationId}.doc");
    }

    [HttpGet("slip/ExportPdf")]
    public async Task<IActionResult> SlipExportPdf(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        var slip = await LoadSlip(quoteId, quotationId, productId, ct);
        if (slip == null) return NotFound("No quotation record found.");
        return File(StorageFireSlipExport.BuildPdf(slip), "application/pdf", $"Storage_Fire_QuoteSlip_{quoteId}_{quotationId}.pdf");
    }

    [HttpPost("slip/SendMail")]
    public async Task<IActionResult> SlipSendMail([FromBody] StorageFireSlipMailRequest request, CancellationToken ct = default)
    {
        if (request == null) return BadRequest(new { success = false, message = "Mail request is required." });

        var slip = await LoadSlip(request.QuoteId, request.QuotationId, request.ProductId, ct);
        if (slip == null) return NotFound(new { success = false, message = "No quotation record found." });

        var to = (request.To ?? "").Trim();
        var cc = (request.Cc ?? "").Trim();
        var subject = (request.Subject ?? "").Trim();
        if (to == "") return BadRequest(new { success = false, message = "Recipient email is required." });
        if (!ValidAddresses(to)) return BadRequest(new { success = false, message = "Please enter a valid recipient email address." });
        if (cc != "" && !ValidAddresses(cc)) return BadRequest(new { success = false, message = "Please enter a valid CC email address." });
        if (subject == "") subject = "Storage Fire - Quotation";

        var smtp = _cfg.GetSection("Smtp");
        var host = smtp["Host"] ?? "";
        var port = int.TryParse(smtp["Port"], out var p) ? p : 587;
        var username = smtp["Username"] ?? "";
        var password = smtp["Password"] ?? "";
        var from = smtp["FromEmail"] ?? smtp["From"] ?? username;
        var displayName = smtp["FromName"] ?? smtp["DisplayName"] ?? "Arron Insurance Portal";
        if (host == "") return StatusCode(500, new { success = false, message = "SMTP configuration is missing: Smtp:Host." });
        if (username == "") return StatusCode(500, new { success = false, message = "SMTP configuration is missing: Smtp:Username." });
        if (password == "" || password == "YOUR_GMAIL_APP_PASSWORD") return StatusCode(500, new { success = false, message = "SMTP password is not configured. Set Smtp:Password in appsettings.json or user secrets." });
        if (from == "") return StatusCode(500, new { success = false, message = "SMTP sender address is not configured: Smtp:FromEmail." });

        try
        {
            // The page may send line breaks as <br>; encode everything, then restore those breaks.
            var htmlBody = WebUtility.HtmlEncode(request.Body ?? "")
                .Replace("&lt;br&gt;", "\n").Replace("&lt;br/&gt;", "\n").Replace("&lt;br /&gt;", "\n")
                .Replace("\r\n", "<br/>").Replace("\n", "<br/>");

            using var mail = new MailMessage
            {
                From = new MailAddress(from, displayName),
                Subject = subject,
                IsBodyHtml = true,
                Body = "<div style='font-family:Arial,sans-serif;font-size:14px;color:#111;'>" + htmlBody + "</div>"
            };
            AddAddresses(mail.To, to);
            AddAddresses(mail.CC, cc);

            // Same attachments as IAR: Excel + PDF of the slip.
            if (request.AttachExcel)
            {
                var bytes = StorageFireSlipExport.BuildExcel(slip);
                if (bytes.Length > 0)
                    mail.Attachments.Add(new Attachment(new MemoryStream(bytes, writable: false),
                        $"Storage_Fire_QuoteSlip_{request.QuoteId}_{request.QuotationId}.xlsx",
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
            }
            if (request.AttachPdf)
            {
                var bytes = StorageFireSlipExport.BuildPdf(slip);
                if (bytes.Length > 0)
                    mail.Attachments.Add(new Attachment(new MemoryStream(bytes, writable: false),
                        $"Storage_Fire_QuoteSlip_{request.QuoteId}_{request.QuotationId}.pdf", MediaTypeNames.Application.Pdf));
            }

            using var client = new SmtpClient(host, port)
            {
                EnableSsl = true,
                UseDefaultCredentials = false,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Credentials = new NetworkCredential(username, password)
            };
            ct.ThrowIfCancellationRequested();
            await client.SendMailAsync(mail, ct);

            return Ok(new { success = true, message = $"Quotation mail sent successfully to {to}.", quoteId = request.QuoteId, quotationId = request.QuotationId });
        }
        catch (SmtpException ex) { return StatusCode(502, new { success = false, message = "SMTP could not send the quotation mail: " + ex.Message }); }
        catch (Exception ex) { return StatusCode(500, new { success = false, message = "Failed to send quotation mail: " + ex.Message }); }
    }

    private Task<StorageFireSlipViewModel?> LoadSlip(long quoteId, long quotationId, int productId, CancellationToken ct)
        => quoteId <= 0 || quotationId <= 0 ? Task.FromResult<StorageFireSlipViewModel?>(null) : _service.GetSlipAsync(quoteId, quotationId, productId, ct);

    private static bool ValidAddresses(string value)
    {
        var parts = value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;
        foreach (var a in parts) { try { _ = new MailAddress(a); } catch { return false; } }
        return true;
    }

    private static void AddAddresses(MailAddressCollection collection, string addresses)
    {
        foreach (var a in addresses.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            collection.Add(a);
    }

    [HttpPost("save")]
    public async Task<IActionResult> Save([FromBody] StorageFireQuotationViewModel m, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(m.InsuredName)) return BadRequest(new { message = "Insured Name is required." });
        var loginId = HttpContext.Session.GetInt32("loginId") ?? (int.TryParse(Request.Headers["X-Login-Id"], out var id) ? id : 0);
        var quotationId = await _service.SaveAsync(m, loginId, HttpContext.Session.GetInt32("LocationID") ?? 0, ct);
        return Ok(new { success = true, quoteId = m.QuoteId, quotationId, uniqueNumber = m.UniqueNumber });
    }

    [HttpPost("update")]
    public async Task<IActionResult> Update([FromBody] StorageFireQuotationViewModel m, CancellationToken ct)
    {
        if (m.QuoteId <= 0 || m.QuotationId <= 0) return BadRequest(new { message = "QuoteId and QuotationId are required." });
        var loginId = HttpContext.Session.GetInt32("loginId") ?? (int.TryParse(Request.Headers["X-Login-Id"], out var id) ? id : 0);
        await _service.UpdateAsync(m, loginId, HttpContext.Session.GetInt32("LocationID") ?? 0, ct);
        return Ok(new { success = true, quoteId = m.QuoteId, quotationId = m.QuotationId, uniqueNumber = m.UniqueNumber });
    }

    [HttpGet("lookups")]
    public async Task<IActionResult> Lookups(CancellationToken ct)
    {
        await using var db = Conn();
        var companies = await db.QueryAsync(new CommandDefinition($"EXEC [{S}].[SP_Get_Insurance_Company_New]", cancellationToken: ct));
        var addons = await db.QueryAsync(new CommandDefinition($"EXEC [{S}].[sp_getAll_Storage_Addon_Master]", commandTimeout: 60, cancellationToken: ct));
        var clauses = await db.QueryAsync(new CommandDefinition($"EXEC [{S}].[sp_getAll_fire_Clauses_master]", commandTimeout: 60, cancellationToken: ct));
        var occupancy = await db.QueryAsync(new CommandDefinition($"EXEC [{S}].[sp_get_All_Storage_RiskDiscription_Autocomplete]", commandTimeout: 60, cancellationToken: ct));
        var states = await db.QueryAsync(new CommandDefinition("EXEC [dbo].[SelectState]", cancellationToken: ct));
        return Ok(new
        {
            InsuranceCompanies = companies.Select(x => new { Value = Str(Read(x, "PK_CompanyID")), Text = Str(Read(x, "CompanyName")) }).Where(x => x.Value != ""),
            Addons = addons.Select(x => new
            {
                AddonId = ToInt(Read(x, "fire_AddonId")), AddonName = Str(Read(x, "fire_AddonName")),
                AddonType = Str(Read(x, "fire_Addon_Type")), Rate = ToDecimal(Read(x, "fire_Percentage")),
                Amount = 0m, Value = AddonValueOf(x), Selected = true
            }).Where(x => x.AddonId > 0 && x.AddonName != ""),
            StandardClauses = clauses.Where(x => ToInt(Read(x, "fire_AddonId")) == 0)
                .Select(x => new { Value = Str(Read(x, "fire_ClauseId")), Text = Str(Read(x, "fire_ClauseName")) })
                .Where(x => x.Value != "" && x.Text != ""),
            Occupancies = occupancy.Select(x => new
            {
                Value = Str(Read(x, "st_descriptionId")), Text = Str(Read(x, "st_description"))
            }).Where(x => x.Value != "" && x.Text != ""),
            States = states.Select(x => new { Value = Str(Read(x, "PK_StateID")), Text = Str(Read(x, "Statename")) })
                .Where(x => x.Value != "" && x.Text != "")
        });
    }

    [HttpGet("districts")]
    public async Task<IActionResult> Districts(int stateId, CancellationToken ct)
    {
        if (stateId <= 0) return Ok(Array.Empty<object>());
        await using var db = Conn();
        var rows = await db.QueryAsync(new CommandDefinition($"EXEC [{S}].[sp_get_District_byStateId] @p0", new { p0 = stateId }, cancellationToken: ct));
        return Ok(rows.Select(x => new { Value = Str(Read(x, "PK_DistrictId")), Text = Str(Read(x, "DistrictName")) }).Where(x => x.Value != ""));
    }

    [HttpGet("building-rate")]
    public async Task<IActionResult> BuildingRate(long buildingTypeId, string? storageType = null, CancellationToken ct = default)
    {
        if (buildingTypeId <= 0) return BadRequest(new { message = "Select an occupancy." });
        await using var db = Conn();
        var row = await db.QueryFirstOrDefaultAsync(new CommandDefinition($"EXEC [{S}].[sp_get_Storage_Industrial_RiskDiscription_byId] @p0", new { p0 = buildingTypeId }, cancellationToken: ct));
        if (row == null) return NotFound(new { message = "Storage occupancy rate was not found." });
        var isGodown = string.Equals(storageType, "Godowns", StringComparison.OrdinalIgnoreCase);
        return Ok(new
        {
            rate = ToDecimal(Read(row, isGodown ? "st_GsBuildingRate" : "st_OpenBuildingRate")),
            riskCode = Str(Read(row, isGodown ? "st_GsriskCode" : "st_OpenRiskCode")),
            rateCode = Str(Read(row, isGodown ? "st_GsRateCode" : "st_OpenRateCode"))
        });
    }

    [HttpGet("list")]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        if (!TryIdentity(out var loginId, out var loginType))
            return Unauthorized(new { message = "Login session not found. Please sign in again." });
        var locationId = HttpContext.Session.GetInt32("LocationID") ?? 0;

        if (loginId <= 0)
            return Unauthorized();

        bool status = loginType != 6;

        var result = await _service.ListAsync(
            loginId,
            loginType,
            status,
            locationId,
            ct
        );

        return Ok(result);
    }

    [HttpGet("/StorageFireQuotation/ApiList")]
    public async Task<IActionResult> ApiList(int locationId = 0, CancellationToken ct = default)
    {
        if (!TryIdentity(out var loginId, out var loginType)) return Unauthorized(new { message = "Login session not found. Please log in again." });
        try { return Ok(await _service.ListAsync(loginId, loginType, loginType != 6, locationId == 0 ? (HttpContext.Session.GetInt32("LocationID") ?? 0) : locationId, ct)); }
        catch (Exception ex) { return StatusCode(500, new { message = "Unable to load Storage Fire quotations. " + ex.Message }); }
    }

    [HttpGet("/StorageFireQuotation/Locations")]
    public async Task<IActionResult> ListLocations(long quotationId, CancellationToken ct)
    {
        await using var db = Conn();
        var rows = await db.QueryAsync(new CommandDefinition($"EXEC [{S}].[SP_Get_Location_Master]", commandType: System.Data.CommandType.Text, cancellationToken: ct));
        return Ok(rows.Select(x => new { value = Str(Read(x, "PK_LocatioID")), text = Str(Read(x, "Location_Name")) }));
    }

    [HttpGet("/StorageFireQuotation/Details/{quoteId:long}")]
    public async Task<IActionResult> Details(long quoteId, CancellationToken ct)
    {
        await using var db = Conn();
        var status = GetLoginType() != 6;
        var rows = await db.QueryAsync(new CommandDefinition($"EXEC [{S}].[sp_get_Storage_Industrial_Quotation_master_byQuoteId] @p1,@p2", new { p1 = quoteId, p2 = status }, commandType: System.Data.CommandType.Text, cancellationToken: ct));
        return Ok(rows);
    }

    [HttpGet("/StorageFireQuotation/Latest/{quoteId:long}")]
    public async Task<IActionResult> Latest(long quoteId, CancellationToken ct)
    {
        await using var db = Conn();
        var id = await db.ExecuteScalarAsync<long?>(new CommandDefinition($"SELECT MAX(st_QuotationId) FROM [{S}].[Storage_Industrial_Quotation_master] WHERE st_QuoteId=@quoteId", new { quoteId }, cancellationToken: ct));
        return id.HasValue ? Ok(new { quotationId = id.Value }) : NotFound(new { message = "No saved quotation details." });
    }

    [HttpDelete("/StorageFireQuotation/DeleteDetail/{quotationId:long}")]
    public async Task<IActionResult> DeleteDetail(long quotationId, CancellationToken ct)
    {
        await using var db = Conn(); await db.OpenAsync(ct); await using var tx = await db.BeginTransactionAsync(ct);
        await db.ExecuteAsync($"DELETE FROM [{S}].[Storage_Industrial_Claim_Exp] WHERE QuotationId=@quotationId", new { quotationId }, tx);
        await db.ExecuteAsync($"DELETE FROM [{S}].[Storage_Industrial_Quotation_master_location_wise] WHERE st_QuotationId=@quotationId", new { quotationId }, tx);
        await db.ExecuteAsync($"DELETE FROM [{S}].[Storage_Industrial_Quotation_master] WHERE st_QuotationId=@quotationId", new { quotationId }, tx);
        await tx.CommitAsync(ct); return Ok(new { success = true });
    }

    [HttpDelete("/StorageFireQuotation/Delete/{quoteId:long}")]
    public async Task<IActionResult> Delete(long quoteId, CancellationToken ct)
    {
        await using var db = Conn();
        await db.ExecuteAsync(new CommandDefinition($"EXEC [{S}].[SP_Delete_Storage_Industrial_QuotationHeader_Master] @p0", new { p0 = quoteId }, commandType: System.Data.CommandType.Text, cancellationToken: ct));
        return Ok(new { success = true });
    }

    [HttpPost("/StorageFireQuotation/ApiSearch")]
    public async Task<IActionResult> ApiSearch([FromBody] StorageFireListSearchModel model, CancellationToken ct)
    {
        if (!TryIdentity(out var loginId, out var loginType)) return Unauthorized(new { message = "Login session not found. Please log in again." });
        try { return Ok(await _service.SearchAsync(model, loginId, loginType, loginType != 6, ct)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return StatusCode(500, new { message = "Unable to search Storage Fire quotations. " + ex.Message }); }
    }

    private int GetLoginType() => HttpContext.Session.GetInt32("loginType") ?? (int.TryParse(Request.Headers["X-Login-Type"].ToString(), out var n) ? n : 1);
    private bool TryIdentity(out long loginId, out int loginType)
    {
        loginId = HttpContext.Session.GetInt32("LoginId") ?? HttpContext.Session.GetInt32("loginId") ?? 0;
        if (loginId <= 0) long.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out loginId);
        loginType = GetLoginType(); return loginId > 0;
    }

    private static object? Read(object? row, string name)
    {
        if (row is IDictionary<string, object> d)
        {
            var key = d.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
            return key == null ? null : d[key];
        }
        return row?.GetType().GetProperties().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.GetValue(row);
    }
    private static string Str(object? value) => Convert.ToString(value) ?? "";
    private static int ToInt(object? value) => int.TryParse(Str(value), out var n) ? n : 0;
    private static decimal ToDecimal(object? value) => decimal.TryParse(Str(value), out var n) ? n : 0m;

    private static string AddonValueOf(object? row)
    {
        foreach (var name in new[] { "fire_Addon_Value", "fire_AddonValue", "Addon_Value", "AddonValue" })
        {
            var value = Convert.ToString(Read(row, name));
            if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
        }

        if (row is IDictionary<string, object> values)
        {
            var key = values.Keys.FirstOrDefault(name =>
                name.Contains("addon", StringComparison.OrdinalIgnoreCase) &&
                name.Contains("value", StringComparison.OrdinalIgnoreCase));
            if (key != null) return Str(values[key]).Trim();
        }

        return "";
    }
}
