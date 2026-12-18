using IAR.MVC10.Services.CAR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers;

/// <summary>
/// Legacy MVC entry points for the CAR Above quotation list page.
/// The actual list UI is the static /CAR/car-above-quotation.html which loads
/// its data through <see cref="CarAboveRiskQuotationApiController"/>.
/// This controller only provides server-side redirect helpers so that any
/// existing bookmarks or email links (e.g. /CarAboveRiskQuotation/Edit/123)
/// still resolve correctly.
/// </summary>
[Route("[controller]")]
[Authorize]
public sealed class CarAboveRiskQuotationController : Controller
{
    private readonly ICarAboveRiskQuotationService _service;

    /// <summary>Default ProductID for CAR Above Risk (QueryString ?Info=9 in the legacy ASPX).</summary>
    private const int DefaultProductId = 9;

    public CarAboveRiskQuotationController(ICarAboveRiskQuotationService service)
    {
        _service = service;
    }

    // ── GET /CarAboveRiskQuotation
    // ── GET /CarAboveRiskQuotation/Index ─────────────────────────────────────

    [HttpGet]
    [HttpGet("Index")]
    public IActionResult Index(int? info = DefaultProductId)
    {
        var productId = info.GetValueOrDefault(DefaultProductId);
        return Redirect($"/CAR/car-above-quotation.html?Info={productId}");
    }

    // ── GET /CarAboveRiskQuotation/Edit/{quoteId} ─────────────────────────────

    /// <summary>
    /// Resolves the latest QuotationID for the given QuoteID then redirects to the
    /// CAR Above premium calculation page (equivalent to CAR_Above_Risk_Calc_Master.aspx).
    /// </summary>
    [HttpGet("Edit/{quoteId:long}")]
    public async Task<IActionResult> Edit(
        long quoteId,
        int? productId,
        bool status = true,
        CancellationToken ct = default)
    {
        if (quoteId <= 0)
            return BadRequest("Invalid quotation.");

        var pid = productId.GetValueOrDefault(DefaultProductId);
        var quotationId = await _service.GetLatestQuotationIdAsync(quoteId, status, ct);
        if (!quotationId.HasValue)
            return Redirect($"/CAR/car-above-quotation.html?Info={pid}&error=" +
                            Uri.EscapeDataString("This quotation has no saved details yet - open it in Premium Calculation and save first."));

        return Redirect($"/CAR/car-calc.html?Info={pid}&quoteId={quoteId}&quotationId={quotationId.Value}");
    }

    // ── GET /CarAboveRiskQuotation/Slip/{quoteId} ─────────────────────────────

    /// <summary>
    /// Resolves the latest QuotationID and redirects to the CAR Above generate-slip page
    /// (equivalent to Print_Above_CAR_Risk_Calc_Master.aspx).
    /// </summary>
    [HttpGet("Slip/{quoteId:long}")]
    public async Task<IActionResult> Slip(
        long quoteId,
        int? productId,
        bool status = true,
        CancellationToken ct = default)
    {
        if (quoteId <= 0)
            return BadRequest("Please save the quotation first before generating the slip.");

        var pid = productId.GetValueOrDefault(DefaultProductId);
        var quotationId = await _service.GetLatestQuotationIdAsync(quoteId, status, ct);
        if (!quotationId.HasValue)
            return BadRequest("Quotation has no saved details yet - open it in Premium Calculation and save first.");

        return Redirect($"/CAR/car-generate-slip.html?Info={pid}&quoteId={quoteId}&quotationId={quotationId.Value}");
    }
}