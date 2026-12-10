using IAR.MVC10.Models.IAR;
using IAR.MVC10.Services.IAR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace IAR.MVC10.Controllers;
[Route("[controller]")]
[Route("api/iar")]
[Authorize]

public sealed class IARController : Controller
{
    private readonly IIARRepository _repository;
    private readonly IIARPremiumService _premium;

    public IARController(
        IIARRepository repository,
        IIARPremiumService premium)
    {
        _repository = repository;
        _premium = premium;
    }

    [HttpGet("PremiumCalc")]
    public async Task<IActionResult> PremiumCalc(
         long? quotationId,
        long? quoteId,
        CancellationToken ct)
    {
        IarPremiumCalcViewModel model;

        if (quotationId.GetValueOrDefault() > 0 &&
            quoteId.GetValueOrDefault() > 0)
        {
            model = await _repository.LoadAsync( 
                quotationId.Value, quoteId.Value, ct);
        }
        else
        {
            model = new IarPremiumCalcViewModel
            {
                InceptionDate = DateTime.Today.ToString("dd/MM/yyyy"),
                ExpiryDate = DateTime.Today.AddDays(364).ToString("dd/MM/yyyy"),
                ProposalInception = DateTime.Today.ToString("dd/MM/yyyy"),
                ProposalExpiry = DateTime.Today.AddDays(364).ToString("dd/MM/yyyy"),
                ServiceTaxRate = 18m
            };
        }

        await _repository.BindLookupsAsync(model, ct);

        if (string.IsNullOrWhiteSpace(model.EntityName) &&
            int.TryParse(model.EntityId, out var entityId) &&
            entityId > 0)
        {
            model.EntityName = model.Entities
                .FirstOrDefault(x => x.Value == model.EntityId)?.Text ?? "";
        }

        if (model.ClaimYears.Count == 0)
        {
            var currentYear = DateTime.Today.Year;
            for (var sy = currentYear - 5; sy < currentYear; sy++)
                model.ClaimYears.Add($"{sy}-{sy + 1}");
        }

        _premium.Recalculate(model);

        return Redirect($"/IAR/PremiumCalc.html?quotationId={model.QuotationId}&quoteId={model.QuoteId}&productId={model.ProductId}");
    }

    [HttpPost("SaveQuotation")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveQuotation(
        IarPremiumCalcViewModel model,
        string? locationsJson,
        string? claimsJson,
        string? companyCodesJson,
        string? addonsJson,
        string? selectedClausesJson,
        string? deductiblesJson,
        CancellationToken ct)
    {
        KeepOnlyExplicitModelErrors();
        NormalizeNullStrings(model);
        ReadClientCollections(model, locationsJson, claimsJson, companyCodesJson, addonsJson, selectedClausesJson, deductiblesJson);

        await _repository.PreparePostbackModelAsync(model, ct);

        ValidateLegacyMinimumRequirements(model);

        if (!ModelState.IsValid)
            return Redirect($"/IAR/PremiumCalc.html?quotationId={model.QuotationId}&quoteId={model.QuoteId}&productId={model.ProductId}&error=validation");

        _premium.Recalculate(model);

        var loginId = HttpContext.Session.GetInt32("loginId") ?? 0;
        var locationId = HttpContext.Session.GetInt32("LocationID") ?? 0;

        model.QuotationId = await _repository.SaveAsync(
            model, loginId, locationId, ct);

        TempData["UniqueNumber"] = model.UniqueNumber;
        TempData["Success"] = string.IsNullOrWhiteSpace(model.UniqueNumber) ? "Quotation successfully saved." : $"Quotation successfully saved. Unique Number: {model.UniqueNumber}";

        return Redirect($"/IAR/PremiumCalc.html?quotationId={model.QuotationId}&quoteId={model.QuoteId}&productId={model.ProductId}&success=1");
    }

    [HttpPost("UpdateQuotation")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateQuotation(
        IarPremiumCalcViewModel model,
        string? locationsJson,
        string? claimsJson,
        string? companyCodesJson,
        string? addonsJson,
        string? selectedClausesJson,
        string? deductiblesJson,
        CancellationToken ct)
    {
        KeepOnlyExplicitModelErrors();
        NormalizeNullStrings(model);
        ReadClientCollections(model, locationsJson, claimsJson, companyCodesJson, addonsJson, selectedClausesJson, deductiblesJson);

        await _repository.PreparePostbackModelAsync(model, ct);

        ValidateLegacyMinimumRequirements(model);

        if (!ModelState.IsValid)
            return Redirect($"/IAR/PremiumCalc.html?quotationId={model.QuotationId}&quoteId={model.QuoteId}&productId={model.ProductId}&error=validation");

        _premium.Recalculate(model);

        var loginId = HttpContext.Session.GetInt32("loginId") ?? 0;
        var locationId = HttpContext.Session.GetInt32("LocationID") ?? 0;

        await _repository.UpdateAsync(
            model, model.QuoteId, model.QuotationId,
            loginId, locationId, ct);

        TempData["UniqueNumber"] = model.UniqueNumber;
        TempData["Success"] = string.IsNullOrWhiteSpace(model.UniqueNumber) ? "Quotation successfully updated." : $"Quotation successfully updated. Unique Number: {model.UniqueNumber}";

        return Redirect($"/IAR/PremiumCalc.html?quotationId={model.QuotationId}&quoteId={model.QuoteId}&productId={model.ProductId}&success=1");
    }

    [HttpGet("Districts")]
    public async Task<IActionResult> Districts(int stateId, CancellationToken ct)
    {
        var model = new IarPremiumCalcViewModel();
        await _repository.LoadDistrictsAsync(model, stateId, ct);

        return Json(model.Districts);
    }

    [HttpGet("CompanyCodes")]
    public async Task<IActionResult> CompanyCodes(int entityId, CancellationToken ct)
    {
        var rows = await _repository.GetCompanyCodesAsync(entityId, ct);

        return Json(rows.Select(x => new
        {
            value = x.Value,
            text = x.Text
        }));
    }

    [HttpGet("LocationRates")]
    public async Task<IActionResult> LocationRates(
        string occupancyId,
        string inceptionDate,
        int countryId,
        int stateId,
        int districtId,
        CancellationToken ct)
    {
        var result = await _repository.GetLocationRatesAsync(
            occupancyId, inceptionDate, countryId, stateId, districtId, ct);

        return Json(result);
    }

    [HttpPost("Calculate")]
    public IActionResult Calculate([FromBody] IarPremiumCalcViewModel model)
    {
        _premium.Recalculate(model);
        return Json(model);
    }

    // Keeps the existing Web Forms Generate Slip flow available during
    // migration instead of replacing it with a non-functional placeholder.
    //[HttpGet]
    //public IActionResult GenerateSlip(long quoteId, long quotationId, int productId)
    //{
    //    if (quoteId <= 0 || quotationId <= 0)
    //        return BadRequest("Please save the quotation first before generating the slip.");

    //    return Redirect(
    //        $"/Fire%20Risk%20Quote/GenerateSlip.aspx?quoteId={quoteId}" +
    //        $"&quotationId={quotationId}&productId={productId}");
    //}

    [HttpGet("GenerateSlip")]
    public IActionResult GenerateSlip(long quoteId, long quotationId, int productId)
    {
        if (quoteId <= 0 || quotationId <= 0)
        {
            return BadRequest(
                "Please save the quotation first before generating the slip.");
        }

        return Redirect($"/IAR/GenerateSlip.html?quoteId={quoteId}&quotationId={quotationId}&productId={productId}");
    }

    // Temporary debugging endpoint: returns the fully populated model for a saved quotation.
    // Usage: /IAR/DebugModel?quotationId=70601&quoteId=70654
    [HttpGet("DebugModel")]
    public async Task<IActionResult> DebugModel(long quotationId, long quoteId, CancellationToken ct)
    {
        if (quotationId <= 0 || quoteId <= 0)
            return BadRequest("Provide quotationId and quoteId");

        var model = await _repository.LoadAsync(quotationId, quoteId, ct);
        if (model == null)
            return NotFound();

        await _repository.BindLookupsAsync(model, ct);

        if (string.IsNullOrWhiteSpace(model.EntityName) &&
            int.TryParse(model.EntityId, out var entityId) && entityId > 0)
        {
            model.EntityName = model.Entities.FirstOrDefault(x => x.Value == model.EntityId)?.Text ?? "";
        }

        if (model.ClaimYears.Count == 0)
        {
            var currentYear = DateTime.Today.Year;
            for (var sy = currentYear - 5; sy < currentYear; sy++)
                model.ClaimYears.Add($"{sy}-{sy + 1}");
        }

        _premium.Recalculate(model);

        return Json(model);
    }

    [HttpGet("AddToCompare")]
    public IActionResult AddToCompare()
    {
        TempData["Info"] = "Add To Compare action is ready.";
        return RedirectToAction(nameof(PremiumCalc));
    }

    [HttpGet("PlacementSlip")]
    public IActionResult PlacementSlip()
    {
        TempData["Info"] = "Placement Slip action is ready.";
        return RedirectToAction(nameof(PremiumCalc));
    }

    [HttpGet("Cancel")]
    public IActionResult Cancel()
    {
        return Redirect("/AdminLogin.html");
    }

    [HttpGet("Error")]
    public IActionResult Error() =>
        Problem("An unexpected error occurred.");


    // =====================================================
    // API endpoints - CGL-style thin API surface
    // Existing MVC/legacy actions above are intentionally kept
    // so current page functionality is not broken.
    // =====================================================

    [HttpGet("/api/iar/premium-calc")]
    public async Task<IActionResult> ApiPremiumCalc(
        long? quotationId,
        long? quoteId,
        CancellationToken ct)
    {
        if (quotationId.GetValueOrDefault() > 0 && quoteId.GetValueOrDefault() > 0)
        {
            var existing = await _repository.LoadAsync(quotationId!.Value, quoteId!.Value, ct);
            if (existing == null)
                return NotFound(new { success = false, message = "Quotation not found." });

            await _repository.BindLookupsAsync(existing, ct);
            _premium.Recalculate(existing);
            return Ok(existing);
        }

        var model = new IarPremiumCalcViewModel
        {
            InceptionDate = DateTime.Today.ToString("dd/MM/yyyy"),
            ExpiryDate = DateTime.Today.AddDays(364).ToString("dd/MM/yyyy"),
            ProposalInception = DateTime.Today.ToString("dd/MM/yyyy"),
            ProposalExpiry = DateTime.Today.AddDays(364).ToString("dd/MM/yyyy"),
            ServiceTaxRate = 18m
        };

        await _repository.BindLookupsAsync(model, ct);
        _premium.Recalculate(model);
        return Ok(model);
    }

    [HttpPost("/api/iar/quotations")]
    public async Task<IActionResult> ApiSaveQuotation(
        [FromBody] JsonElement payload,
        CancellationToken ct)
    {
        if (payload.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return BadRequest(new { success = false, message = "Quotation payload is required." });

        IarPremiumCalcViewModel? model;
        try
        {
            model = JsonSerializer.Deserialize<IarPremiumCalcViewModel>(payload.GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException ex)
        {
            return BadRequest(new { success = false, message = "Invalid quotation payload.", detail = ex.Message });
        }

        if (model == null)
            return BadRequest(new { success = false, message = "Quotation payload is required." });

        NormalizeNullStrings(model);
        ValidateLegacyMinimumRequirements(model);

        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        _premium.Recalculate(model);

        var loginId = GetApiLoginId();
        var locationId = HttpContext.Session.GetInt32("LocationID") ?? 0;

        var quotationId = await _repository.SaveAsync(model, loginId, locationId, ct);

        return Ok(new
        {
            success = true,
            message = "Quotation saved successfully.",
            quoteId = model.QuoteId,
            quotationId,
            uniqueNumber = model.UniqueNumber
        });
    }

    [HttpPut("/api/iar/quotations/{quoteId:long}/{quotationId:long}")]
    public async Task<IActionResult> ApiUpdateQuotation(
        long quoteId,
        long quotationId,
        [FromBody] JsonElement payload,
        CancellationToken ct)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { success = false, message = "Valid quote and quotation IDs are required." });

        if (payload.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return BadRequest(new { success = false, message = "Quotation payload is required." });

        IarPremiumCalcViewModel? model;
        try
        {
            model = JsonSerializer.Deserialize<IarPremiumCalcViewModel>(payload.GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException ex)
        {
            return BadRequest(new { success = false, message = "Invalid quotation payload.", detail = ex.Message });
        }

        if (model == null)
            return BadRequest(new { success = false, message = "Quotation payload is required." });

        model.QuoteId = quoteId;
        model.QuotationId = quotationId;
        NormalizeNullStrings(model);
        ValidateLegacyMinimumRequirements(model);

        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        _premium.Recalculate(model);

        var loginId = GetApiLoginId();
        var locationId = HttpContext.Session.GetInt32("LocationID") ?? 0;
        var savedQuotationId = await _repository.UpdateAsync(
            model, quoteId, quotationId, loginId, locationId, ct);

        return Ok(new
        {
            success = true,
            message = "Quotation updated successfully.",
            quoteId,
            quotationId = savedQuotationId,
            uniqueNumber = model.UniqueNumber
        });
    }

    [HttpGet("/api/iar/districts/{stateId:int}")]
    public async Task<IActionResult> ApiDistricts(int stateId, CancellationToken ct)
    {
        if (stateId <= 0)
            return BadRequest(new { success = false, message = "Invalid state ID." });

        var model = new IarPremiumCalcViewModel();
        await _repository.LoadDistrictsAsync(model, stateId, ct);
        return Ok(model.Districts);
    }

    [HttpGet("/api/iar/company-codes/{entityId:int}")]
    public async Task<IActionResult> ApiCompanyCodes(int entityId, CancellationToken ct)
    {
        if (entityId <= 0)
            return BadRequest(new { success = false, message = "Invalid entity ID." });

        var rows = await _repository.GetCompanyCodesAsync(entityId, ct);
        return Ok(rows.Select(x => new { value = x.Value, text = x.Text }));
    }

    [HttpGet("/api/iar/location-rates")]
    public async Task<IActionResult> ApiLocationRates(
        string occupancyId,
        string inceptionDate,
        int countryId,
        int stateId,
        int districtId,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(occupancyId))
            return BadRequest(new { success = false, message = "Occupancy is required." });

        var result = await _repository.GetLocationRatesAsync(
            occupancyId, inceptionDate, countryId, stateId, districtId, ct);

        return Ok(result);
    }

    [HttpPost("/api/iar/calculate")]
    public IActionResult ApiCalculate([FromBody] IarPremiumCalcViewModel model)
    {
        if (model == null)
            return BadRequest(new { success = false, message = "Calculation payload is required." });

        _premium.Recalculate(model);
        return Ok(model);
    }

    [HttpGet("/api/iar/quotations/{quoteId:long}/{quotationId:long}")]
    public async Task<IActionResult> ApiGetQuotation(
        long quoteId,
        long quotationId,
        CancellationToken ct)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { success = false, message = "Valid quote and quotation IDs are required." });

        var model = await _repository.LoadAsync(quotationId, quoteId, ct);
        if (model == null)
            return NotFound(new { success = false, message = "Quotation not found." });

        await _repository.BindLookupsAsync(model, ct);
        _premium.Recalculate(model);
        return Ok(model);
    }

    [HttpGet("/api/iar/generate-slip")]
    public IActionResult ApiGenerateSlip(long quoteId, long quotationId, int productId = 0)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { success = false, message = "Valid quote and quotation IDs are required." });

        return Ok(new
        {
            success = true,
            quoteId,
            quotationId,
            productId,
            url = $"/GenerateSlip?quoteId={quoteId}&quotationId={quotationId}&productId={productId}"
        });
    }

    private int GetApiLoginId()
    {
        if (int.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out var headerId) && headerId > 0)
            return headerId;

        return HttpContext.Session.GetInt32("loginId")
            ?? HttpContext.Session.GetInt32("LoginId")
            ?? 0;
    }

    private static void ReadClientCollections(
        IarPremiumCalcViewModel model,
        string? locationsJson,
        string? claimsJson,
        string? companyCodesJson,
        string? addonsJson,
        string? selectedClausesJson,
        string? deductiblesJson = null)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        if (!string.IsNullOrWhiteSpace(locationsJson))
        {
            model.Locations =
                JsonSerializer.Deserialize<List<IarLocationViewModel>>(
                    locationsJson, options) ?? [];
        }

        if (!string.IsNullOrWhiteSpace(claimsJson))
        {
            model.Claims =
                JsonSerializer.Deserialize<List<IarClaimExperienceViewModel>>(
                    claimsJson, options) ?? [];
        }

        if (!string.IsNullOrWhiteSpace(companyCodesJson))
        {
            model.CompanyCodes =
                JsonSerializer.Deserialize<List<string>>(
                    companyCodesJson, options) ?? [];
        }

        if (!string.IsNullOrWhiteSpace(addonsJson))
        {
            model.Addons =
                JsonSerializer.Deserialize<List<IarAddonViewModel>>(
                    addonsJson, options) ?? [];
        }

        if (!string.IsNullOrWhiteSpace(selectedClausesJson))
        {
            model.SelectedClauseIds =
                JsonSerializer.Deserialize<List<string>>(
                    selectedClausesJson, options) ?? [];
        }

        if (!string.IsNullOrWhiteSpace(deductiblesJson))
        {
            model.Deductibles =
                JsonSerializer.Deserialize<List<IarDeductibleViewModel>>(
                    deductiblesJson, options) ?? [];
        }

        // Claims are authoritative on the server, just as in the legacy
        // btnSaveClaimDetails_Click handler.
        foreach (var claim in model.Claims)
        {
            claim.Incurred_Claims =
                claim.ClaimPaid + claim.ClaimOutstanding;

            claim.Claims_Ratio =
                claim.Premium_bef_GST > 0
                    ? Math.Round(
                        claim.Incurred_Claims / claim.Premium_bef_GST * 100m, 2)
                    : 0m;
        }
    }

    // Model binding turns empty text boxes into null; the database columns do not allow NULL.
    private static void NormalizeNullStrings(IarPremiumCalcViewModel model)
    {
        foreach (var prop in typeof(IarPremiumCalcViewModel).GetProperties()
                     .Where(x => x.PropertyType == typeof(string) && x.CanRead && x.CanWrite))
        {
            if (prop.GetValue(model) is null)
                prop.SetValue(model, "");
        }
    }

    private void KeepOnlyExplicitModelErrors()
    {
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        nameof(IarPremiumCalcViewModel.Email),
        nameof(IarPremiumCalcViewModel.Mobile),
        nameof(IarPremiumCalcViewModel.SubjectMatter),
        nameof(IarPremiumCalcViewModel.Coverage)
    };

        foreach (var key in ModelState.Keys.Where(k => !keep.Contains(k)).ToList())
            ModelState.Remove(key);
    }

    private void ValidateLegacyMinimumRequirements(
        IarPremiumCalcViewModel model)
    {
        if (string.IsNullOrWhiteSpace(model.InceptionDate))
            ModelState.AddModelError(nameof(model.InceptionDate),
                "Inception Date is required.");

        if (string.IsNullOrWhiteSpace(model.ExpiryDate))
            ModelState.AddModelError(nameof(model.ExpiryDate),
                "Expiry Date is required.");

        if (model.InsuranceCompanyId == "0" ||
            string.IsNullOrWhiteSpace(model.InsuranceCompanyId))
        {
            ModelState.AddModelError(nameof(model.InsuranceCompanyId),
                "Insurance Company is required.");
        }

        if (model.Locations.Count == 0)
            ModelState.AddModelError("", "At least one location is required.");

        if (model.Locations.Count > 25)
            ModelState.AddModelError("", "Maximum 25 locations can be added.");

        foreach (var location in model.Locations)
        {
            if (string.IsNullOrWhiteSpace(location.InsuredName))
                ModelState.AddModelError("", "Insured name is mandatory.");

            if (string.IsNullOrWhiteSpace(location.OccupancyId) ||
                location.OccupancyId == "0")
                ModelState.AddModelError("", "Please select Occupancy.");

            if (string.IsNullOrWhiteSpace(location.State))
                ModelState.AddModelError("", "Please select State.");

            if (string.IsNullOrWhiteSpace(location.District))
                ModelState.AddModelError("", "Please select District.");
        }
    }



    [HttpGet("/api/iar/occupancies")]
    public async Task<IActionResult> ApiOccupancies(CancellationToken ct)
    {
        var model = new IarPremiumCalcViewModel();

        await _repository.BindLookupsAsync(model, ct);

        var occupancies = model.Occupancies
            ?? new List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>();

        var result = occupancies
            .Where(x => !string.IsNullOrWhiteSpace(x.Value))
            .Select(x => new
            {
                value = x.Value,
                text = x.Text
            })
            .ToList();

        return Ok(result);
    }
}


//using IAR.MVC10.Models.IAR;
//using IAR.MVC10.Services.IAR;
//using Microsoft.AspNetCore.Mvc;

//namespace IAR.MVC10.Controllers;

///// <summary>
///// JSON API for the IAR Premium Calculator. Same repository and premium
///// service as the MVC IARController, so behaviour is identical.
///// Base route: /api/iar
///// </summary>
//[ApiController]
//[Route("api/iar")]
//public sealed class IARApiController : ControllerBase
//{
//    private readonly IIARRepository _repository;
//    private readonly IIARPremiumService _premium;

//    public IARApiController(IIARRepository repository, IIARPremiumService premium)
//    {
//        _repository = repository;
//        _premium = premium;
//    }

//    // GET /api/iar/lookups
//    // Dropdown data: entities, insurance companies, occupancies, countries,
//    // states, add-ons and clauses.
//    [HttpGet("lookups")]
//    public async Task<IActionResult> Lookups(CancellationToken ct)
//    {
//        var model = new IarPremiumCalcViewModel();
//        await _repository.BindLookupsAsync(model, ct);

//        return Ok(new
//        {
//            model.Entities,
//            model.InsuranceCompanies,
//            model.Occupancies,
//            model.Countries,
//            model.States,
//            model.Addons,
//            model.StandardClauses,
//            model.AdditionalClauses
//        });
//    }

//    // GET /api/iar/quotation                                  -> new quotation with defaults
//    // GET /api/iar/quotation?quotationId=10&quoteId=5         -> saved quotation
//    [HttpGet("quotation")]
//    public async Task<ActionResult<IarPremiumCalcViewModel>> GetQuotation(
//        [FromQuery] long? quotationId,
//        [FromQuery] long? quoteId,
//        CancellationToken ct)
//    {
//        IarPremiumCalcViewModel model;

//        if (quotationId.GetValueOrDefault() > 0 && quoteId.GetValueOrDefault() > 0)
//        {
//            model = await _repository.LoadAsync(quotationId!.Value, quoteId!.Value, ct);
//        }
//        else
//        {
//            model = new IarPremiumCalcViewModel
//            {
//                InceptionDate = DateTime.Today.ToString("dd/MM/yyyy"),
//                ExpiryDate = DateTime.Today.AddDays(364).ToString("dd/MM/yyyy"),
//                ProposalInception = DateTime.Today.ToString("dd/MM/yyyy"),
//                ProposalExpiry = DateTime.Today.AddDays(364).ToString("dd/MM/yyyy"),
//                ServiceTaxRate = 18m
//            };
//        }

//        await _repository.BindLookupsAsync(model, ct);

//        if (string.IsNullOrWhiteSpace(model.EntityName) &&
//            int.TryParse(model.EntityId, out var entityId) && entityId > 0)
//        {
//            model.EntityName = model.Entities
//                .FirstOrDefault(x => x.Value == model.EntityId)?.Text ?? "";
//        }

//        if (model.ClaimYears.Count == 0)
//        {
//            var currentYear = DateTime.Today.Year;
//            for (var sy = currentYear - 5; sy < currentYear; sy++)
//                model.ClaimYears.Add($"{sy}-{sy + 1}");
//        }

//        _premium.Recalculate(model);
//        return Ok(model);
//    }

//    // POST /api/iar/quotations      body: IarPremiumCalcViewModel (JSON)
//    [HttpPost("quotations")]
//    public async Task<IActionResult> Save(
//        [FromBody] IarPremiumCalcViewModel model,
//        CancellationToken ct)
//    {
//        if (!await PrepareAsync(model, ct))
//            return ValidationProblem(ModelState);

//        _premium.Recalculate(model);

//        var quotationId = await _repository.SaveAsync(
//            model, LoginId(), LocationId(), ct);

//        return Ok(new
//        {
//            message = "Quotation successfully saved.",
//            quotationId,
//            quoteId = model.QuoteId
//        });
//    }

//    // PUT /api/iar/quotations/{quotationId}/{quoteId}      body: IarPremiumCalcViewModel (JSON)
//    [HttpPut("quotations/{quotationId:long}/{quoteId:long}")]
//    public async Task<IActionResult> Update(
//        long quotationId,
//        long quoteId,
//        [FromBody] IarPremiumCalcViewModel model,
//        CancellationToken ct)
//    {
//        model.QuotationId = quotationId;
//        model.QuoteId = quoteId;

//        if (!await PrepareAsync(model, ct))
//            return ValidationProblem(ModelState);

//        _premium.Recalculate(model);

//        await _repository.UpdateAsync(
//            model, quoteId, quotationId, LoginId(), LocationId(), ct);

//        return Ok(new
//        {
//            message = "Quotation successfully updated.",
//            quotationId,
//            quoteId
//        });
//    }

//    // POST /api/iar/calculate      body: IarPremiumCalcViewModel -> same model with premiums recalculated
//    [HttpPost("calculate")]
//    public ActionResult<IarPremiumCalcViewModel> Calculate(
//        [FromBody] IarPremiumCalcViewModel model)
//    {
//        _premium.Recalculate(model);
//        return Ok(model);
//    }

//    // GET /api/iar/districts?stateId=1
//    [HttpGet("districts")]
//    public async Task<IActionResult> Districts([FromQuery] int stateId, CancellationToken ct)
//    {
//        var model = new IarPremiumCalcViewModel();
//        await _repository.LoadDistrictsAsync(model, stateId, ct);
//        return Ok(model.Districts);
//    }

//    // GET /api/iar/company-codes?entityId=8
//    [HttpGet("company-codes")]
//    public async Task<IActionResult> CompanyCodes([FromQuery] int entityId, CancellationToken ct)
//    {
//        var rows = await _repository.GetCompanyCodesAsync(entityId, ct);
//        return Ok(rows.Select(x => new { value = x.Value, text = x.Text }));
//    }

//    // GET /api/iar/location-rates?occupancyId=1&inceptionDate=29/09/2026&countryId=1&stateId=1&districtId=927
//    [HttpGet("location-rates")]
//    public async Task<IActionResult> LocationRates(
//        [FromQuery] string occupancyId,
//        [FromQuery] string inceptionDate,
//        [FromQuery] int countryId,
//        [FromQuery] int stateId,
//        [FromQuery] int districtId,
//        CancellationToken ct)
//    {
//        var result = await _repository.GetLocationRatesAsync(
//            occupancyId, inceptionDate, countryId, stateId, districtId, ct);

//        return Ok(result);
//    }

//    // GET /api/iar/generate-slip?quoteId=5&quotationId=10&productId=1
//    // Returns the legacy Generate Slip URL (the slip page is still Web Forms).
//    [HttpGet("generate-slip")]
//    public IActionResult GenerateSlip(
//        [FromQuery] long quoteId,
//        [FromQuery] long quotationId,
//        [FromQuery] int productId)
//    {
//        if (quoteId <= 0 || quotationId <= 0)
//            return BadRequest(new { message = "Please save the quotation first before generating the slip." });

//        return Ok(new
//        {
//            url = $"/Fire%20Risk%20Quote/GenerateSlip.aspx?quoteId={quoteId}" +
//                  $"&quotationId={quotationId}&productId={productId}"
//        });
//    }

//    // ---------------------------------------------------------------- helpers

//    private long LoginId() => HttpContext.Session.GetInt32("loginId") ?? 0;
//    private int LocationId() => HttpContext.Session.GetInt32("LocationID") ?? 0;

//    private async Task<bool> PrepareAsync(IarPremiumCalcViewModel model, CancellationToken ct)
//    {
//        NormalizeNullStrings(model);
//        RecalculateClaims(model);

//        await _repository.PreparePostbackModelAsync(model, ct);

//        ValidateLegacyMinimumRequirements(model);
//        return ModelState.IsValid;
//    }

//    // Empty strings can arrive as null; the database columns do not allow NULL.
//    private static void NormalizeNullStrings(IarPremiumCalcViewModel model)
//    {
//        foreach (var prop in typeof(IarPremiumCalcViewModel).GetProperties()
//                     .Where(x => x.PropertyType == typeof(string) && x.CanRead && x.CanWrite))
//        {
//            if (prop.GetValue(model) is null)
//                prop.SetValue(model, "");
//        }

//        foreach (var x in model.Locations)
//        {
//            x.LocationName ??= "";
//            x.InsuredName ??= "";
//            x.Address ??= "";
//            x.Occupancy ??= "";
//            x.EQZone ??= "";
//            x.BuildingDescription ??= "";
//            x.PnMDescription ??= "";
//            x.FFFDescription ??= "";
//            x.StockDescription ??= "";
//            x.OtherDescription ??= "";
//            x.MBDDescription ??= "";
//            x.FLOPDescription ??= "";
//            x.MLOPDescription ??= "";
//        }
//    }

//    // Claims are authoritative on the server, as in the legacy btnSaveClaimDetails_Click.
//    private static void RecalculateClaims(IarPremiumCalcViewModel model)
//    {
//        foreach (var claim in model.Claims)
//        {
//            claim.Incurred_Claims = claim.ClaimPaid + claim.ClaimOutstanding;
//            claim.Claims_Ratio = claim.Premium_bef_GST > 0
//                ? Math.Round(claim.Incurred_Claims / claim.Premium_bef_GST * 100m, 2)
//                : 0m;
//        }
//    }

//    private void ValidateLegacyMinimumRequirements(IarPremiumCalcViewModel model)
//    {
//        if (string.IsNullOrWhiteSpace(model.InceptionDate))
//            ModelState.AddModelError(nameof(model.InceptionDate), "Inception Date is required.");

//        if (string.IsNullOrWhiteSpace(model.ExpiryDate))
//            ModelState.AddModelError(nameof(model.ExpiryDate), "Expiry Date is required.");

//        if (model.InsuranceCompanyId == "0" || string.IsNullOrWhiteSpace(model.InsuranceCompanyId))
//            ModelState.AddModelError(nameof(model.InsuranceCompanyId), "Insurance Company is required.");

//        if (model.Locations.Count == 0)
//            ModelState.AddModelError("Locations", "At least one location is required.");

//        if (model.Locations.Count > 25)
//            ModelState.AddModelError("Locations", "Maximum 25 locations can be added.");

//        foreach (var location in model.Locations)
//        {
//            if (string.IsNullOrWhiteSpace(location.InsuredName))
//                ModelState.AddModelError("Locations", "Insured name is mandatory.");

//            if (string.IsNullOrWhiteSpace(location.OccupancyId) || location.OccupancyId == "0")
//                ModelState.AddModelError("Locations", "Please select Occupancy.");

//            if (string.IsNullOrWhiteSpace(location.State))
//                ModelState.AddModelError("Locations", "Please select State.");

//            if (string.IsNullOrWhiteSpace(location.District))
//                ModelState.AddModelError("Locations", "Please select District.");
//        }
//    }
//}