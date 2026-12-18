using IAR.MVC10.Models.Utilities;
using IAR.MVC10.Repositories.Utilities;
using IAR.MVC10.Services.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IAR.MVC10.Controllers.Utilities;

[ApiController]
[Route("api/utilities-industrial")]
[Authorize]
public sealed class UtilitiesIndustrialController : ControllerBase
{
    private const int MaxLocations = 25;

    private readonly IUtilitiesIndustrialRepository _repository;
    private readonly IUtilitiesIndustrialService _service;

    public UtilitiesIndustrialController(
        IUtilitiesIndustrialRepository repository,
        IUtilitiesIndustrialService service)
    {
        _repository = repository;
        _service = service;
    }

    [HttpGet("premium-calc")]
    public async Task<IActionResult> GetPremiumCalc(
        long quotationId = 0, long quoteId = 0, int productId = 0,
        CancellationToken ct = default)
    {
        try
        {
            UtilitiesIndustrialPremiumCalcViewModel model;
            if (quotationId > 0 && quoteId > 0)
            {
                var loaded = await _repository.LoadAsync(quotationId, quoteId, ct);
                if (loaded is null)
                    return NotFound(new { message = "Utilities quotation was not found." });
                model = loaded;
            }
            else
            {
                var today = DateTime.Today;
                model = new UtilitiesIndustrialPremiumCalcViewModel
                {
                    ProductId = productId,
                    InceptionDate = today.ToString("yyyy-MM-dd"),
                    ExpiryDate = today.AddDays(364).ToString("yyyy-MM-dd"),
                    ClientDob = "",
                    ServiceTaxRate = 18m
                };
            }

            if (productId > 0 && model.ProductId <= 0) model.ProductId = productId;
            await _service.PrepareAsync(model, ct);
            return Ok(model);
        }
        catch (Exception ex)
        {
            // Return the actual server-side cause as JSON so the page can show the failing query/SP.
            return Problem(
                title: "Unable to load Utilities quotation.",
                detail: ex.GetBaseException().Message,
                statusCode: 500);
        }
    }

    /// <summary>State -> district dropdown of the location form. Returns [{ value, text }].</summary>
    [HttpGet("districts")]
    public async Task<IActionResult> Districts(int stateId, CancellationToken ct)
    {
        if (stateId <= 0) return Ok(Array.Empty<UtilitiesLookupItem>());
        return Ok(await _repository.GetDistrictsAsync(stateId, ct));
    }

    /// <summary>Risk rate (%) for the occupancy chosen in the location form. Returns { rate }.</summary>
    [HttpGet("building-rate")]
    public async Task<IActionResult> BuildingRate(long buildingTypeId, CancellationToken ct)
    {
        if (buildingTypeId <= 0) return BadRequest(new { message = "Select an occupancy." });
        return Ok(new { rate = await _repository.GetBuildingRateAsync(buildingTypeId, ct) });
    }

    [HttpPost("save")]
    public async Task<IActionResult> Save([FromBody] UtilitiesIndustrialPremiumCalcViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        Normalize(model);
        var error = Validate(model);
        if (error is not null) return BadRequest(new { message = error });

        _service.Recalculate(model);
        var loginId = HttpContext.Session.GetInt32("loginId") ?? 0;
        if (loginId == 0 && int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var headerLoginId))
            loginId = headerLoginId;
        var locationId = HttpContext.Session.GetInt32("LocationID") ?? 0;
        try
        {
            var quotationId = await _service.SaveAsync(model, loginId, locationId, ct);
            return Ok(new
            {
                success = true,
                quotationId,
                quoteId = model.QuoteId,
                productId = model.ProductId,
                uniqueNumber = model.UniqueNumber,
                redirectUrl = $"/Utilities/PremiumCalc.html?quotationId={quotationId}&quoteId={model.QuoteId}&productId={model.ProductId}&success=1"
            });
        }
        catch (Exception ex)
        {
            return Problem(title: "Utilities quotation could not be saved.", detail: ex.Message, statusCode: 500);
        }
    }

    [HttpPost("update")]
    public async Task<IActionResult> Update([FromBody] UtilitiesIndustrialPremiumCalcViewModel model, CancellationToken ct)
    {
        if (model.QuotationId <= 0 || model.QuoteId <= 0)
            return BadRequest(new { message = "QuotationId and QuoteId are required to update an existing quotation." });
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        Normalize(model);
        var error = Validate(model);
        if (error is not null) return BadRequest(new { message = error });

        _service.Recalculate(model);
        var loginId = HttpContext.Session.GetInt32("loginId")
            ?? (int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var headerLoginId) ? headerLoginId : 0);
        var locationId = HttpContext.Session.GetInt32("LocationID") ?? 0;
        try
        {
            await _service.UpdateAsync(model, loginId, locationId, ct);
            var uniqueNumber = model.UniqueNumber;
            if (string.IsNullOrWhiteSpace(uniqueNumber))
                uniqueNumber = (await _repository.LoadAsync(model.QuotationId, model.QuoteId, ct))?.UniqueNumber ?? "";
            return Ok(new
            {
                success = true,
                quotationId = model.QuotationId,
                quoteId = model.QuoteId,
                productId = model.ProductId,
                uniqueNumber,
                redirectUrl = $"/Utilities/PremiumCalc.html?quotationId={model.QuotationId}&quoteId={model.QuoteId}&productId={model.ProductId}&success=1"
            });
        }
        catch (Exception ex)
        {
            return Problem(title: "Utilities quotation could not be updated.", detail: ex.Message, statusCode: 500);
        }
    }

    private static void Normalize(UtilitiesIndustrialPremiumCalcViewModel model)
    {
        model.InsuredName = model.InsuredName?.Trim() ?? "";
        model.EntityName = model.EntityName?.Trim() ?? "";
        model.SelectedCompanyCodes = model.SelectedCompanyCodes?.Trim() ?? "";
        model.Email = model.Email?.Trim() ?? "";
        model.Mobile = new string((model.Mobile ?? "").Where(char.IsDigit).ToArray());
        model.SpecialConditions = model.SpecialConditions?.Trim() ?? "";
        model.Notes = model.Notes?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(model.Coverage)) model.Coverage = model.CoverageDetails ?? "";
        if (string.IsNullOrWhiteSpace(model.ProposalPolicyInceptionDate)) model.ProposalPolicyInceptionDate = model.InceptionDate ?? "";
        if (string.IsNullOrWhiteSpace(model.ProposalPolicyExpiryDate)) model.ProposalPolicyExpiryDate = model.ExpiryDate ?? "";
        model.ExtraDescriptions ??= [];
        model.Addons ??= [];
        model.Claims ??= [];
        model.Locations ??= [];
        foreach (var l in model.Locations)
        {
            l.InsuredName = l.InsuredName?.Trim() ?? "";
            l.Zone = l.Zone?.Trim() ?? "";
        }
    }

    /// <summary>Server-side mirror of the browser validation (never trust the client alone).</summary>
    private static string? Validate(UtilitiesIndustrialPremiumCalcViewModel m)
    {
        if (string.IsNullOrWhiteSpace(m.InsuredName)) return "Insured Name is required.";
        if (!System.Text.RegularExpressions.Regex.IsMatch(m.Email, @"^[^\s@]+@[^\s@]+\.[^\s@]+$"))
            return "Please enter a valid Email Address.";
        if (!System.Text.RegularExpressions.Regex.IsMatch(m.Mobile, @"^[6-9]\d{9}$"))
            return "Please enter a valid 10-digit Mobile Number starting with 6-9.";
        if (m.InsuranceCompanyId <= 0) return "Please select an Insurance Company.";
        if (m.Locations.Count == 0) return "Add at least one location.";
        if (m.Locations.Count > MaxLocations) return $"Maximum {MaxLocations} locations can be added.";

        for (var i = 0; i < m.Locations.Count; i++)
        {
            var l = m.Locations[i];
            var n = i + 1;
            if (string.IsNullOrWhiteSpace(l.InsuredName)) return $"Location {n}: Company Name is required.";
            if (l.OccupancyId <= 0) return $"Location {n}: Occupancy is required.";
            if (l.StateId <= 0) return $"Location {n}: State is required.";
            if (l.DistrictId <= 0) return $"Location {n}: District is required.";
            if (string.IsNullOrWhiteSpace(l.Zone)) return $"Location {n}: EQ Zone is required.";
        }
        foreach (var c in m.Claims)
            if (string.IsNullOrWhiteSpace(c.CompanyName) || string.IsNullOrWhiteSpace(c.LineOfBusiness))
                return "Every claim row needs a Company Name and Line of Business.";
        return null;
    }
}
