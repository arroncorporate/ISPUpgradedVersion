using IAR.MVC10.Models.Engineering;
using IAR.MVC10.Services.Engineering;
using iTextSharp.text.log;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
namespace IAR.MVC10.Controllers;

[Route("[controller]")]
[Authorize]
public sealed class EngineeringAboveRiskController : Controller
{
    private readonly IEngineeringAboveRiskService _service;
    private readonly ILogger<EngineeringAboveRiskController> _logger;

    public EngineeringAboveRiskController(IEngineeringAboveRiskService service, ILogger<EngineeringAboveRiskController> logger)
    {
        _service = service;
        _logger = logger;
    }

    [HttpGet("")]
    [HttpGet("Index")]
    public async Task<IActionResult> Index(long quoteId = 0, long quotationId = 0, int productId = 0, CancellationToken ct = default)
    {
        return Redirect("/Engineering/premium-calc.html?quoteId=" + quoteId + "&quotationId=" + quotationId + "&productId=" + productId);
    }

    // Master data used by the HTML calculator; values come from the same stored procedures/tables as the legacy ASPX page.
    //[HttpGet("FormLookups")]
    //public async Task<IActionResult> FormLookups(CancellationToken ct = default)
    //{
    //    var model = await _service.LoadAsync(0, 0, 0, ct);
    //    return Ok(new
    //    {
    //        entities = model.Entities.Select(x => new { id = x.Value, name = x.Text }),
    //        insuranceCompanies = model.InsuranceCompanies.Select(x => new { id = x.Value, name = x.Text }),
    //        addons = model.Addons,
    //        clauses = model.Clauses,
    //        deductibles = model.Deductibles,
    //        specialConditions = model.SpecialConditions,
    //        exclusions = model.Exclusions,
    //        occupancies = model.Occupancies.Select(x => new { id = x.Value, name = x.Text }),
    //        // FIX: states were never returned, so the State / District dropdowns stayed empty.
    //        states = model.States.Select(x => new { id = x.Value, name = x.Text })
    //    });
    //}


    //[HttpGet("FormLookups")]
    //public async Task<IActionResult> FormLookups(
    //    CancellationToken ct = default)
    //{
    //    try
    //    {
    //        var model = await _service.LoadAsync(0, 0, 0, ct);

    //        return Ok(new
    //        {
    //            entities = model.Entities.Select(x => new
    //            {
    //                id = x.Value,
    //                name = x.Text
    //            }),
    //            insuranceCompanies = model.InsuranceCompanies.Select(x => new
    //            {
    //                id = x.Value,
    //                name = x.Text
    //            }),
    //            addons = model.Addons,
    //            clauses = model.Clauses,
    //            deductibles = model.Deductibles,
    //            specialConditions = model.SpecialConditions,
    //            exclusions = model.Exclusions,
    //            occupancies = model.Occupancies.Select(x => new
    //            {
    //                id = x.Value,
    //                name = x.Text
    //            }),
    //            states = model.States.Select(x => new
    //            {
    //                id = x.Value,
    //                name = x.Text
    //            })
    //        });
    //    }
    //    catch (Exception ex)
    //    {
    //        HttpContext.RequestServices
    //            .GetRequiredService<
    //                ILogger<EngineeringAboveRiskController>>()
    //            .LogError(
    //                ex,
    //                "EAR FormLookups failed. TraceId: {TraceId}",
    //                HttpContext.TraceIdentifier);

    //        return Problem(
    //            title: "Unable to load EAR form lookups.",
    //            statusCode: StatusCodes.Status500InternalServerError);
    //    }
    //}


    [HttpGet("FormLookups")]
    public async Task<IActionResult> FormLookups(
        CancellationToken ct = default)
    {
        try
        {
            var model = await _service.LoadFormLookupsAsync(ct);

            return Ok(new
            {
                entities = model.Entities.Select(x => new
                {
                    id = x.Value,
                    name = x.Text
                }),
                insuranceCompanies = model.InsuranceCompanies.Select(x => new
                {
                    id = x.Value,
                    name = x.Text
                }),
                addons = model.Addons,
                clauses = model.Clauses,
                deductibles = model.Deductibles,
                specialConditions = model.SpecialConditions,
                exclusions = model.Exclusions,
                occupancies = model.Occupancies.Select(x => new
                {
                    id = x.Value,
                    name = x.Text
                }),
                states = model.States.Select(x => new
                {
                    id = x.Value,
                    name = x.Text
                })
            });
        }
        catch (Exception ex)
        {

            HttpContext.RequestServices
         .GetRequiredService<ILogger<EngineeringAboveRiskController>>()
         .LogError(
             ex,
             "EAR FormLookups failed. TraceId: {TraceId}",
             HttpContext.TraceIdentifier);

            return Problem(
                title: "Unable to load EAR form lookups.",
                statusCode: StatusCodes.Status500InternalServerError);

        }
    }

    [HttpGet("States")]
    public async Task<IActionResult> States(
        CancellationToken ct = default)
    {
        try
        {
            var states = await _service.GetStatesAsync(ct);

            return Ok(states.Select(x => new
            {
                id = x.Value,
                name = x.Text
            }));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "EAR States lookup failed");

            return Problem(
                title: "Unable to load states.",
                statusCode: 500);
        }
    }



    //// FIX: explicit State lookup used by the HTML page (fallback if FormLookups has no states).
    //[HttpGet("States")]
    //public async Task<IActionResult> States(CancellationToken ct = default)
    //{
    //    var model = await _service.LoadAsync(0, 0, 0, ct);
    //    return Ok(model.States.Select(x => new { id = x.Value, name = x.Text }));
    //}

    // NEW: loads a saved quotation so the HTML page can open it in Edit / Update mode.
    [HttpGet("Quotation")]
    public async Task<IActionResult> Quotation(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
        => Ok(await _service.LoadAsync(quoteId, quotationId, productId, ct));

    [HttpGet("CompanyCodes")]
    public async Task<IActionResult> CompanyCodes(int entityId, CancellationToken ct = default)
        => Ok(await _service.GetCompanyCodesAsync(entityId, ct));

    [HttpGet("Districts")]
    public async Task<IActionResult> Districts(int stateId, CancellationToken ct = default)
        => Ok(await _service.GetDistrictsAsync(stateId, ct));

    [HttpGet("LocationRates")]
    public async Task<IActionResult> LocationRates(
        string? occupancy, int stateId, int districtId, string? inceptionDate, int policyMonths = 12, CancellationToken ct = default)
        => Ok(await _service.GetLocationRatesAsync(occupancy ?? string.Empty, stateId, districtId, inceptionDate, policyMonths, ct));

    [HttpPost("Calculate")]
    public IActionResult Calculate([FromBody] EARCalculationRequest request)
        => Ok(_service.Calculate(request));

    [HttpPost("SaveLocation")]
    public IActionResult SaveLocation([FromBody] EARLocationRequest request)
        => Ok(_service.CalculateLocation(request.Location));

    [HttpPost("DeleteLocation")]
    public IActionResult DeleteLocation([FromBody] EARLocationRequest request)
        => Ok(new { success = true, locationNo = request.Location.LocationNo });

    // Header/quotation persistence is intentionally routed through the service so the
    // existing EAR stored procedures can be wired without putting database logic in the MVC controller.
    [HttpPost("Save")]
    public async Task<IActionResult> Save([FromBody] EngineeringAboveRiskViewModel model, CancellationToken ct = default)
        => Ok(await _service.SaveAsync(model, GetLoginId(), GetLocationId(), ct));

    [HttpPost("Update")]
    public async Task<IActionResult> Update([FromBody] EngineeringAboveRiskViewModel model, CancellationToken ct = default)
        => Ok(await _service.UpdateAsync(model, GetLoginId(), GetLocationId(), ct));

    // The app logs in through JWT/sessionStorage and never fills the ASP.NET Session, so the
    // logged-in user must come from the X-Login-Id / X-Location-Id headers (same as the list page).
    // Reading Session only meant every quotation was saved with LoginID 0 and never appeared
    // in the list, which is filtered by the real login id.
    private int GetLoginId()
    {
        var id = HttpContext.Session.GetInt32("loginId") ?? HttpContext.Session.GetInt32("LoginId") ?? 0;
        if (id <= 0) int.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out id);
        return id;
    }

    private int GetLocationId()
    {
        var id = HttpContext.Session.GetInt32("LocationID") ?? 0;
        if (id <= 0) int.TryParse(Request.Headers["X-Location-Id"].FirstOrDefault(), out id);
        return id;
    }


    // Mirrors IARController.GenerateSlip: validates the ids, then redirects to the
    // slip page, passing quoteId / quotationId / productId through unchanged.
    [HttpGet("GenerateSlip")]
    public IActionResult GenerateSlip(long quoteId, long quotationId, int productId)
    {
        if (quoteId <= 0 || quotationId <= 0)
        {
            return BadRequest(
                "Please save the quotation first before generating the slip.");
        }


        return RedirectToAction(
            "Index",
            "EngineeringAboveGenerateSlip",
            new
            {
                quoteId = quoteId,
                quotationId = quotationId,
                productId = productId
            });
    }
}
