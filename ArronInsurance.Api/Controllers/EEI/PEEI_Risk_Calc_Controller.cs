using ArronInsurance.Api.Peei.DTOs;
using ArronInsurance.Api.Peei.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ArronInsurance.Api.Peei.Controllers;

[ApiController]
[Route("api/peei")]
[Authorize]
[TypeFilter(typeof(PEEI_Risk_Calc_Controller.PeeiExceptionFilter))]   // any failure (even DI / controller creation) comes back as JSON { message }
public class PEEI_Risk_Calc_Controller : ControllerBase
{
    private readonly IPEEI_Risk_Calc_Service _service;
    public PEEI_Risk_Calc_Controller(IPEEI_Risk_Calc_Service service) => _service = service;

    // What the old .aspx read from Session / QueryString, sent by the page as headers.
    private PeeiCaller Caller => new()
    {
        LoginId = HeaderLong("X-Login-Id"),
        LocationId = (int)HeaderLong("X-Location-Id"),
        LoginType = (int)HeaderLong("X-Login-Type"),
        ProductId = (int)HeaderLong("X-Product-Id")
    };

    private long HeaderLong(string name) => long.TryParse(Request.Headers[name].FirstOrDefault(), out var v) ? v : 0;

    private IActionResult Result(PeeiResponse r) => r.Success ? Ok(r) : BadRequest(r);

    /// <summary>Returns the real error text (e.g. "Could not find stored procedure ...") so the page can show why data did not load.</summary>
    private async Task<IActionResult> Run<T>(Func<Task<T>> action)
    {
        try { return Ok(await action()); }
        catch (Exception ex) { return StatusCode(500, new { message = ex.Message }); }
    }

    // ---------- lookups ----------
    [HttpGet("listed-entities")] public Task<IActionResult> ListedEntities() => Run(() => _service.GetListedEntitiesAsync());
    [HttpGet("company-codes")] public Task<IActionResult> CompanyCodes([FromQuery] int entityId) => Run(() => _service.GetCompanyCodesAsync(entityId));
    [HttpGet("insurance-companies")] public Task<IActionResult> InsuranceCompanies() => Run(() => _service.GetInsuranceCompaniesAsync());
    [HttpGet("countries")] public Task<IActionResult> Countries() => Run(() => _service.GetCountriesAsync());
    [HttpGet("states")] public Task<IActionResult> States() => Run(() => _service.GetStatesAsync());
    [HttpGet("districts")] public Task<IActionResult> Districts([FromQuery] int stateId) => Run(() => _service.GetDistrictsAsync(stateId));

    [HttpGet("eq-zone")]
    public Task<IActionResult> EqZone([FromQuery] int countryId, [FromQuery] int stateId, [FromQuery] int districtId, [FromQuery] DateTime? asOn)
        => Run(() => _service.GetEqZoneAsync(countryId, stateId, districtId, asOn));

    [HttpGet("rates")] public Task<IActionResult> Rates([FromQuery] DateTime? asOn) => Run(() => _service.GetRatesAsync(asOn));
    [HttpGet("fire-rate")] public Task<IActionResult> FireRate([FromQuery] string occupancy) => Run(async () => new { rate = await _service.GetFireBaseRateAsync(occupancy ?? "") });
    [HttpGet("addons")] public Task<IActionResult> Addons() => Run(() => _service.GetAddonsAsync());
    [HttpGet("clauses")] public Task<IActionResult> Clauses() => Run(() => _service.GetClausesAsync());

    // ---------- read back a saved quotation ----------
    [HttpGet("quotation")] public Task<IActionResult> Quotation([FromQuery] int quotationId) => Run(() => _service.GetQuotationAsync(quotationId));
    [HttpGet("locations")] public Task<IActionResult> Locations([FromQuery] int quotationId) => Run(() => _service.GetLocationsAsync(quotationId));
    [HttpGet("claims")] public Task<IActionResult> Claims([FromQuery] int quotationId) => Run(() => _service.GetClaimsAsync(quotationId));

    // ---------- quotation: header + locations + claims + add-ons in ONE call ----------
    [HttpPost("quotation/save")]
    public async Task<IActionResult> SaveQuotation([FromBody] PeeiQuotationRequest request)
        => Result(await _service.SaveQuotationAsync(request, Caller));

    [HttpPost("quotation/slip")]
    public async Task<IActionResult> Slip([FromBody] IdRequest request)
        => Result(await _service.GetSlipUrlAsync(request.Id, Caller));

    [HttpPost("quotation/placement-slip")]
    public IActionResult PlacementSlip([FromBody] IdRequest request)
        => BadRequest(new PeeiResponse { Success = false, Message = "Placement Slip is not available on this page yet." });

    // Add To Compare: the page redirects to the url returned here (AddToCompare.html?quoteId=..&quotationId=..)
    [HttpPost("quotation/compare")]
    public async Task<IActionResult> Compare([FromBody] IdRequest request)
        => Result(await _service.GetCompareUrlAsync(request.Id, Caller));

    public class IdRequest { public int Id { get; set; } }

    /// <summary>
    /// Turns ANY unhandled exception raised for this controller (including "Unable to resolve service ...")
    /// into JSON { message }, so the page shows the real reason instead of a bare "HTTP 500".
    /// </summary>
    public class PeeiExceptionFilter : IExceptionFilter
    {
        public void OnException(ExceptionContext context)
        {
            var ex = context.Exception;
            while (ex.InnerException != null && (ex is System.Reflection.TargetInvocationException || ex is AggregateException))
                ex = ex.InnerException;
            context.Result = new ObjectResult(new { message = ex.Message }) { StatusCode = 500 };
            context.ExceptionHandled = true;
        }
    }
}