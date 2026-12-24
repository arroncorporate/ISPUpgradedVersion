using IAR.MVC10.Services.BSUSBLUS;
using Microsoft.AspNetCore.Mvc;

namespace IAR.MVC10.Controllers.BSUSBLUS;

/// <summary>Excel / Word / PDF download of the Generate Slip page.</summary>
[ApiController]
[Route("api/bsus-blus/slip")]
public sealed class BsusBlusSlipExportController : ControllerBase
{
    private readonly IBsusBlusService _service;
    public BsusBlusSlipExportController(IBsusBlusService service) => _service = service;

    [HttpGet("ExportExcel")]
    public Task<IActionResult> Excel(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
        => Export(quoteId, quotationId, productId, "xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", BsusBlusSlipExportDesign.BuildExcel, ct);

    [HttpGet("ExportWord")]
    public Task<IActionResult> Word(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
        => Export(quoteId, quotationId, productId, "doc", "application/msword", BsusBlusSlipExportDesign.BuildWord, ct);

    [HttpGet("ExportPdf")]
    public Task<IActionResult> Pdf(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
        => Export(quoteId, quotationId, productId, "pdf", "application/pdf", BsusBlusSlipExportDesign.BuildPdf, ct);

    private async Task<IActionResult> Export(long quoteId, long quotationId, int productId, string extension, string contentType,
        Func<IAR.MVC10.Models.BSUSBLUS.BsusBlusQuotationViewModel, byte[]> build, CancellationToken ct)
    {
        if (quoteId <= 0 || quotationId <= 0) return BadRequest(new { message = "QuoteId and QuotationId are required." });
        var type = productId == 64 ? "BLUS" : "BSUS";
        var model = await _service.GetSlipAsync(quoteId, quotationId, type, ct);
        if (model is null) return NotFound(new { message = "No saved quotation was found for this slip." });
        return File(build(model), contentType, $"{type}_QuoteSlip_{quoteId}_{quotationId}.{extension}");
    }
}
