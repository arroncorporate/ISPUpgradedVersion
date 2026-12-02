using ArronInsurance.Api.Crime.DTOs;
using ArronInsurance.Api.Services.Crime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ArronInsurance.Api.Crime.Controllers;

/// <summary>
/// Crime Master page (Crime_Risk_Calc_Master.html).
/// Same route "api/crime" is shared with Crime_GenerateSlip_Controller - an endpoint must exist in ONE of the two only
/// (otherwise ASP.NET Core throws AmbiguousMatchException). This controller owns:
///   listed-entities, company-codes, coverage-master, quotation, locations, quotation/save, quotation/slip.
/// No premium / rate / claim endpoints (not part of the Crime RFQ).
/// </summary>
[ApiController]
[Route("api/crime")]
[Authorize]
[TypeFilter(typeof(Crime_Risk_Calc_Controller.CrimeExceptionFilter))]   // any failure (even DI / controller creation) comes back as JSON { message }
public class Crime_Risk_Calc_Controller : ControllerBase
{
    private readonly ICrime_Risk_Calc_Service _service;
    public Crime_Risk_Calc_Controller(ICrime_Risk_Calc_Service service) => _service = service;

    // What the old .aspx read from Session / QueryString, sent by the page as headers (see Common/Crime_Common.js).
    private CrimeCaller Caller => new()
    {
        LoginId = HeaderLong("X-Login-Id"),
        LocationId = (int)HeaderLong("X-Location-Id"),
        LoginType = (int)HeaderLong("X-Login-Type"),
        ProductId = (int)HeaderLong("X-Product-Id")
    };

    private long HeaderLong(string name) => long.TryParse(Request.Headers[name].FirstOrDefault(), out var v) ? v : 0;

    private IActionResult Result(CrimeResponse r) => r.Success ? Ok(r) : BadRequest(r);

    /// <summary>Returns the real error text (e.g. "Could not find stored procedure ...") so the page can show why data did not load.</summary>
    private async Task<IActionResult> Run<T>(Func<Task<T>> action)
    {
        try { return Ok(await action()); }
        catch (Exception ex) { return StatusCode(500, new { message = ex.Message }); }
    }

    // ---------- lookups ----------
    /// <summary>Client Information : Entity dropdown -> [{ id, listedEntity }]</summary>
    [HttpGet("listed-entities")]
    public Task<IActionResult> ListedEntities() => Run(() => _service.GetListedEntitiesAsync());

    /// <summary>Client Information : companies of the selected entity -> [{ id (CoCode), companyName }]</summary>
    [HttpGet("company-codes")]
    public Task<IActionResult> CompanyCodes([FromQuery] int entityId) => Run(() => _service.GetCompanyCodesAsync(entityId));

    /// <summary>Coverage bullets of the RFQ (main bullets + sub-points) -> [{ id, parentId, name, isDefault }]</summary>
    [HttpGet("coverage-master")]
    public Task<IActionResult> CoverageMaster() => Run(() => _service.GetCoverageMasterAsync());

    // ---------- read back a saved quotation (edit mode) ----------
    [HttpGet("quotation")]
    public Task<IActionResult> Quotation([FromQuery] long quotationId) => Run(() => _service.GetQuotationAsync(quotationId));

    /// <summary>Locations of a quotation, each with its annexure rows and note.</summary>
    [HttpGet("locations")]
    public Task<IActionResult> Locations([FromQuery] long quotationId) => Run(() => _service.GetLocationsAsync(quotationId));

    // ---------- quotation: header + policy + coverage + notes + locations (with annexure) in ONE call ----------
    [HttpPost("quotation/save")]
    public async Task<IActionResult> SaveQuotation([FromBody] CrimeQuotationRequest request)
        => Result(await _service.SaveQuotationAsync(request, Caller));

    /// <summary>Generate Slip button on the Master page: marks / validates the quotation and returns the slip page url.</summary>
    [HttpPost("quotation/slip")]
    public async Task<IActionResult> Slip([FromBody] IdRequest request)
        => Result(await _service.GetSlipUrlAsync(request.Id, Caller));

    public class IdRequest { public long Id { get; set; } }

    /// <summary>
    /// Turns ANY unhandled exception raised for this controller (including "Unable to resolve service ...")
    /// into JSON { message }, so the page shows the real reason instead of a bare "HTTP 500".
    /// </summary>
    public class CrimeExceptionFilter : IExceptionFilter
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