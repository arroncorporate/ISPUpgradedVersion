using ArronInsurance.Api.Peei.DTOs;
using ArronInsurance.Api.Peei.Services;
using ClosedXML.Excel;                                   // NuGet: ClosedXML
using DocumentFormat.OpenXml;                            // comes with ClosedXML
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Globalization;
using MD = MigraDoc.DocumentObjectModel;                 // NuGet: PDFsharp-MigraDoc (6.x)
using MDR = MigraDoc.Rendering;
using MDT = MigraDoc.DocumentObjectModel.Tables;

namespace ArronInsurance.Api.Peei.Controllers;

/// <summary>
/// View-quotation-list page + Generate Slip page.
/// IMPORTANT: lookups (countries, states, rates, addons, clauses ...) and quotation/save belong to
/// PEEI_Risk_Calc_Controller on the same "api/peei" route. They must NOT be repeated here,
/// otherwise ASP.NET Core throws AmbiguousMatchException (HTTP 500) for every one of them.
/// </summary>
[ApiController]
[Authorize]
[Route("api/peei")]
[TypeFilter(typeof(PEEIGenerateSlip_Controller.PeeiSlipExceptionFilter))]
public class PEEIGenerateSlip_Controller : ControllerBase
{
    private readonly IPEEIGenerateSlip_Service _service;
    private readonly IConfiguration _config;
    public PEEIGenerateSlip_Controller(IPEEIGenerateSlip_Service service, IConfiguration config)
    {
        _service = service;
        _config = config;
    }

    private IActionResult Result(PeeiResponse r) => r.Success ? Ok(r) : BadRequest(r);

    /// <summary>Returns the real error text so the page can show why data did not load.</summary>
    private async Task<IActionResult> Run<T>(Func<Task<T>> action)
    {
        try { return Ok(await action()); }
        catch (Exception ex) { return StatusCode(500, new { message = ex.Message }); }
    }

    // ---------- View page (quotation list) ----------
    //[HttpGet("quotations")]
    //public Task<IActionResult> Quotations() => Run(() => _service.GetQuoteListAsync());


    [HttpGet("quotations")]
    public Task<IActionResult> Quotations()
    {
        // Rights (Super Admin = all, Admin = own branch, others = own records) are applied in the stored procedure.
        if (!long.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out var loginId) || loginId <= 0)
            return Task.FromResult<IActionResult>(BadRequest(new { message = "A valid X-Login-Id header is required." }));

        return Run(() => _service.GetQuoteListAsync(loginId));
    }

    [HttpGet("quotation-id")]
    public Task<IActionResult> QuotationId([FromQuery] long quoteId)
        => Run(async () => new { quoteId, quotationId = await _service.GetQuotationIdAsync(quoteId) });

    [HttpPost("quotation/delete")]
    public async Task<IActionResult> DeleteQuotation([FromBody] IdRequest request)
        => Result(await _service.DeleteQuoteAsync(request.Id));

    // ---------- Generate Slip page ----------
    [HttpGet("slip")]
    public Task<IActionResult> SlipData([FromQuery] long quoteId, [FromQuery] long quotationId)
        => Run(() => _service.GetSlipAsync(quoteId, quotationId));

    // ---------- Add To Compare page: insurer responses for this PEEI RFQ ----------
    // Shape matches the IAR comparison API: { success, data: [ { companyId, responseId, premiumInclGst, capacity, overallRemark, details[] } ] }
    [HttpGet("rfq-comparison")]
    public async Task<IActionResult> RfqComparison([FromQuery] long quoteId, [FromQuery] long quotationId)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { success = false, message = "quoteId and quotationId are required." });
        try { return Ok(new { success = true, data = await _service.GetRfqComparisonAsync(quoteId, quotationId) }); }
        catch (ArgumentException ex) { return BadRequest(new { success = false, message = ex.Message }); }
        catch (Exception ex) { return StatusCode(500, new { success = false, message = ex.Message }); }
    }

    // ---------- Send Mail popup: group / email search (same as CGL /api/cgl/email-recipients) ----------
    [HttpGet("email-recipients")]
    public async Task<IActionResult> EmailRecipients([FromQuery] string? searchTerm)
    {
        try { return Ok(await _service.SearchEmailRecipientsAsync(searchTerm ?? "")); }
        catch (ArgumentException ex) { return BadRequest(new { success = false, message = ex.Message }); }
        catch (Exception ex) { return StatusCode(500, new { message = ex.Message }); }
    }

    // ---------- Excel / Word / PDF downloads ----------
    private async Task<IActionResult> Export(PeeiSlipActionRequest request, Func<PeeiSlipDto, byte[]> build, string contentType, string ext)
    {
        if (request == null || request.QuoteId <= 0 || request.QuotationId <= 0)
            return BadRequest(new { message = "Quote id / quotation id is missing." });

        var slip = await _service.GetSlipAsync(request.QuoteId, request.QuotationId);
        var bytes = build(slip);
        return File(bytes, contentType, $"PEEI_GenerateSlip_{PeeiSlipFmt.FileKey(slip, request.QuoteId)}.{ext}");
    }

    [HttpPost("slip/excel")]
    public Task<IActionResult> SlipExcel([FromBody] PeeiSlipActionRequest request)
        => Export(request, PeeiSlipExcel.Build, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "xlsx");

    [HttpPost("slip/word")]
    public Task<IActionResult> SlipWord([FromBody] PeeiSlipActionRequest request)
        => Export(request, PeeiSlipWord.Build, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "docx");

    [HttpPost("slip/pdf")]
    public Task<IActionResult> SlipPdf([FromBody] PeeiSlipActionRequest request)
        => Export(request, PeeiSlipPdf.Build, "application/pdf", "pdf");

    // ---------- Send Mail (Excel and/or PDF attached) ----------
    // SMTP settings come from appsettings.json -> "Smtp" section (see the sample at the bottom of this file).
    [HttpPost("slip/mail")]
    public async Task<IActionResult> SlipMail([FromBody] PeeiSlipMailPost request)
    {
        if (request == null || request.QuoteId <= 0 || request.QuotationId <= 0)
            return BadRequest(new PeeiResponse { Success = false, Message = "Quote id / quotation id is missing." });

        var toList = SplitAddresses(request.To);
        if (toList.Count == 0)
            return BadRequest(new PeeiResponse { Success = false, Message = "Recipient email is required." });
        var ccList = SplitAddresses(request.Cc);

        var smtp = _config.GetSection("Smtp");
        var host = smtp["Host"];
        // accepts both "FromEmail"/"From" and "Username"/"UserName" key names
        var from = smtp["FromEmail"] ?? smtp["From"] ?? smtp["Username"] ?? smtp["UserName"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            return BadRequest(new PeeiResponse
            {
                Success = false,
                Message = "SMTP is not configured. Add an \"Smtp\" section (Host, Port, Username, Password, FromEmail) to appsettings.json."
            });

        var port = int.TryParse(smtp["Port"], out var p) ? p : 25;
        // EnableSsl is optional: if not set, it is ON for the usual secure ports (587 / 465)
        var enableSsl = bool.TryParse(smtp["EnableSsl"], out var ssl) ? ssl : (port == 587 || port == 465);
        var user = smtp["Username"] ?? smtp["UserName"];
        var pass = smtp["Password"];
        var fromName = smtp["FromName"];

        try
        {
            var slip = await _service.GetSlipAsync(request.QuoteId, request.QuotationId);

            using var msg = new System.Net.Mail.MailMessage
            {
                From = string.IsNullOrWhiteSpace(fromName)
                    ? new System.Net.Mail.MailAddress(from)
                    : new System.Net.Mail.MailAddress(from, fromName),
                Subject = string.IsNullOrWhiteSpace(request.Subject)
                    ? "Policy Electronic Equipment Insurance(PEEI) - Quotation"
                    : request.Subject!.Trim(),
                Body = request.Body ?? "",
                IsBodyHtml = false
            };
            foreach (var a in toList) msg.To.Add(a);
            foreach (var a in ccList) msg.CC.Add(a);

            if (request.AttachExcel)
            {
                msg.Attachments.Add(new System.Net.Mail.Attachment(
                    new MemoryStream(PeeiSlipExcel.Build(slip)),
                    $"PEEI_GenerateSlip_{PeeiSlipFmt.FileKey(slip, request.QuoteId)}.xlsx",
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
            }
            if (request.AttachPdf)
            {
                msg.Attachments.Add(new System.Net.Mail.Attachment(
                    new MemoryStream(PeeiSlipPdf.Build(slip)),
                    $"PEEI_GenerateSlip_{PeeiSlipFmt.FileKey(slip, request.QuoteId)}.pdf",
                    "application/pdf"));
            }

            using var client = new System.Net.Mail.SmtpClient(host, port) { EnableSsl = enableSsl };
            if (!string.IsNullOrWhiteSpace(user))
                client.Credentials = new System.Net.NetworkCredential(user, pass);
            else
                client.UseDefaultCredentials = true;

            await client.SendMailAsync(msg);
            return Ok(new PeeiResponse { Success = true, Message = "Mail sent successfully." });
        }
        catch (System.Net.Mail.SmtpException ex)
        {
            var detail = ex.InnerException != null ? ex.Message + " " + ex.InnerException.Message : ex.Message;
            return BadRequest(new PeeiResponse { Success = false, Message = "SMTP error: " + detail });
        }
        catch (FormatException ex)
        {
            return BadRequest(new PeeiResponse { Success = false, Message = "Invalid email address: " + ex.Message });
        }
    }

    private static List<string> SplitAddresses(string? text)
        => (text ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>Body sent by the Send Mail popup on the Generate Slip page.</summary>
    public class PeeiSlipMailPost
    {
        public long QuoteId { get; set; }
        public long QuotationId { get; set; }
        public string? To { get; set; }
        public string? Cc { get; set; }
        public string? Subject { get; set; }
        public string? Body { get; set; }
        public bool AttachExcel { get; set; }
        public bool AttachPdf { get; set; }
    }

    public class IdRequest { public int Id { get; set; } }

    /// <summary>Any unhandled exception for this controller comes back as JSON { message }.</summary>
    public class PeeiSlipExceptionFilter : IExceptionFilter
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

// =====================  Slip file builders (Excel / Word / PDF)  =====================
// Layout, colours and wording are copied from the old PEEIGenerateSlip.aspx.cs exports
// (BuildExcelExport / btnWord_Click / BuildPdfExport) so the three downloads look the same as before.
// All data comes from PeeiSlipDto (the same data the Generate Slip page shows) - no DB access here.

/// <summary>Small helpers shared by the Excel / Word / PDF builders.</summary>
internal static class PeeiSlipFmt
{
    public static string Title(PeeiSlipDto s) =>
        "REQUEST FOR QUOTE FOR RENEWAL OF PEEI (ALL RISKS) POLICY FOR " + (s.InsuredName ?? "") +
        (string.IsNullOrWhiteSpace(s.QuoteNumber) ? "" : " - " + s.QuoteNumber.Trim());

    /// <summary>File-name part: the quote number when there is one, otherwise the quote id.</summary>
    public static string FileKey(PeeiSlipDto s, long quoteId)
    {
        var key = new string((s.QuoteNumber ?? "").Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').ToArray());
        return key.Length > 0 ? key : quoteId.ToString(CultureInfo.InvariantCulture);
    }

    public static string Clean(string? t) => (t ?? "").Replace("\r\n", "\n").Replace("\r", "\n");

    /// <summary>Parses "12,34,567" / "1,234.567" / "0" (the strings the service already formatted).</summary>
    public static bool TryNum(string? t, out decimal d) =>
        decimal.TryParse((t ?? "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out d);
}

/// <summary>.xlsx - 3 sheets exactly like the old page: "RFQ-PEEI", "PEEI Annexure 1", "PEEI Claim exp." (NuGet: ClosedXML).</summary>
internal static class PeeiSlipExcel
{
    private static readonly XLColor HeadBg = XLColor.FromHtml("#C9D8F0");   // light blue title / section bar
    private static readonly XLColor Black = XLColor.Black;

    public static byte[] Build(PeeiSlipDto s)
    {
        using var wb = new XLWorkbook();
        BuildRfq(wb, s);
        BuildAnnexure(wb, s);
        BuildClaims(wb, s);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ---------- helpers ----------
    private static int Lines(string? t, int charsPerLine)
    {
        if (string.IsNullOrEmpty(t)) return 1;
        return t.Replace("\r", "").Split('\n').Sum(l => Math.Max(1, (int)Math.Ceiling(l.Length / (double)charsPerLine)));
    }

    private static double H(int lines, double min = 16) => Math.Max(min, 13.5 * lines);

    private static IXLWorksheet NewSheet(XLWorkbook wb, string name, bool landscape, params double[] widths)
    {
        var ws = wb.Worksheets.Add(name);
        ws.ShowGridLines = false;
        ws.Style.Font.FontName = "Arial";
        ws.Style.Font.FontSize = 10;
        for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
        ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
        ws.PageSetup.PageOrientation = landscape ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
        ws.PageSetup.FitToPages(1, 0);
        return ws;
    }

    /// <summary>Thin black border around and inside the range (the old XlBorder).</summary>
    private static void Box(IXLRange rg)
    {
        rg.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        rg.Style.Border.OutsideBorderColor = Black;
        rg.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        rg.Style.Border.InsideBorderColor = Black;
    }

    private static void Box(IXLWorksheet ws, int r, int c1, int c2) => Box(ws.Range(r, c1, r, c2));

    private static void Look(IXLRange rg, bool bold = false, XLColor? fill = null,
        XLAlignmentHorizontalValues h = XLAlignmentHorizontalValues.Left,
        XLAlignmentVerticalValues v = XLAlignmentVerticalValues.Top,
        bool wrap = false, double size = 10)
    {
        rg.Style.Font.Bold = bold;
        rg.Style.Font.FontSize = size;
        rg.Style.Font.FontColor = Black;
        if (fill != null) rg.Style.Fill.BackgroundColor = fill;
        rg.Style.Alignment.Horizontal = h;
        rg.Style.Alignment.Vertical = v;
        rg.Style.Alignment.WrapText = wrap;
    }

    /// <summary>Empty row with only the left / right edge - keeps the table visually connected (as the old export).</summary>
    private static void Gap(IXLWorksheet ws, int r)
    {
        ws.Cell(r, 1).Style.Border.LeftBorder = XLBorderStyleValues.Thin;
        ws.Cell(r, 1).Style.Border.LeftBorderColor = Black;
        ws.Cell(r, 3).Style.Border.RightBorder = XLBorderStyleValues.Thin;
        ws.Cell(r, 3).Style.Border.RightBorderColor = Black;
        ws.Row(r).Height = 16;
    }

    // ---------- SHEET 1 : RFQ-PEEI ----------
    private static void BuildRfq(XLWorkbook wb, PeeiSlipDto s)
    {
        var ws = NewSheet(wb, "RFQ-PEEI", false, 8, 38, 60);
        int r = 1;

        // title (light blue, bold, centred, merged A-C)
        var title = PeeiSlipFmt.Title(s);
        var tr = ws.Range(r, 1, r, 3);
        tr.Merge();
        ws.Cell(r, 1).Value = title;
        Look(tr, bold: true, fill: HeadBg, h: XLAlignmentHorizontalValues.Center, v: XLAlignmentVerticalValues.Center, wrap: true, size: 11);
        ws.Row(r).Height = H(Lines(title, 85), 20);
        r++;

        ws.Cell(r, 3).Value = "Values in INR.";
        Look(ws.Range(r, 3, r, 3), bold: true, v: XLAlignmentVerticalValues.Center);
        Box(ws, r, 3, 3);
        ws.Row(r).Height = 16;
        r++;

        string[] hdr = { "S.No.", "Particulars", "Description" };
        for (int i = 0; i < 3; i++) ws.Cell(r, i + 1).Value = hdr[i];
        Look(ws.Range(r, 1, r, 3), bold: true, v: XLAlignmentVerticalValues.Center);
        Box(ws, r, 1, 3);
        ws.Row(r).Height = 16;
        r++;

        var rows = new (int No, string Label, string Value)[]
        {
            (1, "Quote Number",            s.QuoteNumber ?? ""),
            (2, "Name of Insured:",        s.InsuredName ?? ""),
            (3, "Address",                 s.Address ?? ""),
            (4, "Additional Insured",      "NA"),
            (5, "Occupancy",               string.Join("\n", s.Occupancy ?? new List<string>())),
            (6, "Type of Policy",          s.PolicyType ?? ""),
            (7, "Policy Period",           s.PolicyPeriod ?? ""),
            (8, "Subject Matter Insured",  s.SubjectMatter ?? ""),
            (9, "Coverage",                PeeiSlipFmt.Clean(s.Coverage)),
        };
        foreach (var x in rows)
        {
            ws.Cell(r, 1).Value = x.No;
            ws.Cell(r, 2).Value = x.Label;
            ws.Cell(r, 3).Value = x.Value;
            Look(ws.Range(r, 1, r, 1), bold: true, h: XLAlignmentHorizontalValues.Center);
            Look(ws.Range(r, 2, r, 2), bold: true, wrap: true);
            Look(ws.Range(r, 3, r, 3), wrap: true);
            Box(ws, r, 1, 3);
            ws.Row(r).Height = H(Math.Max(Lines(x.Value, 62), Lines(x.Label, 36)));
            r++;
        }

        // 9 - Sum insured (header row, then value row right aligned in column C)
        ws.Cell(r, 1).Value = 10;
        ws.Cell(r, 2).Value = "Sum Insured (Bifurcation in Annexure 1)";
        ws.Cell(r, 3).Value = "Values in INR.";
        Look(ws.Range(r, 1, r, 3), bold: true, v: XLAlignmentVerticalValues.Center);
        ws.Cell(r, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Cell(r, 2).Style.Alignment.WrapText = true;
        Box(ws, r, 1, 3);
        ws.Row(r).Height = 16;
        r++;

        ws.Range(r, 1, r, 2).Merge();
        if (PeeiSlipFmt.TryNum(s.SumInsured, out var si)) ws.Cell(r, 3).Value = si; else ws.Cell(r, 3).Value = s.SumInsured ?? "";
        ws.Cell(r, 3).Style.NumberFormat.Format = "#,##0.00";
        Look(ws.Range(r, 1, r, 3), bold: true, h: XLAlignmentHorizontalValues.Right, v: XLAlignmentVerticalValues.Center);
        Box(ws, r, 1, 3);
        ws.Row(r).Height = 16;
        r++;

        Gap(ws, r); r++;

        // section bar: no | title (B:C merged, or B | C)
        void Bar(int no, string left, string? right = null)
        {
            ws.Cell(r, 1).Value = no;
            if (right == null)
            {
                ws.Range(r, 2, r, 3).Merge();
                ws.Cell(r, 2).Value = left;
            }
            else
            {
                ws.Cell(r, 2).Value = left;
                ws.Cell(r, 3).Value = right;
            }
            Look(ws.Range(r, 1, r, 3), bold: true, fill: HeadBg, v: XLAlignmentVerticalValues.Center);
            ws.Cell(r, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            Box(ws, r, 1, 3);
            ws.Row(r).Height = 16;
            r++;
        }

        // one text line under a bar (B:C merged)
        void Item(string text)
        {
            ws.Range(r, 2, r, 3).Merge();
            ws.Cell(r, 2).Value = text;
            Look(ws.Range(r, 2, r, 3), wrap: true);
            Box(ws, r, 1, 3);
            ws.Row(r).Height = H(Lines(text, 95));
            r++;
        }

        // Add on covers / Clauses / Deductible / Special conditions / Note are written ONLY when data comes.
        // Section numbers stay consecutive (10, 11, 12 ...) even when a section is left out.
        int secNo = 10, shown = 0;
        void GapIfNeeded() { if (shown > 0) { Gap(ws, r); r++; } shown++; }

        // Add on covers
        var addons = (s.Addons ?? new List<PeeiSlipAddonDto>())
            .Where(a => a != null && (!string.IsNullOrWhiteSpace(a.AddonName) || !string.IsNullOrWhiteSpace(a.AddonValue))).ToList();
        if (addons.Count > 0)
        {
            GapIfNeeded();
            Bar(secNo++, "ADD ON COVER:", "Values");
            foreach (var a in addons)
            {
                ws.Cell(r, 2).Value = a.AddonName ?? "";
                if (PeeiSlipFmt.TryNum(a.AddonValue, out var av))
                {
                    ws.Cell(r, 3).Value = av;
                    ws.Cell(r, 3).Style.NumberFormat.Format = "#,##0";
                }
                else ws.Cell(r, 3).Value = a.AddonValue ?? "";
                Look(ws.Range(r, 2, r, 3), wrap: true);
                Box(ws, r, 1, 3);
                ws.Row(r).Height = H(Math.Max(Lines(a.AddonName, 36), Lines(a.AddonValue, 62)));
                r++;
            }
        }

        // Clauses
        var clauses = (s.Clauses ?? new List<string>()).Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        if (clauses.Count > 0)
        {
            GapIfNeeded();
            Bar(secNo++, "Clauses");
            foreach (var c in clauses) Item(c);
        }

        // Deductible (labels bold, values normal)
        if (!string.IsNullOrWhiteSpace(s.TheftDeductible) || !string.IsNullOrWhiteSpace(s.OtherClaimsDeductible))
        {
            GapIfNeeded();
            Bar(secNo++, "Deductible");
            ws.Range(r, 2, r, 3).Merge();
            var theft = " " + (s.TheftDeductible ?? "");
            var other = " " + (s.OtherClaimsDeductible ?? "");
            Look(ws.Range(r, 2, r, 3), wrap: true);
            Box(ws, r, 1, 3);
            var rt = ws.Cell(r, 2).CreateRichText();
            rt.AddText("Theft Deductible").SetBold(true);
            rt.AddText(theft).SetBold(false);
            rt.AddText("\nOther Claims Deductible").SetBold(true);
            rt.AddText(other).SetBold(false);
            ws.Row(r).Height = H(Lines("Theft Deductible" + theft, 95) + Lines("Other Claims Deductible" + other, 95), 30);
            r++;
        }

        // Special conditions
        var special = (s.SpecialConditions ?? new List<string>()).Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        if (special.Count > 0)
        {
            GapIfNeeded();
            Bar(secNo++, "Special Conditions");
            foreach (var c in special) Item("\u2022 " + c);
        }

        // Note
        var notes = (s.Notes ?? new List<string>()).Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        if (notes.Count > 0)
        {
            GapIfNeeded();
            Bar(secNo++, "Note");
            foreach (var c in notes) Item("\u2022 " + c);
        }
    }

    // ---------- SHEET 2 : PEEI Annexure 1 ----------
    private static void BuildAnnexure(XLWorkbook wb, PeeiSlipDto s)
    {
        var ws = NewSheet(wb, "PEEI Annexure 1", true, 8, 22, 28, 22, 16, 20, 16, 16, 16);
        int r = 1;

        var tr = ws.Range(r, 1, r, 9);
        tr.Merge();
        ws.Cell(r, 1).Value = "PEEI ANNEXURE 1 - Location Wise Sum Insured";
        Look(tr, bold: true, fill: HeadBg, h: XLAlignmentHorizontalValues.Center, v: XLAlignmentVerticalValues.Center, size: 11);
        Box(tr);
        ws.Row(r).Height = 20;
        r++;

        string[] head = { "Sr. No.", "Company Name", "Address", "Current Asset Location", "Sum Insured", "Unit Details", "Installation Date", "Serial Number", "Manufacturing Year" };
        for (int i = 0; i < head.Length; i++)
        {
            ws.Cell(r, i + 1).Value = head[i];
            Look(ws.Range(r, i + 1, r, i + 1), bold: true, wrap: true,
                h: (i == 0 || i == 4) ? XLAlignmentHorizontalValues.Center : XLAlignmentHorizontalValues.Left,
                v: XLAlignmentVerticalValues.Center);
        }
        Box(ws, r, 1, 9);
        ws.Row(r).Height = 24;
        r++;

        foreach (var a in s.Annexure ?? new List<PeeiSlipAnnexRowDto>())
        {
            ws.Cell(r, 1).Value = a.SrNo;
            ws.Cell(r, 2).Value = a.CompanyName ?? "";
            ws.Cell(r, 3).Value = a.Address ?? "";
            ws.Cell(r, 4).Value = a.CurrentAssetLocation ?? "";
            if (PeeiSlipFmt.TryNum(a.SumInsured, out var v)) ws.Cell(r, 5).Value = v; else ws.Cell(r, 5).Value = a.SumInsured ?? "";
            ws.Cell(r, 5).Style.NumberFormat.Format = "#,##0";
            ws.Cell(r, 6).Value = a.UnitDetails ?? "";
            ws.Cell(r, 7).Value = a.InstallationDate ?? "";
            ws.Cell(r, 8).Value = a.SerialNumber ?? "";
            ws.Cell(r, 9).Value = a.ManufacturingYear ?? "";
            for (int c = 1; c <= 9; c++)
                Look(ws.Range(r, c, r, c), wrap: true,
                    h: (c == 1 || c == 5) ? XLAlignmentHorizontalValues.Center : XLAlignmentHorizontalValues.Left);
            Box(ws, r, 1, 9);
            ws.Row(r).Height = H(new[] { Lines(a.CompanyName, 20), Lines(a.Address, 26), Lines(a.CurrentAssetLocation, 20), Lines(a.UnitDetails, 18) }.Max());
            r++;
        }

        // grand total
        ws.Range(r, 1, r, 4).Merge();
        ws.Cell(r, 1).Value = "TOTAL";
        Look(ws.Range(r, 1, r, 4), bold: true, fill: HeadBg, h: XLAlignmentHorizontalValues.Right);
        if (PeeiSlipFmt.TryNum(s.AnnexureTotal, out var tot)) ws.Cell(r, 5).Value = tot; else ws.Cell(r, 5).Value = s.AnnexureTotal ?? "";
        ws.Cell(r, 5).Style.NumberFormat.Format = "#,##0";
        Look(ws.Range(r, 5, r, 5), bold: true, h: XLAlignmentHorizontalValues.Center);
        Box(ws, r, 1, 9);
        ws.Row(r).Height = 18;
    }

    // ---------- SHEET 3 : PEEI Claim exp. ----------
    private static void BuildClaims(XLWorkbook wb, PeeiSlipDto s)
    {
        var ws = NewSheet(wb, "PEEI Claim exp.", false, 12, 16, 16, 12, 28);
        int r = 1;

        var tr = ws.Range(r, 1, r, 5);
        tr.Merge();
        ws.Cell(r, 1).Value = "CLAIMS EXPERIENCE";
        Look(tr, bold: true, fill: HeadBg, h: XLAlignmentHorizontalValues.Center, v: XLAlignmentVerticalValues.Center, size: 12);
        Box(tr);
        ws.Row(r).Height = 22;
        r++;

        foreach (var card in s.ClaimCards ?? new List<PeeiSlipClaimCardDto>())
        {
            // company name bar
            var nr = ws.Range(r, 1, r, 5);
            nr.Merge();
            ws.Cell(r, 1).Value = card.CompanyName ?? "";
            Look(nr, bold: true, fill: HeadBg, v: XLAlignmentVerticalValues.Center);
            Box(nr);
            ws.Row(r).Height = 16;
            r++;

            // column headers
            string[] hd = { "Year", "Premium\nbef. GST", "Incurred\nclaims", "Claims\nRatio", "Incident" };
            for (int c = 0; c < 5; c++)
            {
                ws.Cell(r, c + 1).Value = hd[c];
                Look(ws.Range(r, c + 1, r, c + 1), bold: true, wrap: true, v: XLAlignmentVerticalValues.Center,
                    h: (c == 0 || c == 4) ? XLAlignmentHorizontalValues.Left : XLAlignmentHorizontalValues.Right);
            }
            Box(ws, r, 1, 5);
            ws.Row(r).Height = 28;
            r++;

            // data rows (the service adds the TOTAL row last; here it is rebuilt with SUM formulas like the old export)
            int first = r;
            foreach (var row in card.Rows.Where(x => !x.IsTotal))
            {
                ws.Cell(r, 1).Value = row.Year ?? "";
                PeeiSlipFmt.TryNum(row.Premium, out var p);
                PeeiSlipFmt.TryNum(row.Incurred, out var c2);
                ws.Cell(r, 2).Value = p;
                ws.Cell(r, 3).Value = c2;
                ws.Cell(r, 4).FormulaA1 = $"IFERROR(C{r}/B{r},0)";
                ws.Cell(r, 5).Value = row.Remark ?? "";
                ws.Range(r, 2, r, 3).Style.NumberFormat.Format = "#,##0.000";
                ws.Cell(r, 4).Style.NumberFormat.Format = "0%";
                Look(ws.Range(r, 1, r, 1), v: XLAlignmentVerticalValues.Center);
                Look(ws.Range(r, 2, r, 4), h: XLAlignmentHorizontalValues.Right, v: XLAlignmentVerticalValues.Center);
                Look(ws.Range(r, 5, r, 5), wrap: true, v: XLAlignmentVerticalValues.Center);
                ws.Cell(r, 2).Style.NumberFormat.Format = "#,##0.000";
                ws.Cell(r, 3).Style.NumberFormat.Format = "#,##0.000";
                ws.Cell(r, 4).Style.NumberFormat.Format = "0%";
                Box(ws, r, 1, 5);
                ws.Row(r).Height = H(Lines(row.Remark, 28));
                r++;
            }
            int last = r - 1;

            // TOTAL row
            ws.Cell(r, 1).Value = "TOTAL";
            if (last >= first)
            {
                ws.Cell(r, 2).FormulaA1 = $"SUM(B{first}:B{last})";
                ws.Cell(r, 3).FormulaA1 = $"SUM(C{first}:C{last})";
            }
            ws.Cell(r, 4).FormulaA1 = $"IFERROR(C{r}/B{r},0)";
            Look(ws.Range(r, 1, r, 1), bold: true, v: XLAlignmentVerticalValues.Center);
            Look(ws.Range(r, 2, r, 4), bold: true, h: XLAlignmentHorizontalValues.Right, v: XLAlignmentVerticalValues.Center);
            Look(ws.Range(r, 5, r, 5), bold: true);
            ws.Cell(r, 2).Style.NumberFormat.Format = "#,##0.000";
            ws.Cell(r, 3).Style.NumberFormat.Format = "#,##0.000";
            ws.Cell(r, 4).Style.NumberFormat.Format = "0%";
            Box(ws, r, 1, 5);
            ws.Row(r).Height = 16;
            r++;

            r++;   // blank spacer between companies
        }
    }
}

// =====================  Shared slip layout (Word + PDF)  =====================
// Copies the on-screen Generate Slip page (see Generate_Slip.pdf): each section is a card with a
// pale-blue bar, a blue number badge and a blue title; RFQ rows with dividers; bordered Annexure table;
// claim cards two per row; Add-on table; 3-column clause grid; pale boxes for deductible / conditions / note.
// Word and PDF both draw from this one model, so the two files always look the same.

internal sealed class SlipRun { public string Text = ""; public bool Bold; public string? Color; public double? Size; }

internal sealed class SlipCell
{
    public int Span = 1;
    public List<SlipRun> Runs = new();
    public string? Fill;
    public char Align = 'L';          // L / C / R
    public double Indent;             // left indent (pt)
    public double Size = 8.5;         // default font size (pt)
    public string? BL, BR, BT, BB;    // border colours (hex), null = no border
}

internal sealed class SlipRow
{
    public double Height;             // pt, 0 = auto
    public bool Exact;                // exact height (thin spacer rows)
    public int KeepWith;              // keep with the next N rows (section bar + first row stay together)
    public List<SlipCell> Cells = new();
}

internal sealed class SlipTable
{
    public double[] Cols;
    public List<SlipRow> Rows = new();
    public double SpaceAfter = 8;
    public SlipTable(double[] cols) { Cols = cols; }

    /// <summary>Adds a row; the first / last cell get the card's left / right edge.</summary>
    public SlipRow Add(double height, bool exact, params SlipCell[] cells)
    {
        var row = new SlipRow { Height = height, Exact = exact };
        row.Cells.AddRange(cells);
        int used = row.Cells.Sum(c => c.Span);
        if (used < Cols.Length) row.Cells.Add(new SlipCell { Span = Cols.Length - used });
        row.Cells[0].BL = PeeiSlipLayout.CardLine;
        row.Cells[row.Cells.Count - 1].BR = PeeiSlipLayout.CardLine;
        Rows.Add(row);
        return row;
    }

    /// <summary>Thin bottom row that closes the card.</summary>
    public void Close(double height) =>
        Add(height, true, new SlipCell { Span = Cols.Length, BB = PeeiSlipLayout.CardLine });
}

internal static class PeeiSlipLayout
{
    public const string Ink = "10184F", CardLine = "DCE4F3", GridLine = "DCE4F0", Rule = "E1E6EF", Divider = "E0E6F0";
    public const string HeadBar = "F3F7FD", BadgeFill = "073BC2", TitleBlue = "0738B7", ThText = "0A278D";
    public const string TotalFill = "F5F8FC", ClaimTotal = "F7F9FC", AddonHead = "F2F6FC";
    public const string BoxLine = "D8E2F0", BoxFill = "F8FBFF";
    public const string SubText = "4F587F", AddonIntro = "304B8B", ClaimTitle = "123BB5", H3Blue = "17399D";

    private const double W = 535, PadW = 10, BadgeW = 22;

    // ---------- small factories ----------
    private static SlipCell C(string? text, double size = 8.5, bool bold = false, char align = 'L',
        string? fill = null, string? color = null, int span = 1, double indent = 0)
    {
        var c = new SlipCell { Span = span, Fill = fill, Align = align, Size = size, Indent = indent };
        c.Runs.Add(new SlipRun { Text = text ?? "", Bold = bold, Color = color });
        return c;
    }

    private static SlipCell Pad() => new SlipCell();

    private static SlipCell Boxed(SlipCell c, string line = GridLine)
    {
        c.BL = line; c.BR = line; c.BT = line; c.BB = line;
        return c;
    }

    private static double[] Scale(double total, params double[] weights)
    {
        double sum = weights.Sum();
        return weights.Select(w => total * w / sum).ToArray();
    }

    private static void Blank(SlipTable t, double h) => t.Add(h, true, new SlipCell { Span = t.Cols.Length });

    /// <summary>Pale bar with blue number badge and blue title (the .section-head of the page).</summary>
    private static SlipTable Section(string no, string title, int badgeCols, double[] cols)
    {
        var t = new SlipTable(cols);
        int n = cols.Length;
        t.Add(9, true, new SlipCell { Span = n, Fill = HeadBar, BT = CardLine }).KeepWith = 3;
        t.Add(22, true,
            new SlipCell { Fill = HeadBar },
            C(no, 10, true, 'C', BadgeFill, "FFFFFF", badgeCols),
            C(title, 12, true, 'L', HeadBar, TitleBlue, n - 1 - badgeCols, 12)).KeepWith = 2;
        t.Add(9, true, new SlipCell { Span = n, Fill = HeadBar, BB = Divider }).KeepWith = 1;
        return t;
    }

    private static SlipCell SmallCaps(string text, double big, double small, string color, int span)
    {
        var c = new SlipCell { Span = span, Align = 'C' };
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < words.Length; i++)
        {
            var w = words[i].ToUpperInvariant();
            c.Runs.Add(new SlipRun { Text = w.Substring(0, 1), Bold = true, Color = color, Size = big });
            c.Runs.Add(new SlipRun { Text = w.Substring(1) + (i < words.Length - 1 ? " " : ""), Bold = true, Color = color, Size = small });
        }
        return c;
    }

    // ---------- the whole slip ----------
    public static List<SlipTable> Build(PeeiSlipDto s)
    {
        var list = new List<SlipTable> { Rfq(s), Annexure(s) };
        var claims = Claims(s); if (claims != null) list.Add(claims);
        var addons = Addons(s); if (addons != null) list.Add(addons);
        var clauses = Clauses(s); if (clauses != null) list.Add(clauses);

        list.Add(BoxSection("6", "DEDUCTIBLE", new List<List<SlipRun>>
        {
            new List<SlipRun> { new SlipRun { Text = "Theft Deductible", Bold = true }, new SlipRun { Text = " " + (s.TheftDeductible ?? "") } },
            new List<SlipRun> { new SlipRun { Text = "Other Claims Deductible", Bold = true }, new SlipRun { Text = " " + (s.OtherClaimsDeductible ?? "") } }
        }));
        if ((s.SpecialConditions ?? new List<string>()).Count > 0)
            list.Add(BoxSection("7", "SPECIAL CONDITIONS", s.SpecialConditions!.Select(Bul).ToList()));
        if ((s.Notes ?? new List<string>()).Count > 0)
            list.Add(BoxSection("8", "NOTE", s.Notes!.Select(Bul).ToList()));
        return list;
    }

    private static List<SlipRun> Bul(string text) =>
        new List<SlipRun> { new SlipRun { Text = "\u2022 " + (text ?? "") } };

    // ---------- 1. RFQ-PEEI ----------
    private static SlipTable Rfq(PeeiSlipDto s)
    {
        var t = Section("1", "RFQ-PEEI", 1, new[] { PadW, BadgeW, 150, W - PadW - BadgeW - 150 });
        var rows = new List<(string Label, string? Value)>();
        if (!string.IsNullOrWhiteSpace(s.QuoteNumber)) rows.Add(("Quote Number", s.QuoteNumber.Trim()));
        rows.AddRange(new (string Label, string? Value)[]
        {
            ("Name of Insured:", s.InsuredName),
            ("Address", s.Address),
            ("Additional Insured", "As per policy schedule"),
            ("Occupancy", string.Join("\n", s.Occupancy ?? new List<string>())),
            ("Type of Policy", s.PolicyType),
            ("Policy Period", s.PolicyPeriod),
            ("Subject Matter Insured", s.SubjectMatter),
            ("Coverage", s.Coverage),
            ("Sum Insured (Bifurcation in Annexure ) Values in INR Cr.", s.SumInsured),
        });
        for (int i = 0; i < rows.Count; i++)
        {
            string? line = i == rows.Count - 1 ? null : Rule;
            var num = C((i + 1).ToString(), 8.5, true, 'C', span: 2); num.BR = Rule; num.BB = line;
            var lab = C(rows[i].Label, 8.5, true, indent: 8); lab.BR = Rule; lab.BB = line;
            var val = C(PeeiSlipFmt.Clean(rows[i].Value), 8.5, indent: 8); val.BB = line;
            t.Add(26, false, num, lab, val);
        }
        t.Close(2);
        return t;
    }

    // ---------- 2. Annexure A ----------
    private static SlipTable Annexure(PeeiSlipDto s)
    {
        var cols = new List<double> { PadW, BadgeW };
        cols.AddRange(Scale(W - 2 * PadW - BadgeW, 14, 13, 11, 10, 11, 13, 11, 12));
        cols.Add(PadW);
        var t = Section("2", "ANNEXURE A", 1, cols.ToArray());

        Blank(t, 6);
        t.Add(0, false, Pad(), SmallCaps("Location Wise Sum Insured Bifurcation", 11, 9, H3Blue, 9), Pad());
        Blank(t, 6);

        string[] heads = { "Sr. No.", "Company Name.", "Address", "Current Asset Location", "Sum Insured (\u20B9)", "Unit Details / PO",
            "Installation / Commissioning Date at Current Location", "Serial Number / Asset ID", "Manufacturing Year" };
        var hc = new List<SlipCell> { Pad() };
        hc.AddRange(heads.Select(h => Boxed(C(h, 7, true, 'C', HeadBar, ThText))));
        hc.Add(Pad());
        t.Add(0, false, hc.ToArray());

        foreach (var a in s.Annexure ?? new List<PeeiSlipAnnexRowDto>())
        {
            string?[] v = { a.SrNo.ToString(), a.CompanyName, a.Address, a.CurrentAssetLocation, a.SumInsured, a.UnitDetails, a.InstallationDate, a.SerialNumber, a.ManufacturingYear };
            var rc = new List<SlipCell> { Pad() };
            rc.AddRange(v.Select(x => Boxed(C(PeeiSlipFmt.Clean(x), 7, false, 'C'))));
            rc.Add(Pad());
            t.Add(0, false, rc.ToArray());
        }

        t.Add(0, false, Pad(),
            Boxed(C("TOTAL", 7, true, 'C', TotalFill, null, 4)),
            Boxed(C(s.AnnexureTotal, 7, true, 'C', TotalFill)),
            Boxed(C("", 7, false, 'C', TotalFill, null, 4)),
            Pad());
        t.Close(8);
        return t;
    }

    // ---------- 3. Claim experience (cards, two per row) ----------
    private static SlipTable? Claims(PeeiSlipDto s)
    {
        var cards = s.ClaimCards ?? new List<PeeiSlipClaimCardDto>();
        if (cards.Count == 0) return null;

        // [pad][cp][year a][year b][prem][claim][ratio][incident][cp] [gap] [cp][year][prem][claim][ratio][incident][cp][pad]
        double[] cols = { 10, 6, 16, 14, 52, 52, 36, 70, 6, 11, 6, 30, 52, 52, 36, 70, 6, 10 };
        var t = Section("3", "PEEI CLAIM EXPERIENCE", 2, cols);

        Blank(t, 6);
        t.Add(0, false, Pad(), C("We have included below details of Claims Experience as per provided data.", 9.5, false, 'L', null, SubText, 16), Pad());
        Blank(t, 6);

        // the 7 cells of one card (year cell spans yearSpan grid columns); null card = empty slot
        List<SlipCell> Slot(PeeiSlipClaimCardDto? card, int i, int m, int yearSpan)
        {
            int inner = yearSpan + 4;
            var cells = new List<SlipCell>();
            if (card == null)
            {
                cells.Add(new SlipCell());
                cells.Add(new SlipCell { Span = inner });
                cells.Add(new SlipCell());
                return cells;
            }
            bool top = i == 0, bottom = i == m - 1;
            string? bt = top ? GridLine : null, bb = bottom ? GridLine : null;
            cells.Add(new SlipCell { BL = GridLine, BT = bt, BB = bb });

            if (top || bottom) cells.Add(new SlipCell { Span = inner, BT = bt, BB = bb });
            else if (i == 1) cells.Add(C(card.CompanyName, 9, true, 'L', null, ClaimTitle, inner));
            else if (i == 2)
            {
                cells.Add(Boxed(C("Year", 7, true, 'C', HeadBar, null, yearSpan)));
                foreach (var h in new[] { "Premium\nin Lakhs (\u20B9)", "Claims\nin Lakhs (\u20B9)", "Claims\nRatio", "Incident" })
                    cells.Add(Boxed(C(h, 7, true, 'C', HeadBar)));
            }
            else if (i - 3 < card.Rows.Count)
            {
                var r = card.Rows[i - 3];
                string? f = r.IsTotal ? ClaimTotal : null;
                cells.Add(Boxed(C(r.Year, 7, r.IsTotal, 'C', f, null, yearSpan)));
                cells.Add(Boxed(C(r.Premium, 7, r.IsTotal, 'C', f)));
                cells.Add(Boxed(C(r.Incurred, 7, r.IsTotal, 'C', f)));
                cells.Add(Boxed(C(r.Ratio, 7, r.IsTotal, 'C', f)));
                cells.Add(Boxed(C(r.Remark, 7, r.IsTotal, 'C', f)));
            }
            else cells.Add(new SlipCell { Span = inner });   // filler so both cards are the same height

            cells.Add(new SlipCell { BR = GridLine, BT = bt, BB = bb });
            return cells;
        }

        for (int k = 0; k < cards.Count; k += 2)
        {
            var left = cards[k];
            var right = k + 1 < cards.Count ? cards[k + 1] : null;
            int m = Math.Max(left.Rows.Count, right?.Rows.Count ?? 0) + 4;
            for (int i = 0; i < m; i++)
            {
                var cells = new List<SlipCell> { Pad() };
                cells.AddRange(Slot(left, i, m, 2));
                cells.Add(new SlipCell());
                cells.AddRange(Slot(right, i, m, 1));
                cells.Add(Pad());
                bool thin = i == 0 || i == m - 1;
                t.Add(thin ? 4 : 15, thin, cells.ToArray());
            }
            Blank(t, 6);
        }
        t.Close(4);
        return t;
    }

    // ---------- 4. Add on covers ----------
    private static SlipTable? Addons(PeeiSlipDto s)
    {
        var addons = s.Addons ?? new List<PeeiSlipAddonDto>();
        if (addons.Count == 0) return null;
        var t = Section("4", "ADD ON COVERS", 1, new[] { PadW, BadgeW, 235.5, 257.5, PadW });

        Blank(t, 6);
        t.Add(0, false, Pad(), C("Additional covers and limits included in the quotation.", 9.5, false, 'L', null, AddonIntro, 3), Pad());
        Blank(t, 6);
        t.Add(0, false, Pad(),
            Boxed(C("Add On Cover", 8, true, 'C', AddonHead, null, 2)),
            Boxed(C("Values / Limit", 8, true, 'C', AddonHead)),
            Pad());
        foreach (var a in addons)
            t.Add(0, false, Pad(),
                Boxed(C(a.AddonName, 8, false, 'L', null, null, 2, 4)),
                Boxed(C(PeeiSlipFmt.Clean(a.AddonValue), 8, false, 'L', null, null, 1, 4)),
                Pad());
        t.Close(8);
        return t;
    }

    // ---------- 5. Clauses (3 per row) ----------
    private static SlipTable? Clauses(PeeiSlipDto s)
    {
        var clauses = s.Clauses ?? new List<string>();
        if (clauses.Count == 0) return null;
        var t = Section("5", "CLAUSES", 1, new[] { PadW, BadgeW, 149.665, 171.665, 171.665, PadW });

        Blank(t, 6);
        for (int i = 0; i < clauses.Count; i += 3)
        {
            string x0 = clauses[i], x1 = i + 1 < clauses.Count ? clauses[i + 1] : "", x2 = i + 2 < clauses.Count ? clauses[i + 2] : "";
            t.Add(18, false, Pad(),
                Boxed(C(x0 == "" ? "" : "\u2022  " + x0, 8.5, false, 'L', null, null, 2, 4), BoxLine),
                Boxed(C(x1 == "" ? "" : "\u2022  " + x1, 8.5, false, 'L', null, null, 1, 4), BoxLine),
                Boxed(C(x2 == "" ? "" : "\u2022  " + x2, 8.5, false, 'L', null, null, 1, 4), BoxLine),
                Pad());
        }
        t.Close(8);
        return t;
    }

    // ---------- 6 / 7 / 8 : pale rounded box ----------
    private static SlipTable BoxSection(string no, string title, List<List<SlipRun>> lines)
    {
        var t = Section(no, title, 1, new[] { PadW, BadgeW, W - 2 * PadW - BadgeW, PadW });
        Blank(t, 6);
        t.Add(5, true, Pad(), new SlipCell { Span = 2, Fill = BoxFill, BL = BoxLine, BR = BoxLine, BT = BoxLine }, Pad());
        foreach (var runs in lines)
        {
            var c = new SlipCell { Span = 2, Fill = BoxFill, BL = BoxLine, BR = BoxLine, Indent = 6, Size = 8 };
            c.Runs.AddRange(runs);
            t.Add(13, false, Pad(), c, Pad());
        }
        t.Add(5, true, Pad(), new SlipCell { Span = 2, Fill = BoxFill, BL = BoxLine, BR = BoxLine, BB = BoxLine }, Pad());
        t.Close(8);
        return t;
    }
}

/// <summary>.docx drawn from PeeiSlipLayout (NuGet: DocumentFormat.OpenXml - comes with ClosedXML).</summary>
internal static class PeeiSlipWord
{
    public static byte[] Build(PeeiSlipDto s)
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new Document();
            var body = main.Document.AppendChild(new Body());

            foreach (var t in PeeiSlipLayout.Build(s))
            {
                body.Append(Render(t));
                body.Append(Spacer(t.SpaceAfter));      // also keeps two tables from merging
            }

            // A4 portrait (usable width 535pt = 10700 twips)
            body.Append(new SectionProperties(
                new PageSize { Width = 11906U, Height = 16838U },
                new PageMargin { Top = 720, Right = 603U, Bottom = 720, Left = 603U, Header = 360U, Footer = 360U, Gutter = 0U }));
            main.Document.Save();
        }
        return ms.ToArray();
    }

    private static int Tw(double pt) => (int)Math.Round(pt * 20);

    private static Table Render(SlipTable st)
    {
        int[] tw = st.Cols.Select(Tw).ToArray();
        var t = new Table();
        t.Append(new TableProperties(
            new TableWidth { Width = tw.Sum().ToString(), Type = TableWidthUnitValues.Dxa },
            new TableLayout { Type = TableLayoutValues.Fixed },
            new TableCellMarginDefault(
                new TopMargin { Width = "30", Type = TableWidthUnitValues.Dxa },
                new TableCellLeftMargin { Width = 60, Type = TableWidthValues.Dxa },
                new BottomMargin { Width = "30", Type = TableWidthUnitValues.Dxa },
                new TableCellRightMargin { Width = 60, Type = TableWidthValues.Dxa })));
        t.Append(new TableGrid(tw.Select(w => new GridColumn { Width = w.ToString() })));

        foreach (var r in st.Rows)
        {
            var trp = new TableRowProperties(new CantSplit());
            if (r.Height > 0)
                trp.Append(new TableRowHeight { Val = (uint)Tw(r.Height), HeightType = r.Exact ? HeightRuleValues.Exact : HeightRuleValues.AtLeast });
            var tr = new TableRow(trp);

            int ci = 0;
            foreach (var c in r.Cells)
            {
                int w = 0;
                for (int k = ci; k < ci + c.Span && k < tw.Length; k++) w += tw[k];
                ci += c.Span;

                var tcp = new TableCellProperties(new TableCellWidth { Width = w.ToString(), Type = TableWidthUnitValues.Dxa });
                if (c.Span > 1) tcp.Append(new GridSpan { Val = c.Span });

                var bd = new TableCellBorders();
                if (c.BT != null) bd.Append(new TopBorder { Val = BorderValues.Single, Size = 4U, Space = 0U, Color = c.BT });
                if (c.BL != null) bd.Append(new LeftBorder { Val = BorderValues.Single, Size = 4U, Space = 0U, Color = c.BL });
                if (c.BB != null) bd.Append(new BottomBorder { Val = BorderValues.Single, Size = 4U, Space = 0U, Color = c.BB });
                if (c.BR != null) bd.Append(new RightBorder { Val = BorderValues.Single, Size = 4U, Space = 0U, Color = c.BR });
                if (bd.HasChildren) tcp.Append(bd);

                if (c.Fill != null) tcp.Append(new Shading { Val = ShadingPatternValues.Clear, Color = "auto", Fill = c.Fill });
                tcp.Append(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center });

                var tc = new TableCell(tcp);
                tc.Append(Para(c, r.KeepWith > 0));
                tr.Append(tc);
            }
            t.Append(tr);
        }
        return t;
    }

    private static Paragraph Para(SlipCell c, bool keepNext)
    {
        var pp = new ParagraphProperties();
        if (keepNext) pp.Append(new KeepNext());
        pp.Append(new SpacingBetweenLines { Before = "0", After = "0" });
        if (c.Indent > 0) pp.Append(new Indentation { Left = Tw(c.Indent).ToString() });
        pp.Append(new Justification
        {
            Val = c.Align == 'C' ? JustificationValues.Center : c.Align == 'R' ? JustificationValues.Right : JustificationValues.Left
        });

        var p = new Paragraph(pp);
        if (c.Runs.All(r => string.IsNullOrEmpty(r.Text)))
        {
            pp.Append(new ParagraphMarkRunProperties(new FontSize { Val = "2" }));   // keeps thin spacer rows thin
            return p;
        }

        foreach (var r in c.Runs)
        {
            var rp = new RunProperties(new RunFonts { Ascii = "Arial", HighAnsi = "Arial", ComplexScript = "Arial" });
            if (r.Bold) rp.Append(new Bold());
            rp.Append(new Color { Val = r.Color ?? PeeiSlipLayout.Ink });
            rp.Append(new FontSize { Val = ((int)Math.Round((r.Size ?? c.Size) * 2)).ToString() });

            var run = new Run(rp);
            var lines = PeeiSlipFmt.Clean(r.Text).Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) run.Append(new Break());
                run.Append(new Text(lines[i]) { Space = SpaceProcessingModeValues.Preserve });
            }
            p.Append(run);
        }
        return p;
    }

    private static Paragraph Spacer(double pts) =>
        new Paragraph(new ParagraphProperties(
            new SpacingBetweenLines { Before = "0", After = Tw(pts).ToString(), Line = "20", LineRule = LineSpacingRuleValues.Exact },
            new ParagraphMarkRunProperties(new FontSize { Val = "2" })));
}

/// <summary>.pdf drawn from PeeiSlipLayout (NuGet: PDFsharp-MigraDoc 6.x).</summary>
internal static class PeeiSlipPdf
{
    private static MD.Unit Pt(double v) => MD.Unit.FromPoint(v);

    private static MD.Color Hex(string h) =>
        MD.Color.FromRgb(Convert.ToByte(h.Substring(0, 2), 16), Convert.ToByte(h.Substring(2, 2), 16), Convert.ToByte(h.Substring(4, 2), 16));

    private static void SetBorder(MD.Border b, string? color)
    {
        if (color == null) return;
        b.Width = Pt(0.5);
        b.Color = Hex(color);
    }

    public static byte[] Build(PeeiSlipDto s)
    {
        // PDFsharp 6.x needs to know where fonts are; on Windows it can use C:\Windows\Fonts (Arial).
        try { PdfSharp.Fonts.GlobalFontSettings.UseWindowsFontsUnderWindows = true; } catch { /* already initialised */ }

        var doc = new MD.Document();
        doc.Info.Title = "PEEI Slip";
        var normal = doc.Styles[MD.StyleNames.Normal]!;
        normal.Font.Name = "Arial";
        normal.Font.Size = 8.5;
        normal.Font.Color = Hex(PeeiSlipLayout.Ink);

        var sec = doc.AddSection();
        sec.PageSetup.PageFormat = MD.PageFormat.A4;
        sec.PageSetup.Orientation = MD.Orientation.Portrait;
        sec.PageSetup.LeftMargin = Pt(30);
        sec.PageSetup.RightMargin = Pt(30);
        sec.PageSetup.TopMargin = Pt(30);
        sec.PageSetup.BottomMargin = Pt(30);

        foreach (var st in PeeiSlipLayout.Build(s))
        {
            Render(sec, st);
            var sp = sec.AddParagraph();
            sp.Format.Font.Size = 1;
            sp.Format.LineSpacingRule = MD.LineSpacingRule.Exactly;
            sp.Format.LineSpacing = Pt(1);
            sp.Format.SpaceAfter = Pt(st.SpaceAfter);
        }

        var renderer = new MDR.PdfDocumentRenderer { Document = doc };
        renderer.RenderDocument();
        using var ms = new MemoryStream();
        renderer.PdfDocument.Save(ms, false);
        return ms.ToArray();
    }

    private static void Render(MD.Section sec, SlipTable st)
    {
        var t = sec.AddTable();
        t.Borders.Visible = false;
        t.LeftPadding = Pt(3); t.RightPadding = Pt(3);
        t.TopPadding = Pt(2); t.BottomPadding = Pt(2);
        foreach (var w in st.Cols) t.AddColumn(Pt(w));

        foreach (var r in st.Rows)
        {
            var row = t.AddRow();
            row.VerticalAlignment = MDT.VerticalAlignment.Center;
            if (r.Height > 0)
            {
                row.Height = Pt(r.Height);
                row.HeightRule = r.Exact ? MDT.RowHeightRule.Exactly : MDT.RowHeightRule.AtLeast;
            }
            if (r.KeepWith > 0) row.KeepWith = r.KeepWith;

            int ci = 0;
            foreach (var c in r.Cells)
            {
                if (ci >= st.Cols.Length) break;
                var cell = row.Cells[ci];
                if (c.Span > 1) cell.MergeRight = c.Span - 1;

                // fill + borders on every covered grid cell (left only on the first, right only on the last)
                for (int k = 0; k < c.Span && ci + k < st.Cols.Length; k++)
                {
                    var cc = row.Cells[ci + k];
                    if (c.Fill != null) cc.Shading.Color = Hex(c.Fill);
                    SetBorder(cc.Borders.Top, c.BT);
                    SetBorder(cc.Borders.Bottom, c.BB);
                    if (k == 0) SetBorder(cc.Borders.Left, c.BL);
                    if (k == c.Span - 1) SetBorder(cc.Borders.Right, c.BR);
                }

                var p = cell.AddParagraph();
                p.Format.Alignment = c.Align == 'C' ? MD.ParagraphAlignment.Center
                                   : c.Align == 'R' ? MD.ParagraphAlignment.Right : MD.ParagraphAlignment.Left;
                if (c.Indent > 0) p.Format.LeftIndent = Pt(c.Indent);

                if (c.Runs.All(x => string.IsNullOrEmpty(x.Text)))
                {
                    p.Format.Font.Size = 1;            // keeps thin spacer rows thin
                }
                else
                {
                    foreach (var run in c.Runs)
                    {
                        var ft = p.AddFormattedText();
                        ft.Font.Size = run.Size ?? c.Size;
                        ft.Font.Bold = run.Bold;
                        ft.Font.Color = Hex(run.Color ?? PeeiSlipLayout.Ink);
                        var lines = PeeiSlipFmt.Clean(run.Text).Split('\n');
                        for (int i = 0; i < lines.Length; i++)
                        {
                            if (i > 0) ft.AddLineBreak();
                            ft.AddText(lines[i]);
                        }
                    }
                }
                ci += c.Span;
            }
        }
    }
}

/* ---- appsettings.json : add this section (values are examples) ----
"Smtp": {
  "Host": "smtp.gmail.com",
  "Port": 587,
  "Username": "mailer@yourcompany.com",
  "Password": "app-password",
  "FromEmail": "mailer@yourcompany.com",
  "FromName": "Arron Insurance Portal"
}
*/