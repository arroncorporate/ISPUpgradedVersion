using System.Globalization;
using System.Security.Cryptography;
using Dapper;
using IAR.MVC10.Models.BSUSBLUS;
using IAR.MVC10.Services.BSUSBLUS;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace IAR.MVC10.Controllers.BSUSBLUS;

[ApiController]
[Route("api/bsus-blus")]
public sealed class BsusBlusController : ControllerBase
{
    private const string Schema = "C358413_imguru";
    private readonly IBsusBlusService _service;
    private readonly IConfiguration _configuration;

    public BsusBlusController(IBsusBlusService service, IConfiguration configuration)
    {
        _service = service;
        _configuration = configuration;
    }

    [HttpGet("premium-calc")]
    public async Task<IActionResult> PremiumCalc(long quotationId = 0, long quoteId = 0, string? policyType = null, CancellationToken ct = default)
    {
        var type = NormalizePolicy(policyType);
        var model = quotationId > 0 && quoteId > 0
            ? await _service.GetAsync(quoteId, quotationId, type, ct) ?? new BsusBlusQuotationViewModel()
            : new BsusBlusQuotationViewModel();
        model.PolicyType = type;
        model.ProductId = type == "BLUS" ? 64 : 65;
        await ApplyLookupsAsync(model, ct);
        return Ok(model);
    }

    [HttpPost("save")]
    public async Task<IActionResult> Save([FromBody] BsusBlusQuotationViewModel model, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(model.InsuredName)) return BadRequest(new { message = "Insured Name is required." });
        model.PolicyType = NormalizePolicy(model.PolicyType);
        model.ProductId = model.PolicyType == "BLUS" ? 64 : 65;
        // A new quotation always gets its number from the server.
        model.UniqueNumber = await GenerateUniqueNumberAsync(model.EntityName, CompanyCodeOf(model), model.PolicyType, ct);
        var id = await _service.SaveAsync(model, LoginId(), LocationId(), ct);
        return Ok(new { success = true, quoteId = model.QuoteId, quotationId = id, productId = model.ProductId, uniqueNumber = model.UniqueNumber });
    }

    [HttpPost("update")]
    public async Task<IActionResult> Update([FromBody] BsusBlusQuotationViewModel model, CancellationToken ct)
    {
        if (model.QuoteId <= 0 || model.QuotationId <= 0) return BadRequest(new { message = "QuoteId and QuotationId are required." });
        model.PolicyType = NormalizePolicy(model.PolicyType);
        model.ProductId = model.PolicyType == "BLUS" ? 64 : 65;
        // An existing number is never changed on edit; a missing one is generated.
        string? savedNumber;
        await using (var db = Connection())
        {
            savedNumber = await db.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT TOP (1) UniqueNumber FROM [dbo].[Fire_BSUS_QuotationHeader_Master] WHERE bsus_QuoteId=@QuoteId",
                new { model.QuoteId }, cancellationToken: ct));
        }
        model.UniqueNumber = !string.IsNullOrWhiteSpace(savedNumber)
            ? savedNumber
            : await GenerateUniqueNumberAsync(model.EntityName, CompanyCodeOf(model), model.PolicyType, ct);
        await _service.UpdateAsync(model, LoginId(), LocationId(), ct);
        return Ok(new { success = true, quoteId = model.QuoteId, quotationId = model.QuotationId, productId = model.ProductId, uniqueNumber = model.UniqueNumber });
    }

    [HttpGet("generate-unique-number")]
    public async Task<IActionResult> GenerateUniqueNumber(string? entityName = null, string? policyType = null, string? companyCode = null, CancellationToken ct = default)
    {
        var type = NormalizePolicy(policyType);
        return Ok(new { uniqueNumber = await GenerateUniqueNumberAsync(entityName, companyCode, type, ct), productId = type == "BLUS" ? 64 : 65 });
    }

    // First selected company code; Entity ID when none is selected (same as IAR).
    private static string CompanyCodeOf(BsusBlusQuotationViewModel m) =>
        (m.SelectedCompanyCodes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()
        ?? (string.IsNullOrWhiteSpace(m.EntityId) ? "0" : m.EntityId.Trim());

    // Format: <year><entity><first company code><BSUS or BLUS><4 digits>
    private async Task<string> GenerateUniqueNumberAsync(string? entityName, string? companyCode, string policyType, CancellationToken ct)
    {
        var code = (companyCode ?? string.Empty).Trim();
        if (code.Length > 35) code = code[..35];
        var entity = new string((entityName ?? string.Empty).Trim().Where(char.IsLetterOrDigit).ToArray());
        if (string.IsNullOrWhiteSpace(entity))
            throw new InvalidOperationException("Select an Entity before generating the unique quote number.");
        if (entity.Length > 20)
            entity = entity[..20];

        await using var db = Connection();
        await db.OpenAsync(ct);

        var hasUniqueNumber = await db.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(1) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA='dbo' AND TABLE_NAME='Fire_BSUS_QuotationHeader_Master' AND COLUMN_NAME='UniqueNumber'",
            cancellationToken: ct)) > 0;
        if (!hasUniqueNumber)
            throw new InvalidOperationException("The BSUS/BLUS quotation header table does not contain the UniqueNumber column.");

        for (var i = 0; i < 10000; i++)
        {
            var suffix = RandomNumberGenerator.GetInt32(0, 10000).ToString("D4", CultureInfo.InvariantCulture);
            var number = string.Concat(DateTime.Now.Year.ToString(CultureInfo.InvariantCulture), entity, code, policyType, suffix);
            var exists = await db.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(1) FROM [dbo].[Fire_BSUS_QuotationHeader_Master] WHERE UniqueNumber=@Number",
                new { Number = number }, cancellationToken: ct));
            if (exists == 0) return number;
        }

        throw new InvalidOperationException("Unable to generate a unique quotation number. Please retry.");
    }

    [HttpGet("list")]
    public async Task<IActionResult> List(string? policyType = null, int locationId = 0, CancellationToken ct = default)
        => Ok(await _service.ListAsync(NormalizePolicy(policyType), LoginId(), LoginType(), locationId, ct));

    [HttpGet("slip")]
    public async Task<IActionResult> Slip(long quoteId, long quotationId, int productId = 0, string? policyType = null, CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "QuoteId and QuotationId are required." });

        var type = productId == 64 ? "BLUS" : productId == 65 ? "BSUS" : NormalizePolicy(policyType);
        var model = await _service.GetSlipAsync(quoteId, quotationId, type, ct);
        if (model is null) return NotFound(new { message = "No saved quotation was found for this slip." });

        model.PolicyType = type;
        model.ProductId = type == "BLUS" ? 64 : 65;
        return Ok(model);
    }

    // ---- View_Details.html (View_SME_Details.aspx.cs) ----
    [HttpGet("locations")]
    public async Task<IActionResult> Locations(CancellationToken ct)
        => Ok((await _service.LocationsAsync(ct)).Select(x => new { value = Text(x, "PK_LocatioID"), text = Text(x, "Location_Name") }));

    [HttpPost("search")]
    public async Task<IActionResult> Search([FromBody] BsusBlusSearchRequest r, CancellationToken ct)
    {
        // Same flags as GetFilteredData(): 1 month, 5 year only, 2 name, 3 date, 4 combined
        var flag = r.CombineFilters ? 4 : r.SearchMode switch
        {
            "Month" => r.Month > 0 ? 1 : 5,
            "Name" => 2,
            "Date" => 3,
            _ => 0
        };
        if (flag == 0) return BadRequest(new { message = "Please select filter Option to search...!!!" });
        var useName = flag is 2 or 4;
        var useDate = flag is 3 or 4;
        DateTime from = new(1800, 1, 1), to = new(1800, 1, 1);
        if (useDate)
        {
            if (!DateTime.TryParseExact(r.GenerateDate, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out from))
                return BadRequest(new { message = "Please enter a valid date (dd/mm/yyyy)." });
            to = from.AddDays(1);
        }
        var name = useName ? "%" + (r.Name ?? "").Trim() + "%" : "";
        var month = flag is 1 or 4 ? r.Month : 0;
        var year = flag is 1 or 4 or 5 ? r.Year : 0;
        return Ok(await _service.SearchAsync(flag, month, year, name, from, to, NormalizePolicy(r.PolicyType), LoginId(), LoginType(), r.LocationId, ct));
    }

    [HttpGet("details/{quoteId:long}")]
    public async Task<IActionResult> Details(long quoteId, string? policyType = null, CancellationToken ct = default)
        => Ok(await _service.DetailsAsync(quoteId, NormalizePolicy(policyType), LoginType(), ct));

    [HttpGet("latest/{quoteId:long}")]
    public async Task<IActionResult> Latest(long quoteId, string? policyType = null, CancellationToken ct = default)
    {
        var rows = await _service.DetailsAsync(quoteId, NormalizePolicy(policyType), LoginType(), ct);
        var id = rows.Select(x => Number(x, "bsus_QuotationId")).DefaultIfEmpty(0).Max();
        return Ok(new { quotationId = id });
    }

    [HttpDelete("quote/{quoteId:long}")]
    public async Task<IActionResult> DeleteQuote(long quoteId, string? policyType = null, CancellationToken ct = default)
    {
        await _service.DeleteQuoteAsync(quoteId, NormalizePolicy(policyType), ct);
        return Ok(new { success = true, message = "Information successfully deleted...!!" });
    }

    [HttpDelete("detail/{quotationId:long}")]
    public async Task<IActionResult> DeleteDetail(long quotationId, long quoteId = 0, string? policyType = null, CancellationToken ct = default)
    {
        var headerDeleted = await _service.DeleteDetailAsync(quotationId, quoteId, NormalizePolicy(policyType), LoginType(), ct);
        return Ok(new { success = true, headerDeleted, message = "Information successfully deleted...!!" });
    }

    [HttpGet("coverages")]
    public async Task<IActionResult> Coverages(CancellationToken ct)
    {
        await using var db = Connection();
        var clauses = await db.QueryAsync<dynamic>(new CommandDefinition(
            $"EXEC [{Schema}].[sp_getAll_fire_Clauses_master]",
            commandTimeout: 60,
            cancellationToken: ct));

        return Ok(new
        {
            StandardCoverages = clauses
                .Where(x => AddonId(x) == 0)
                .Select(x => new BsusBlusLookupItem(ClauseId(x), ClauseName(x)))
                .Where(x => x.Value != "" && x.Text != "")
                .ToList(),
            AdditionalCoverages = clauses
                .Where(x => AddonId(x) != 0)
                .Select(x => new BsusBlusLookupItem(ClauseId(x), ClauseName(x)))
                .Where(x => x.Value != "" && x.Text != "")
                .ToList()
        });
    }

    [HttpDelete("children")]
    public async Task<IActionResult> DeleteChildren(long quoteId, long quotationId, CancellationToken ct)
    {
        if (quoteId <= 0 || quotationId <= 0) return BadRequest(new { message = "QuoteId and QuotationId are required." });
        await _service.DeleteChildrenAsync(quoteId, quotationId, ct);
        return NoContent();
    }

    [HttpGet("districts")]
    public async Task<IActionResult> Districts(int stateId, CancellationToken ct)
    {
        if (stateId <= 0) return Ok(Array.Empty<object>());
        await using var db = Connection();
        var rows = await db.QueryAsync(new CommandDefinition($"EXEC [{Schema}].[sp_get_District_byStateId] @p0", new { p0 = stateId }, cancellationToken: ct));
        return Ok(rows.Select(x => new { Value = Text(x, "PK_DistrictId"), Text = Text(x, "DistrictName") }).Where(x => x.Value != ""));
    }

    [HttpGet("building-rate")]
    public async Task<IActionResult> BuildingRate(long buildingTypeId, CancellationToken ct)
    {
        if (buildingTypeId <= 0) return BadRequest(new { message = "Select a category." });
        await using var db = Connection();
        var row = await db.QueryFirstOrDefaultAsync(new CommandDefinition($"EXEC [{Schema}].[sp_get_Fire_Industrial_RiskDiscription_byId] @p0", new { p0 = buildingTypeId }, cancellationToken: ct));
        return Ok(new { rate = Decimal(row, "fire_BuildingRate") });
    }

    private async Task ApplyLookupsAsync(BsusBlusQuotationViewModel model, CancellationToken ct)
    {
        await using var db = Connection();
        var companies = await db.QueryAsync(new CommandDefinition($"EXEC [{Schema}].[SP_Get_Insurance_Company_New]", cancellationToken: ct));
        var clauses = await db.QueryAsync(new CommandDefinition($"EXEC [{Schema}].[sp_getAll_fire_Clauses_master]", commandTimeout: 60, cancellationToken: ct));
        var occupancies = await db.QueryAsync(new CommandDefinition($"EXEC [{Schema}].[sp_get_All_IAR_RiskDiscription_Master]", commandTimeout: 60, cancellationToken: ct));
        var states = await db.QueryAsync(new CommandDefinition("EXEC [dbo].[SelectState]", cancellationToken: ct));

        model.InsuranceCompanies = companies.Select(x => new BsusBlusLookupItem(Text(x, "PK_CompanyID"), Text(x, "CompanyName"))).Where(x => x.Value != "").ToList();
        model.StandardCoverages = clauses.Where(x => AddonId(x) == 0).Select(x => new BsusBlusLookupItem(ClauseId(x), ClauseName(x))).Where(x => x.Value != "" && x.Text != "").ToList();
        model.AdditionalCoverages = clauses.Where(x => AddonId(x) != 0).Select(x => new BsusBlusLookupItem(ClauseId(x), ClauseName(x))).Where(x => x.Value != "" && x.Text != "").ToList();
        model.Occupancies = occupancies.Select(x => new BsusBlusLookupItem(Text(x, "fire_descriptionId"), Text(x, "fire_description"))).Where(x => x.Value != "").ToList();
        model.States = states.Select(x => new BsusBlusLookupItem(Text(x, "PK_StateID"), Text(x, "Statename"))).Where(x => x.Value != "").ToList();
    }

    private SqlConnection Connection() => new(_configuration.GetConnectionString("InsuranceDb") ?? _configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Missing SQL connection string."));
    private int LoginId()
    {
        var id = HttpContext.Session.GetInt32("loginId") ?? HttpContext.Session.GetInt32("LoginId") ?? 0;
        return id > 0 || !int.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out var headerId) ? id : headerId;
    }
    private int LoginType() => int.TryParse(Request.Headers["X-Login-Type"], out var value) ? value : 0;
    private int LocationId()
    {
        var id = HttpContext.Session.GetInt32("LocationID") ?? HttpContext.Session.GetInt32("locationID") ?? HttpContext.Session.GetInt32("locationId") ?? 0;
        return id > 0 || !int.TryParse(Request.Headers["X-Location-Id"].FirstOrDefault(), out var headerId) ? id : headerId;
    }
    private static string NormalizePolicy(string? value) => string.Equals(value, "BLUS", StringComparison.OrdinalIgnoreCase) ? "BLUS" : "BSUS";
    private static string Text(object? row, string name)
    {
        var value = Read(row, name);
        return value is null || value == DBNull.Value ? "" : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    }
    private static int Number(object? row, string name) => int.TryParse(Text(row, name), NumberStyles.Any, CultureInfo.InvariantCulture, out var value) ? value : 0;
    private static long AddonId(object? row) => long.TryParse(Text(row, "fire_AddonId"), NumberStyles.Any, CultureInfo.InvariantCulture, out var value) ? value : 0;
    private static string ClauseId(object? row) => Text(row, "fire_ClauseId");
    private static string ClauseName(object? row) => Text(row, "fire_ClauseName");
    private static decimal Decimal(object? row, string name) => decimal.TryParse(Read(row, name)?.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var value) ? value : 0m;
    private static object? Read(object? row, string name)
    {
        if (row is IDictionary<string, object> dictionary)
        {
            var key = dictionary.Keys.FirstOrDefault(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
            return key == null ? null : dictionary[key];
        }
        return row?.GetType().GetProperties().FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))?.GetValue(row);
    }
}

public sealed class BsusBlusSearchRequest
{
    public string? SearchMode { get; set; }
    public bool CombineFilters { get; set; }
    public int Month { get; set; }
    public int Year { get; set; }
    public string? Name { get; set; }
    public string? GenerateDate { get; set; }
    public int LocationId { get; set; }
    public string? PolicyType { get; set; }
}
