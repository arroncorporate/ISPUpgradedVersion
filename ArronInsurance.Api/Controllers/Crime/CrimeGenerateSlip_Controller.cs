using ArronInsurance.Api.Crime.DTOs;
using ArronInsurance.Api.Services.Crime;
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

namespace ArronInsurance.Api.Crime.Controllers;

/// <summary>
/// View-quotation-list page + Generate Slip page (list, delete, slip data, e-mail search, Excel / Word / PDF, send mail).
/// IMPORTANT: coverage-master, quotation, locations, quotation/save and quotation/slip belong to
/// Crime_Risk_Calc_Controller on the same "api/crime" route. They must NOT be repeated here,
/// otherwise ASP.NET Core throws AmbiguousMatchException (HTTP 500) for every one of them.
/// </summary>
[ApiController]
[Authorize]
[Route("api/crime")]
[TypeFilter(typeof(Crime_GenerateSlip_Controller.CrimeSlipExceptionFilter))]
public class Crime_GenerateSlip_Controller : ControllerBase
{
    private readonly ICrime_GenerateSlip_Service _service;
    private readonly IConfiguration _config;
    public Crime_GenerateSlip_Controller(ICrime_GenerateSlip_Service service, IConfiguration config)
    {
        _service = service;
        _config = config;
    }

    private IActionResult Result(CrimeResponse r) => r.Success ? Ok(r) : BadRequest(r);

    /// <summary>Returns the real error text so the page can show why data did not load.</summary>
    private async Task<IActionResult> Run<T>(Func<Task<T>> action)
    {
        try { return Ok(await action()); }
        catch (Exception ex) { return StatusCode(500, new { message = ex.Message }); }
    }

    // ---------- View page (quotation list) ----------
    [HttpGet("quotations")]
    public Task<IActionResult> Quotations() => Run(() => _service.GetQuoteListAsync());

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

    // ---------- Send Mail popup: group / email search (same as the Crime slip) ----------
    [HttpGet("email-recipients")]
    public async Task<IActionResult> EmailRecipients([FromQuery] string? searchTerm)
    {
        try { return Ok(await _service.SearchEmailRecipientsAsync(searchTerm ?? "")); }
        catch (ArgumentException ex) { return BadRequest(new { success = false, message = ex.Message }); }
        catch (Exception ex) { return StatusCode(500, new { message = ex.Message }); }
    }

    // ---------- Excel / Word / PDF downloads ----------
    private async Task<IActionResult> Export(CrimeSlipActionRequest request, Func<CrimeSlipDto, byte[]> build, string contentType, string ext)
    {
        if (request == null || request.QuoteId <= 0 || request.QuotationId <= 0)
            return BadRequest(new { message = "Quote id / quotation id is missing." });

        var slip = await _service.GetSlipAsync(request.QuoteId, request.QuotationId);
        var bytes = build(slip);
        return File(bytes, contentType, $"Crime_GenerateSlip_{CrimeSlipFmt.FileKey(slip, request.QuoteId)}.{ext}");
    }

    [HttpPost("slip/excel")]
    public Task<IActionResult> SlipExcel([FromBody] CrimeSlipActionRequest request)
        => Export(request, CrimeSlipExcel.Build, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "xlsx");

    [HttpPost("slip/word")]
    public Task<IActionResult> SlipWord([FromBody] CrimeSlipActionRequest request)
        => Export(request, CrimeSlipWord.Build, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "docx");

    [HttpPost("slip/pdf")]
    public Task<IActionResult> SlipPdf([FromBody] CrimeSlipActionRequest request)
        => Export(request, CrimeSlipPdf.Build, "application/pdf", "pdf");

    // ---------- Send Mail (Excel and/or PDF attached) ----------
    // SMTP settings come from appsettings.json -> "Smtp" section (see the sample at the bottom of this file).
    [HttpPost("slip/mail")]
    public async Task<IActionResult> SlipMail([FromBody] CrimeSlipMailPost request)
    {
        if (request == null || request.QuoteId <= 0 || request.QuotationId <= 0)
            return BadRequest(new CrimeResponse { Success = false, Message = "Quote id / quotation id is missing." });

        var toList = SplitAddresses(request.To);
        if (toList.Count == 0)
            return BadRequest(new CrimeResponse { Success = false, Message = "Recipient email is required." });
        var ccList = SplitAddresses(request.Cc);

        var smtp = _config.GetSection("Smtp");
        var host = smtp["Host"];
        // accepts both "FromEmail"/"From" and "Username"/"UserName" key names
        var from = smtp["FromEmail"] ?? smtp["From"] ?? smtp["Username"] ?? smtp["UserName"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            return BadRequest(new CrimeResponse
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
                    ? "Crime Insurance - Quotation"
                    : request.Subject!.Trim(),
                Body = request.Body ?? "",
                IsBodyHtml = false
            };
            foreach (var a in toList) msg.To.Add(a);
            foreach (var a in ccList) msg.CC.Add(a);

            if (request.AttachExcel)
            {
                msg.Attachments.Add(new System.Net.Mail.Attachment(
                    new MemoryStream(CrimeSlipExcel.Build(slip)),
                    $"Crime_GenerateSlip_{CrimeSlipFmt.FileKey(slip, request.QuoteId)}.xlsx",
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
            }
            if (request.AttachPdf)
            {
                msg.Attachments.Add(new System.Net.Mail.Attachment(
                    new MemoryStream(CrimeSlipPdf.Build(slip)),
                    $"Crime_GenerateSlip_{CrimeSlipFmt.FileKey(slip, request.QuoteId)}.pdf",
                    "application/pdf"));
            }

            using var client = new System.Net.Mail.SmtpClient(host, port) { EnableSsl = enableSsl };
            if (!string.IsNullOrWhiteSpace(user))
                client.Credentials = new System.Net.NetworkCredential(user, pass);
            else
                client.UseDefaultCredentials = true;

            await client.SendMailAsync(msg);
            return Ok(new CrimeResponse { Success = true, Message = "Mail sent successfully." });
        }
        catch (System.Net.Mail.SmtpException ex)
        {
            var detail = ex.InnerException != null ? ex.Message + " " + ex.InnerException.Message : ex.Message;
            return BadRequest(new CrimeResponse { Success = false, Message = "SMTP error: " + detail });
        }
        catch (FormatException ex)
        {
            return BadRequest(new CrimeResponse { Success = false, Message = "Invalid email address: " + ex.Message });
        }
    }

    private static List<string> SplitAddresses(string? text)
        => (text ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>Body sent by the Send Mail popup on the Generate Slip page.</summary>
    public class CrimeSlipMailPost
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
    public class CrimeSlipExceptionFilter : IExceptionFilter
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
// Same look and feel as the Crime slip builders. All data comes from CrimeSlipDto (the same data the
// Generate Slip page shows) - no DB access here. Sections: RFQ-CRIME, Annexure A (locations),
// Annexure B (annexure rows + location note), Notes.  No premium / claims / add-on / clause sections.

/// <summary>Small helpers shared by the Excel / Word / PDF builders.</summary>
internal static class CrimeSlipFmt
{
    public static string Title(CrimeSlipDto s) =>
        "REQUEST FOR QUOTE FOR CRIME INSURANCE POLICY FOR " + (s.InsuredName ?? "") +
        (string.IsNullOrWhiteSpace(s.QuoteNumber) ? "" : " - " + s.QuoteNumber.Trim());

    /// <summary>File-name part: the quote number when there is one, otherwise the quote id.</summary>
    public static string FileKey(CrimeSlipDto s, long quoteId)
    {
        var key = new string((s.QuoteNumber ?? "").Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').ToArray());
        return key.Length > 0 ? key : quoteId.ToString(CultureInfo.InvariantCulture);
    }

    public static string Clean(string? t) => (t ?? "").Replace("\r\n", "\n").Replace("\r", "\n");

    /// <summary>Coverage as plain lines: "• text" / "    – sub text".</summary>
    public static string CoverageText(CrimeSlipDto s) =>
        string.Join("\n", (s.Coverage ?? new List<CrimeSlipCoverageDto>())
            .Where(c => !string.IsNullOrWhiteSpace(c.Text))
            .Select(c => (c.IsSub ? "      \u2013 " : "\u2022 ") + c.Text.Trim()));
}

/// <summary>.xlsx - sheets "RFQ-CRIME", "Annexure A" and (only when there is data) "Annexure B" (NuGet: ClosedXML).</summary>
internal static class CrimeSlipExcel
{
    private static readonly XLColor HeadBg = XLColor.FromHtml("#C9D8F0");   // light blue title / section bar
    private static readonly XLColor Black = XLColor.Black;

    public static byte[] Build(CrimeSlipDto s)
    {
        using var wb = new XLWorkbook();
        BuildRfq(wb, s);
        BuildAnnexureA(wb, s);
        BuildAnnexureB(wb, s);
        BuildCoverage(wb, s);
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

    // ---------- SHEET 1 : RFQ-CRIME ----------
    private static void BuildRfq(XLWorkbook wb, CrimeSlipDto s)
    {
        var ws = NewSheet(wb, "RFQ-CRIME", false, 8, 38, 60);
        int r = 1;

        var title = CrimeSlipFmt.Title(s);
        var tr = ws.Range(r, 1, r, 3);
        tr.Merge();
        ws.Cell(r, 1).Value = title;
        Look(tr, bold: true, fill: HeadBg, h: XLAlignmentHorizontalValues.Center, v: XLAlignmentVerticalValues.Center, wrap: true, size: 11);
        ws.Row(r).Height = H(Lines(title, 85), 20);
        r++;

        string[] hdr = { "S.No.", "Particulars", "Description" };
        for (int i = 0; i < 3; i++) ws.Cell(r, i + 1).Value = hdr[i];
        Look(ws.Range(r, 1, r, 3), bold: true, v: XLAlignmentVerticalValues.Center);
        Box(ws, r, 1, 3);
        ws.Row(r).Height = 16;
        r++;

        var rows = new (int No, string Label, string Value)[]
        {
            (1, "Quote Number",  s.QuoteNumber ?? ""),
            (2, "Insured Name",  s.InsuredName ?? ""),
            (3, "Policy Type",   s.PolicyType ?? ""),
            (4, "Policy Period", s.PolicyPeriod ?? ""),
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
    }

    // ---------- SHEET 4 : Coverage (2 per row, same as the page) + Notes ----------
    private static void BuildCoverage(XLWorkbook wb, CrimeSlipDto s)
    {
        var items = (s.Coverage ?? new List<CrimeSlipCoverageDto>())
            .Where(c => !string.IsNullOrWhiteSpace(c.Text)).Select(c => c.Text.Trim()).ToList();
        var notes = (s.Notes ?? new List<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList();
        if (items.Count == 0 && notes.Count == 0) return;

        var ws = NewSheet(wb, "Coverage", false, 62, 62);
        int r = 1;

        void Bar(string text)
        {
            var rg = ws.Range(r, 1, r, 2);
            rg.Merge();
            ws.Cell(r, 1).Value = text;
            Look(rg, bold: true, fill: HeadBg, v: XLAlignmentVerticalValues.Center, size: 11);
            Box(rg);
            ws.Row(r).Height = 20;
            r++;
        }

        if (items.Count > 0)
        {
            Bar("4   COVERAGE");
            for (int i = 0; i < items.Count; i += 2)
            {
                string a = "\u2022 " + items[i], b = i + 1 < items.Count ? "\u2022 " + items[i + 1] : "";
                ws.Cell(r, 1).Value = a;
                ws.Cell(r, 2).Value = b;
                Look(ws.Range(r, 1, r, 2), wrap: true);
                Box(ws, r, 1, 2);
                ws.Row(r).Height = H(Math.Max(Lines(a, 60), Lines(b, 60)));
                r++;
            }
        }

        if (notes.Count > 0)
        {
            if (items.Count > 0) r++;                 // blank spacer between the two sections
            Bar("5   NOTES");
            foreach (var n in notes)
            {
                var text = "\u2022 " + n;
                ws.Range(r, 1, r, 2).Merge();
                ws.Cell(r, 1).Value = text;
                Look(ws.Range(r, 1, r, 2), wrap: true);
                Box(ws, r, 1, 2);
                ws.Row(r).Height = H(Lines(text, 120));
                r++;
            }
        }
    }

    // ---------- SHEET 2 : Annexure A (location wise RFQ details) ----------
    private static void BuildAnnexureA(XLWorkbook wb, CrimeSlipDto s)
    {
        var ws = NewSheet(wb, "Annexure A", true, 8, 28, 40, 40, 18, 36);
        int r = 1;

        var tr = ws.Range(r, 1, r, 6);
        tr.Merge();
        ws.Cell(r, 1).Value = "ANNEXURE A - Location Wise Details";
        Look(tr, bold: true, fill: HeadBg, h: XLAlignmentHorizontalValues.Center, v: XLAlignmentVerticalValues.Center, size: 11);
        Box(tr);
        ws.Row(r).Height = 20;
        r++;

        string[] head = { "Sr. No.", "Insured Name", "Business Description", "Address", "Territory", "Limit of Indemnity" };
        for (int i = 0; i < head.Length; i++)
        {
            ws.Cell(r, i + 1).Value = head[i];
            Look(ws.Range(r, i + 1, r, i + 1), bold: true, wrap: true,
                h: i == 0 ? XLAlignmentHorizontalValues.Center : XLAlignmentHorizontalValues.Left, v: XLAlignmentVerticalValues.Center);
        }
        Box(ws, r, 1, 6);
        ws.Row(r).Height = 24;
        r++;

        int n = 0;
        foreach (var l in s.Locations ?? new List<CrimeSlipLocationDto>())
        {
            ws.Cell(r, 1).Value = l.SrNo > 0 ? l.SrNo : ++n;
            ws.Cell(r, 2).Value = l.InsuredName ?? "";
            ws.Cell(r, 3).Value = CrimeSlipFmt.Clean(l.BusinessDescription);
            ws.Cell(r, 4).Value = CrimeSlipFmt.Clean(l.Address);
            ws.Cell(r, 5).Value = l.Territory ?? "";
            ws.Cell(r, 6).Value = l.LimitOfIndemnity ?? "";
            for (int c = 1; c <= 6; c++)
                Look(ws.Range(r, c, r, c), wrap: true, h: c == 1 ? XLAlignmentHorizontalValues.Center : XLAlignmentHorizontalValues.Left);
            Box(ws, r, 1, 6);
            ws.Row(r).Height = H(new[] { Lines(l.InsuredName, 28), Lines(l.BusinessDescription, 40), Lines(l.Address, 40), Lines(l.LimitOfIndemnity, 36) }.Max());
            r++;
        }
    }

    // ---------- SHEET 3 : Annexure B (annexure rows + note of each location) ----------
    private static void BuildAnnexureB(XLWorkbook wb, CrimeSlipDto s)
    {
        var locs = (s.Locations ?? new List<CrimeSlipLocationDto>())
            .Where(l => (l.Annexure != null && l.Annexure.Count > 0) || !string.IsNullOrWhiteSpace(l.Note)).ToList();
        if (locs.Count == 0) return;

        var ws = NewSheet(wb, "Annexure B", false, 8, 60, 50);
        int r = 1;

        var tr = ws.Range(r, 1, r, 3);
        tr.Merge();
        ws.Cell(r, 1).Value = "ANNEXURE B - Location Wise Annexure";
        Look(tr, bold: true, fill: HeadBg, h: XLAlignmentHorizontalValues.Center, v: XLAlignmentVerticalValues.Center, size: 11);
        Box(tr);
        ws.Row(r).Height = 20;
        r++;

        foreach (var l in locs)
        {
            var bar = ws.Range(r, 1, r, 3);
            bar.Merge();
            ws.Cell(r, 1).Value = $"Location {l.SrNo} - {l.InsuredName}";
            Look(bar, bold: true, fill: HeadBg, v: XLAlignmentVerticalValues.Center);
            Box(bar);
            ws.Row(r).Height = 16;
            r++;

            if (l.Annexure != null && l.Annexure.Count > 0)
            {
                string[] hd = { "Sr. No.", "Description", "Remarks" };
                for (int c = 0; c < 3; c++) ws.Cell(r, c + 1).Value = hd[c];
                Look(ws.Range(r, 1, r, 3), bold: true, v: XLAlignmentVerticalValues.Center);
                Box(ws, r, 1, 3);
                ws.Row(r).Height = 16;
                r++;

                foreach (var a in l.Annexure)
                {
                    ws.Cell(r, 1).Value = a.SrNo;
                    ws.Cell(r, 2).Value = CrimeSlipFmt.Clean(a.Description);
                    ws.Cell(r, 3).Value = CrimeSlipFmt.Clean(a.Remarks);
                    Look(ws.Range(r, 1, r, 1), h: XLAlignmentHorizontalValues.Center);
                    Look(ws.Range(r, 2, r, 3), wrap: true);
                    Box(ws, r, 1, 3);
                    ws.Row(r).Height = H(Math.Max(Lines(a.Description, 58), Lines(a.Remarks, 48)));
                    r++;
                }
            }

            if (!string.IsNullOrWhiteSpace(l.Note))
            {
                ws.Range(r, 1, r, 3).Merge();
                ws.Cell(r, 1).Value = "Note: " + CrimeSlipFmt.Clean(l.Note);
                Look(ws.Range(r, 1, r, 3), wrap: true);
                Box(ws, r, 1, 3);
                ws.Row(r).Height = H(Lines(l.Note, 110));
                r++;
            }
            r++;   // blank spacer between locations
        }
    }
}

// =====================  Shared slip layout (Word + PDF)  =====================
// Copies the on-screen Generate Slip page: each section is a card with a pale-blue bar, a blue number badge
// and a blue title; RFQ rows with dividers; bordered Annexure tables; a pale box for notes.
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
        row.Cells[0].BL = CrimeSlipLayout.CardLine;
        row.Cells[row.Cells.Count - 1].BR = CrimeSlipLayout.CardLine;
        Rows.Add(row);
        return row;
    }

    /// <summary>Thin bottom row that closes the card.</summary>
    public void Close(double height) =>
        Add(height, true, new SlipCell { Span = Cols.Length, BB = CrimeSlipLayout.CardLine });
}

internal static class CrimeSlipLayout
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
    public static List<SlipTable> Build(CrimeSlipDto s)
    {
        var list = new List<SlipTable> { Rfq(s), AnnexureA(s) };
        var b = AnnexureB(s); if (b != null) list.Add(b);
        var cv = Coverage(s); if (cv != null) list.Add(cv);
        if ((s.Notes ?? new List<string>()).Count > 0)
            list.Add(BoxSection("5", "NOTES", s.Notes!.Select(Bul).ToList()));
        return list;
    }

    private static List<SlipRun> Bul(string text) =>
        new List<SlipRun> { new SlipRun { Text = "\u2022 " + (text ?? "") } };

    // ---------- 1. RFQ-CRIME ----------
    private static SlipTable Rfq(CrimeSlipDto s)
    {
        var t = Section("1", "RFQ-CRIME", 1, new[] { PadW, BadgeW, 150, W - PadW - BadgeW - 150 });
        var rows = new List<(string Label, string? Value)>();
        if (!string.IsNullOrWhiteSpace(s.QuoteNumber)) rows.Add(("Quote Number", s.QuoteNumber.Trim()));
        rows.AddRange(new (string Label, string? Value)[]
        {
            ("Insured Name", s.InsuredName),
            ("Policy Type", s.PolicyType),
            ("Policy Period", s.PolicyPeriod),
        });
        for (int i = 0; i < rows.Count; i++)
        {
            string? line = i == rows.Count - 1 ? null : Rule;
            var num = C((i + 1).ToString(), 8.5, true, 'C', span: 2); num.BR = Rule; num.BB = line;
            var lab = C(rows[i].Label, 8.5, true, indent: 8); lab.BR = Rule; lab.BB = line;
            var val = C(CrimeSlipFmt.Clean(rows[i].Value), 8.5, indent: 8); val.BB = line;
            t.Add(26, false, num, lab, val);
        }
        t.Close(2);
        return t;
    }

    // ---------- 2. Annexure A (location wise details) ----------
    private static SlipTable AnnexureA(CrimeSlipDto s)
    {
        var cols = new List<double> { PadW, BadgeW };
        cols.AddRange(Scale(W - 2 * PadW - BadgeW, 18, 26, 26, 12, 18));   // Sr. No. uses the badge column
        cols.Add(PadW);
        var t = Section("2", "ANNEXURE A", 1, cols.ToArray());

        Blank(t, 6);
        t.Add(0, false, Pad(), SmallCaps("Location Wise Details", 11, 9, H3Blue, 6), Pad());
        Blank(t, 6);

        string[] heads = { "Sr. No.", "Insured Name", "Business Description", "Address", "Territory", "Limit of Indemnity" };
        var hc = new List<SlipCell> { Pad() };
        hc.AddRange(heads.Select(h => Boxed(C(h, 7, true, 'C', HeadBar, ThText))));
        hc.Add(Pad());
        t.Add(0, false, hc.ToArray());

        int n = 0;
        foreach (var l in s.Locations ?? new List<CrimeSlipLocationDto>())
        {
            string?[] v = { (l.SrNo > 0 ? l.SrNo : ++n).ToString(), l.InsuredName, l.BusinessDescription, l.Address, l.Territory, l.LimitOfIndemnity };
            var rc = new List<SlipCell> { Pad() };
            rc.AddRange(v.Select(x => Boxed(C(CrimeSlipFmt.Clean(x), 7, false, 'C'))));
            rc.Add(Pad());
            t.Add(0, false, rc.ToArray());
        }
        t.Close(8);
        return t;
    }

    // ---------- 3. Annexure B (annexure rows + note of each location) ----------
    private static SlipTable? AnnexureB(CrimeSlipDto s)
    {
        var locs = (s.Locations ?? new List<CrimeSlipLocationDto>())
            .Where(l => (l.Annexure != null && l.Annexure.Count > 0) || !string.IsNullOrWhiteSpace(l.Note)).ToList();
        if (locs.Count == 0) return null;

        var cols = new List<double> { PadW, BadgeW };
        cols.AddRange(Scale(W - 2 * PadW - BadgeW, 50, 50));   // Sr. No. uses the badge column
        cols.Add(PadW);
        var t = Section("3", "ANNEXURE B", 1, cols.ToArray());
        Blank(t, 6);

        foreach (var l in locs)
        {
            t.Add(16, false, Pad(), C($"Location {l.SrNo} - {l.InsuredName}", 9, true, 'L', null, ClaimTitle, 3), Pad());
            if (l.Annexure != null && l.Annexure.Count > 0)
            {
                t.Add(0, false, Pad(),
                    Boxed(C("Sr. No.", 7, true, 'C', HeadBar, ThText)),
                    Boxed(C("Description", 7, true, 'C', HeadBar, ThText)),
                    Boxed(C("Remarks", 7, true, 'C', HeadBar, ThText)),
                    Pad());
                foreach (var a in l.Annexure)
                    t.Add(0, false, Pad(),
                        Boxed(C(a.SrNo.ToString(), 7, false, 'C')),
                        Boxed(C(CrimeSlipFmt.Clean(a.Description), 7, false, 'L', null, null, 1, 3)),
                        Boxed(C(CrimeSlipFmt.Clean(a.Remarks), 7, false, 'L', null, null, 1, 3)),
                        Pad());
            }
            if (!string.IsNullOrWhiteSpace(l.Note))
                t.Add(0, false, Pad(), C("Note: " + CrimeSlipFmt.Clean(l.Note), 7.5, false, 'L', null, SubText, 3, 2), Pad());
            Blank(t, 6);
        }
        t.Close(4);
        return t;
    }

    // ---------- 4. Coverage (2 per row, same as the Generate Slip page) ----------
    private static SlipTable? Coverage(CrimeSlipDto s)
    {
        var items = (s.Coverage ?? new List<CrimeSlipCoverageDto>())
            .Where(c => !string.IsNullOrWhiteSpace(c.Text)).Select(c => c.Text.Trim()).ToList();
        if (items.Count == 0) return null;

        double half = (W - 2 * PadW) / 2;
        var t = Section("4", "COVERAGE", 1, new[] { PadW, BadgeW, half - BadgeW, half, PadW });

        Blank(t, 6);
        for (int i = 0; i < items.Count; i += 2)
        {
            string x0 = items[i], x1 = i + 1 < items.Count ? items[i + 1] : "";
            t.Add(18, false, Pad(),
                Boxed(C("\u2022  " + x0, 8.5, false, 'L', null, null, 2, 4), BoxLine),
                Boxed(C(x1 == "" ? "" : "\u2022  " + x1, 8.5, false, 'L', null, null, 1, 4), BoxLine),
                Pad());
        }
        t.Close(8);
        return t;
    }

    // ---------- 5 : pale rounded box ----------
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

/// <summary>.docx drawn from CrimeSlipLayout (NuGet: DocumentFormat.OpenXml - comes with ClosedXML).</summary>
internal static class CrimeSlipWord
{
    public static byte[] Build(CrimeSlipDto s)
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new Document();
            var body = main.Document.AppendChild(new Body());

            foreach (var t in CrimeSlipLayout.Build(s))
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
            rp.Append(new Color { Val = r.Color ?? CrimeSlipLayout.Ink });
            rp.Append(new FontSize { Val = ((int)Math.Round((r.Size ?? c.Size) * 2)).ToString() });

            var run = new Run(rp);
            var lines = CrimeSlipFmt.Clean(r.Text).Split('\n');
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

/// <summary>.pdf drawn from CrimeSlipLayout (NuGet: PDFsharp-MigraDoc 6.x).</summary>
internal static class CrimeSlipPdf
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

    public static byte[] Build(CrimeSlipDto s)
    {
        // PDFsharp 6.x needs to know where fonts are; on Windows it can use C:\Windows\Fonts (Arial).
        try { PdfSharp.Fonts.GlobalFontSettings.UseWindowsFontsUnderWindows = true; } catch { /* already initialised */ }

        var doc = new MD.Document();
        doc.Info.Title = "Crime Slip";
        var normal = doc.Styles[MD.StyleNames.Normal]!;
        normal.Font.Name = "Arial";
        normal.Font.Size = 8.5;
        normal.Font.Color = Hex(CrimeSlipLayout.Ink);

        var sec = doc.AddSection();
        sec.PageSetup.PageFormat = MD.PageFormat.A4;
        sec.PageSetup.Orientation = MD.Orientation.Portrait;
        sec.PageSetup.LeftMargin = Pt(30);
        sec.PageSetup.RightMargin = Pt(30);
        sec.PageSetup.TopMargin = Pt(30);
        sec.PageSetup.BottomMargin = Pt(30);

        foreach (var st in CrimeSlipLayout.Build(s))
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
                        ft.Font.Color = Hex(run.Color ?? CrimeSlipLayout.Ink);
                        var lines = CrimeSlipFmt.Clean(run.Text).Split('\n');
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