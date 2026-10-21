using IAR.MVC10.Services.Engineering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers
{
    // Legacy page entry points. The list page itself is the static
    // /Engineering/engineering-above-quotation.html and loads its data through
    // EngineeringAboveRiskQuotationApiController. No Razor views / TempData are used.
    [Route("[controller]")]
    [Authorize]
    public sealed class EngineeringAboveRiskQuotationController : Controller
    {
        private readonly IEngineeringAboveRiskQuotationService _service;

        private const int DefaultProductId = 70;

        public EngineeringAboveRiskQuotationController(IEngineeringAboveRiskQuotationService service)
        {
            _service = service;
        }

        [HttpGet]
        [HttpGet("Index")]
        public IActionResult Index(int? info = DefaultProductId)
        {
            var productId = info.GetValueOrDefault(DefaultProductId);
            return Redirect($"/Engineering/engineering-above-quotation.html?Info={productId}");
        }

        [HttpGet("Edit/{quoteId:long}")]
        public async Task<IActionResult> Edit(long quoteId, int? productId, bool status = true, CancellationToken ct = default)
        {
            if (quoteId <= 0)
                return BadRequest("Invalid quotation.");

            var pid = productId.GetValueOrDefault(DefaultProductId);
            var quotationId = await _service.GetLatestQuotationIdAsync(quoteId, status, ct);
            if (!quotationId.HasValue)
                return Redirect($"/Engineering/engineering-above-quotation.html?Info={pid}&error=" +
                                Uri.EscapeDataString("This quotation has no saved details yet - open it in Premium Calculation and save first."));

            return Redirect($"/Engineering/premium-calc.html?Info={pid}&quoteId={quoteId}&quotationId={quotationId.Value}&productId={pid}");
        }

        [HttpGet("Slip/{quoteId:long}")]
        public async Task<IActionResult> Slip(long quoteId, int? productId, bool status = true, CancellationToken ct = default)
        {
            if (quoteId <= 0)
                return BadRequest("Please save the quotation first before generating the slip.");

            var pid = productId.GetValueOrDefault(DefaultProductId);
            var quotationId = await _service.GetLatestQuotationIdAsync(quoteId, status, ct);
            if (!quotationId.HasValue)
                return BadRequest("Quotation has no saved details yet - open it in Premium Calculation and save first.");

            return Redirect($"/Engineering/generate-slip.html?quoteId={quoteId}&quotationId={quotationId.Value}&productId={pid}");
        }
    }
}
