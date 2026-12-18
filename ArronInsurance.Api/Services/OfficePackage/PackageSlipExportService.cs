using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ArronInsurance.Api.DTOs.OfficePackage;
using ClosedXML.Excel;
using ExcelDataReader;
using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;

namespace ArronInsurance.Api.Services.OfficePackage;

/// <param name="FindPath">Full path of an uploaded file, or null when it is missing.</param>
/// <param name="Link">Download address of an uploaded file, for use inside the exported documents.</param>
public sealed record PackageExportFiles(Func<string, string?> FindPath, Func<PackageItemDto, string> Link);

public interface IPackageSlipExportService
{
    string ProductTitle(PackageQuotationDto q);
    string FileName(PackageQuotationDto q, string extension);
    byte[] BuildExcel(PackageQuotationDto q, PackageExportFiles files);
    byte[] BuildWord(PackageQuotationDto q, PackageExportFiles files);
    byte[] BuildPdf(PackageQuotationDto q, PackageExportFiles files);
}

/// <summary>
/// Request for Quote (RFQ) in Excel (Arron House layout), Word and PDF, in the CPM
/// export colours and wording. Uses the premiums
/// stored by the database; nothing is recalculated here.
/// </summary>
public sealed class PackageSlipExportService : IPackageSlipExportService
{
    // CPM export colours
    private const string Blue = "#0739b8";
    private const string TitleFill = "#C9D8F0";
    private const string TotalFill = "#EAF1FF";
    private const int MaxCopiedRows = 5000;
    private const int MaxCopiedColumns = 100;
    // Indian grouping: 5,00,00,000
    private const string Amount = @"[>=10000000]##\,##\,##\,##0;[>=100000]##\,##\,##0;##,##0";

    /// <param name="Rows">First row is the column header when <paramref name="HasHeader"/> is true.</param>
    /// <param name="Links">Cells (row, column) that are download links.</param>
    private sealed record Block(string Title, List<string[]> Rows, bool HasHeader, double[] Widths,
        Dictionary<(int Row, int Column), string>? Links = null);

    public string ProductTitle(PackageQuotationDto q)
        => Regex.IsMatch(q.QuoteNumber, @"(HP|HOUSEHOLD)\d{4}$") ? "Household Insurance Policy" : "Office Package Policy";

    public string FileName(PackageQuotationDto q, string extension)
        => $"{ProductTitle(q).Replace(' ', '_')}_{q.QuoteNumber}.{extension}";

    private string RfqTitle(PackageQuotationDto q)
        => $"REQUEST FOR QUOTE FOR RENEWAL OF {ProductTitle(q).ToUpperInvariant()}";

    // Second title line, as CPM: "CPM — Generate Slip (Entity)"
    private string HeadingTitle(PackageQuotationDto q, string dash = "—")
        => $"{ProductShort(q)} {dash} Generate Slip" + (string.IsNullOrWhiteSpace(q.EntityName) ? "" : $" ({q.EntityName.Trim()})");

    private string ProductShort(PackageQuotationDto q)
        => ProductTitle(q).StartsWith("Household", StringComparison.Ordinal) ? "Household" : "Office Package";

    private static string Money(decimal v) => v.ToString("N0", CultureInfo.GetCultureInfo("en-IN"));
    private static string Rate(decimal v) => v.ToString("0.######", CultureInfo.InvariantCulture);
    private static string Date(DateTime? d, string format = "dd/MM/yyyy") => d?.ToString(format, CultureInfo.InvariantCulture) ?? "";
    private static string Dash(string? s) => string.IsNullOrWhiteSpace(s) ? "—" : s;
    private static bool IsExcelFile(PackageItemDto i)
        => Path.GetExtension(i.FilePath ?? "").ToLowerInvariant() is ".xlsx" or ".xls";
    private static string Place(PackageSectionDto s)
        => string.IsNullOrWhiteSpace(s.DistrictName) ? "" : $" ({s.DistrictName}, {s.StateName} - Zone {s.Zone})";

    // ── Excel ───────────────────────────────────────────────────────────────
    public byte[] BuildExcel(PackageQuotationDto q, PackageExportFiles files)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add($"RFQ-{ProductShort(q)}");

        // A section gets its own worksheet only when an Excel file is attached to it
        var sectionSheets = new Dictionary<int, IXLWorksheet>();
        foreach (var group in q.Sections
                     .SelectMany(s => s.Items.Where(i => IsExcelFile(i)).Select(i => (s.SectionNo, Item: i)))
                     .GroupBy(x => x.SectionNo).OrderBy(g => g.Key))
        {
            var target = workbook.Worksheets.Add($"Section {group.Key}");
            var row = 1;
            foreach (var item in group.Select(x => x.Item).DistinctBy(i => i.FilePath))
                row = CopyFile(target, row, item, files.FindPath(item.FilePath!));
            sectionSheets[group.Key] = target;
        }

        WriteQuoteSheet(sheet, q, files, sectionSheets);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private void WriteQuoteSheet(IXLWorksheet sheet, PackageQuotationDto q, PackageExportFiles files,
        Dictionary<int, IXLWorksheet> sectionSheets)
    {
        sheet.ShowGridLines = false;
        sheet.Style.Font.FontName = "Arial";
        sheet.Style.Font.FontSize = 10;
        double[] widths = [2, 11, 26, 62, 17, 9, 11, 9, 15];
        for (var i = 0; i < widths.Length; i++) sheet.Column(i + 1).Width = widths[i];
        var row = 2;

        // SetValue keeps user text as text, so it can never run as a formula
        IXLCell Text(int column, string? value)
        {
            var cell = sheet.Cell(row, column);
            cell.SetValue(value ?? "");
            cell.Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);
            return cell;
        }
        void Number(int column, decimal value, string format)
        {
            var cell = sheet.Cell(row, column);
            if (value == 0 && format == Amount)
            {
                cell.SetValue("-");
                cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
            }
            else
            {
                cell.Value = value;
                cell.Style.NumberFormat.Format = format;
            }
            cell.Style.Alignment.SetVertical(XLAlignmentVerticalValues.Top);
        }
        // Excel does not size merged rows by itself
        void Merge(int from, int to, string? value, int perLine)
        {
            sheet.Range(row, from, row, to).Merge();
            var lines = (value ?? "").Split('\n').Sum(l => Math.Max(1, (int)Math.Ceiling(l.Length / (double)perLine)));
            if (lines > 1) sheet.Row(row).Height = 15 * lines;
        }
        void Heading(string label, string? value, bool boldValue = false)
        {
            var cell = sheet.Cell(row, 2);
            var text = cell.CreateRichText();
            text.AddText(label).SetBold();
            text.AddText(value ?? "").SetBold(boldValue);
            cell.Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);
            Merge(2, 9, label + value, 140);
            row++;
        }
        void HeaderRow(params string[] titles)
        {
            for (var c = 0; c < titles.Length; c++)
                Text(c + 2, titles[c]).Style.Font.SetBold().Font.SetFontColor(XLColor.White)
                    .Fill.SetBackgroundColor(XLColor.FromHtml(Blue))
                    .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                    .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
            row++;
        }

        var title = Text(2, $"{RfqTitle(q)}\n{HeadingTitle(q)}");
        title.Style.Font.SetBold().Font.SetFontSize(12).Font.SetFontColor(XLColor.FromHtml(Blue))
            .Fill.SetBackgroundColor(XLColor.FromHtml(TitleFill))
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
            .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
        sheet.Range(row, 2, row, 9).Merge();
        sheet.Row(row).Height = 32;
        row++;
        Heading("Insured Name - ", q.InsuredName, true);
        Heading("Address - ", q.Address);
        if (q.AdditionalInsured.Count > 0) Heading("Additional Insured - ", string.Join(", ", q.AdditionalInsured));
        if (q.Hypothication.Count > 0) Heading("Hypothication - ", string.Join(", ", q.Hypothication));
        Heading("Quote Number - ", q.QuoteNumber);
        Heading("Insurance Company - ", q.InsurerName);
        Heading("Expiring Policy Details :- ", "");   // not captured by the portal: typed in by the broker
        Heading("Policy Period - ", $"{Date(q.InceptionDate, "dd.MM.yyyy")} to {Date(q.ExpiryDate, "dd.MM.yyyy")}");
        Heading("GST No: ", "");
        var places = q.Sections.Select(s => s.Location?.Trim()).Where(l => !string.IsNullOrEmpty(l)).Distinct().ToList();
        Heading("Location - ", places.Count > 0 ? string.Join("; ", places) : q.Address);

        HeaderRow("Section", "Risk Section", "Particular", "Sum Insured", "Rate", "Discount", "Rate", "Premium");
        foreach (var s in q.Sections)
        {
            var first = true;
            foreach (var item in s.Items)
            {
                if (first)
                {
                    Text(2, $"Section {s.SectionNo}").Style.Font.SetBold();
                    Text(3, s.RiskName).Style.Font.SetBold();
                }
                first = false;
                Text(4, item.Detail);
                Number(5, item.Si, Amount);
                Number(6, item.Rate, "0.00####");
                Number(7, item.Disc / 100, "0.00%");
                Number(8, item.Rate * (1 - item.Disc / 100), "0.00####");
                Number(9, item.FinalPremium, Amount);
                row++;
            }

            var si = s.Items.Sum(i => i.Si);
            if (s.Items.Count > 1 || s.EqOn || s.StfiOn)
            {
                Text(4, "Total Sum Insured").Style.Font.SetBold().Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
                Number(5, si, Amount);
                var total = sheet.Range(row, 2, row, 9);
                total.Style.Fill.SetBackgroundColor(XLColor.FromHtml(TotalFill));
                sheet.Cell(row, 5).Style.Font.SetBold();
                row++;
            }
            if (s.EqOn || s.StfiOn)
            {
                Text(4, "Addons").Style.Font.SetBold();
                row++;
                foreach (var (label, on, rate, premium) in new[]
                         { ("STFI", s.StfiOn, s.StfiRate, s.StfiPremium), ("EQ", s.EqOn, s.EqRate, s.EqPremium) })
                {
                    if (!on) continue;
                    Text(4, label + Place(s));
                    Number(5, si, Amount);
                    Number(6, rate, "0.00####");
                    Number(7, 0, "0.00%");
                    Number(8, rate, "0.00####");
                    Number(9, premium, Amount);
                    row++;
                }
            }
            row++;
        }
        foreach (var (label, value) in new[]
                 { ("Total", q.TotalPremium), ($"GST ({Rate(q.GstRate)}%)", q.GstAmount), ("Net Payable Premium", q.PremiumPayable) })
        {
            Text(2, label).Style.Font.SetBold().Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
            sheet.Range(row, 2, row, 8).Merge();
            Number(9, value, Amount);
            sheet.Cell(row, 9).Style.Font.SetBold();
            sheet.Range(row, 2, row, 9).Style.Fill.SetBackgroundColor(XLColor.FromHtml(TotalFill));
            row++;
        }

        for (var i = 0; i < q.Clauses.Count; i++, row++)
        {
            if (i == 0) Text(2, "Clause").Style.Font.SetBold().Alignment.SetVertical(XLAlignmentVerticalValues.Center);
            Text(4, q.Clauses[i]);
            Merge(4, 9, q.Clauses[i], 110);
        }
        if (q.Clauses.Count > 0) sheet.Range(row - q.Clauses.Count, 2, row - 1, 3).Merge();

        if (q.Addons.Count > 0)
        {
            row++;
            HeaderRow("Sr.", "Add-On Cover", "", "Limit", "", "", "Remarks", "");
            sheet.Range(row - 1, 3, row - 1, 4).Merge();
            sheet.Range(row - 1, 5, row - 1, 7).Merge();
            sheet.Range(row - 1, 8, row - 1, 9).Merge();
            foreach (var (addon, i) in q.Addons.Select((a, i) => (a, i)))
            {
                Text(2, (i + 1).ToString(CultureInfo.InvariantCulture))
                    .Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                Text(3, addon.Name);
                Text(5, addon.Limit);
                Text(8, addon.Remarks);
                sheet.Range(row, 3, row, 4).Merge();
                sheet.Range(row, 5, row, 7).Merge();
                sheet.Range(row, 8, row, 9).Merge();
                var lines = Math.Max((addon.Limit?.Length ?? 0) / 35, (addon.Remarks?.Length ?? 0) / 22) + 1;
                if (lines > 1) sheet.Row(row).Height = 14 * lines;
                row++;
            }
        }

        if (!string.IsNullOrWhiteSpace(q.Excess))
        {
            row++;
            Text(2, "Excess / Deductibles").Style.Font.SetBold();
            sheet.Range(row, 2, row, 3).Merge();
            Text(4, q.Excess);
            Merge(4, 9, q.Excess, 110);
            row++;
        }

        var attached = q.Sections
            .SelectMany(s => s.Items.Where(i => !string.IsNullOrEmpty(i.FilePath)).Select(i => (s.SectionNo, Item: i)))
            .DistinctBy(x => (x.SectionNo, x.Item.FilePath)).ToList();
        if (attached.Count > 0)
        {
            row++;
            HeaderRow("Section", "Uploaded File", "", "Where to find it", "", "", "", "");
            sheet.Range(row - 1, 3, row - 1, 4).Merge();
            sheet.Range(row - 1, 5, row - 1, 9).Merge();
            foreach (var (sectionNo, item) in attached)
            {
                Text(2, $"Section {sectionNo}");
                Text(3, item.FileName);
                sheet.Range(row, 3, row, 4).Merge();
                if (IsExcelFile(item) && sectionSheets.TryGetValue(sectionNo, out var target))
                {
                    Text(5, $"See sheet \"{target.Name}\"").SetHyperlink(new XLHyperlink(target.Cell(1, 1)));
                }
                else
                {
                    Text(5, "Download file").SetHyperlink(new XLHyperlink(new Uri(files.Link(item))));
                }
                sheet.Range(row, 5, row, 9).Merge();
                row++;
            }
        }
        var all = sheet.Range(2, 2, row - 1, 9);
        all.Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorder(XLBorderStyleValues.Thin);
        sheet.PageSetup.SetPageOrientation(XLPageOrientation.Landscape).SetPaperSize(XLPaperSize.A4Paper).FitToPages(1, 0);
    }

    /// <summary>Copies one attached workbook into the section's sheet and returns the next free row.</summary>
    private static int CopyFile(IXLWorksheet target, int row, PackageItemDto item, string? path)
    {
        var heading = target.Cell(row, 1);
        heading.SetValue($"File: {item.FileName}");
        heading.Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml(Blue));
        row += 2;

        if (path is null)
        {
            target.Cell(row, 1).SetValue("The uploaded file is no longer available on the server.");
            return row + 2;
        }
        try
        {
            return path.EndsWith(".xls", StringComparison.OrdinalIgnoreCase)
                ? CopyOldExcel(target, row, path)
                : CopyExcel(target, row, path);
        }
        catch (Exception)   // damaged or password protected: the export itself must still work
        {
            target.Cell(row, 1).SetValue("This file could not be read. Open the uploaded file to see its contents.");
            return row + 2;
        }
    }

    // .xlsx: values, cell styles, merged cells and column widths
    private static int CopyExcel(IXLWorksheet target, int row, string path)
    {
        using var source = new XLWorkbook(path);
        foreach (var ws in source.Worksheets.Where(w => w.Visibility == XLWorksheetVisibility.Visible))
        {
            var cells = ws.CellsUsed(XLCellsUsedOptions.Contents | XLCellsUsedOptions.NormalFormats)
                .Where(c => c.Address.RowNumber <= MaxCopiedRows && c.Address.ColumnNumber <= MaxCopiedColumns).ToList();
            if (cells.Count == 0) continue;

            var offset = row - 1;
            foreach (var cell in cells)
            {
                var copy = target.Cell(offset + cell.Address.RowNumber, cell.Address.ColumnNumber);
                copy.Value = cell.HasFormula ? cell.CachedValue : cell.Value;   // results only, no formulas
                copy.Style = cell.Style;
            }
            foreach (var merged in ws.MergedRanges)
            {
                var first = merged.RangeAddress.FirstAddress;
                var last = merged.RangeAddress.LastAddress;
                if (last.RowNumber > MaxCopiedRows || last.ColumnNumber > MaxCopiedColumns) continue;
                target.Range(offset + first.RowNumber, first.ColumnNumber, offset + last.RowNumber, last.ColumnNumber).Merge();
            }
            foreach (var column in cells.Select(c => c.Address.ColumnNumber).Distinct())
                target.Column(column).Width = Math.Max(target.Column(column).Width, ws.Column(column).Width);

            row = offset + cells.Max(c => c.Address.RowNumber) + 2;
        }
        return row;
    }

    // .xls: ClosedXML cannot read it, so only the values are carried over
    private static int CopyOldExcel(IXLWorksheet target, int row, string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = ExcelReaderFactory.CreateReader(stream);
        do
        {
            var read = 0;
            var any = false;
            while (reader.Read() && read++ < MaxCopiedRows)
            {
                for (var c = 0; c < Math.Min(reader.FieldCount, MaxCopiedColumns); c++)
                {
                    var value = reader.GetValue(c);
                    if (value is null) continue;
                    var cell = target.Cell(row, c + 1);
                    cell.Value = XLCellValue.FromObject(value);
                    if (value is DateTime) cell.Style.DateFormat.Format = "dd/MM/yyyy";
                    if (target.Column(c + 1).Width < 18) target.Column(c + 1).Width = 18;
                    any = true;
                }
                row++;
            }
            if (any) row++;
        } while (reader.NextResult());
        return row + 1;
    }

    // ── Word and PDF share the same blocks ──────────────────────────────────
    private List<Block> Build(PackageQuotationDto q, PackageExportFiles files)
    {
        var details = new List<string[]>
        {
            new[] { "Quote Number", q.QuoteNumber },
            new[] { "Name of Insured", q.InsuredName ?? "" },
            new[] { "Address", q.Address ?? "" },
            new[] { "Additional Insured", Dash(string.Join(", ", q.AdditionalInsured)) },
            new[] { "Hypothication", Dash(string.Join(", ", q.Hypothication)) },
            new[] { "Type of Policy", ProductTitle(q) },
            new[] { "Policy Period", $"{Date(q.InceptionDate)} to {Date(q.ExpiryDate)}" },
            new[] { "Insurance Company", q.InsurerName ?? "" }
        };

        var links = new Dictionary<(int, int), string>();
        var risks = new List<string[]>
        {
            new[] { "Section", "Risk Section", "Uploaded Files", "Particulars / Details of Insured Item",
                    "Sum Insured (Rs.)", "Rate", "Discount", "Premium (Rs.)" }
        };
        foreach (var s in q.Sections)
        {
            var si = s.Items.Sum(i => i.Si);
            for (var i = 0; i < s.Items.Count; i++)
            {
                var item = s.Items[i];
                if (!string.IsNullOrEmpty(item.FilePath)) links[(risks.Count, 2)] = files.Link(item);
                risks.Add([
                    i == 0 ? $"Section {s.SectionNo}" : "",
                    i == 0 ? $"{s.RiskName}{(string.IsNullOrWhiteSpace(s.Location) ? "" : "\n" + s.Location)}" : "",
                    Dash(item.FileName), item.Detail ?? "", Money(item.Si), Rate(item.Rate), Rate(item.Disc) + "%", Money(item.FinalPremium)
                ]);
            }
            if (s.Items.Count > 1 || s.EqOn || s.StfiOn)
                risks.Add(["", "", "", "Total Sum Insured", Money(si), "", "", ""]);
            if (s.StfiOn) risks.Add(["", "", "", "Add-on: STFI" + Place(s), Money(si), Rate(s.StfiRate), "0%", Money(s.StfiPremium)]);
            if (s.EqOn) risks.Add(["", "", "", "Add-on: EQ" + Place(s), Money(si), Rate(s.EqRate), "0%", Money(s.EqPremium)]);
        }
        risks.Add(["Total", "", "", "", Money(q.TotalSumInsured), "", "", Money(q.TotalPremium)]);

        var premium = new List<string[]>
        {
            new[] { "Total Sum Insured", "Rs. " + Money(q.TotalSumInsured) },
            new[] { "Basic Premium", "Rs. " + Money(q.BasePremium) }
        };
        if (q.EqPremium != 0) premium.Add(["Add: Earthquake", "Rs. " + Money(q.EqPremium)]);
        if (q.StfiPremium != 0) premium.Add(["Add: STFI", "Rs. " + Money(q.StfiPremium)]);
        premium.Add(["Total Premium", "Rs. " + Money(q.TotalPremium)]);
        premium.Add([$"Add: GST ({Rate(q.GstRate)}%)", "Rs. " + Money(q.GstAmount)]);
        premium.Add(["Total Payable Premium", "Rs. " + Money(q.PremiumPayable)]);

        var blocks = new List<Block>
        {
            new("Quotation Details", details, false, [30, 70]),
            new("Risk Details", risks, true, [8, 14, 13, 29, 12, 7, 7, 10], links)
        };
        if (q.Addons.Count > 0)
        {
            var addons = new List<string[]> { new[] { "Add-On Cover", "Limit", "Remarks" } };
            addons.AddRange(q.Addons.Select(a => new[] { a.Name ?? "", a.Limit ?? "", a.Remarks ?? "" }));
            blocks.Add(new("Add-On Covers", addons, true, [40, 30, 30]));
        }
        blocks.Add(new("Premium Breakdown", premium, false, [50, 50]));
        if (q.Clauses.Count > 0)
            blocks.Add(new("Clauses", q.Clauses.Select((c, i) => new[] { $"{i + 1}. {c}" }).ToList(), false, [100]));
        if (!string.IsNullOrWhiteSpace(q.Excess))
            blocks.Add(new("Excess / Deductibles", [[q.Excess]], false, [100]));

        return blocks.Select((b, i) => b with { Title = $"{i + 1}. {b.Title}" }).ToList();
    }

    private static bool IsTotal(string[] row)
        => row[0] is "Total" or "Total Premium" or "Total Payable Premium"
           || (row.Length > 3 && row[3] == "Total Sum Insured");
    // ── Word (HTML document, as CPM) ────────────────────────────────────────
    public byte[] BuildWord(PackageQuotationDto q, PackageExportFiles files)
    {
        static string Html(string s) => WebUtility.HtmlEncode(s).Replace("\n", "<br/>");

        var sb = new StringBuilder("<html><head><meta charset='utf-8'/><style>");
        sb.Append("@page Slip { size:11.69in 8.27in; margin:0.45in; mso-page-orientation:landscape; } div.Slip { page:Slip; }")
          .Append("body{font-family:Arial,Helvetica,sans-serif;color:#111827;font-size:10pt;}")
          .Append("h1{color:#0739b8;font-size:15pt;background:#C9D8F0;padding:8pt 12pt;border:1pt solid #A0B8D8;}")
          .Append("h2{color:#0739b8;font-size:12pt;border-bottom:2pt solid #0739b8;padding-bottom:3pt;margin-top:16pt;}")
          .Append("table{width:100%;border-collapse:collapse;font-size:9pt;margin-bottom:8pt;}")
          .Append("th{background:#0739b8;color:#fff;border:1pt solid #000;padding:4pt;text-align:left;}")
          .Append("td{border:1pt solid #000;padding:4pt;vertical-align:top;}")
          .Append("tr.t td{font-weight:bold;background:#EAF1FF;}")
          .Append("</style></head><body><div class='Slip'>")
          .Append("<h1>").Append(Html(RfqTitle(q))).Append("<br/><span style='font-size:10pt;font-weight:normal'>")
          .Append(Html(HeadingTitle(q))).Append("</span></h1>");
        foreach (var block in Build(q, files))
        {
            sb.Append("<h2>").Append(Html(block.Title)).Append("</h2><table>");
            for (var r = 0; r < block.Rows.Count; r++)
            {
                var tag = block.HasHeader && r == 0 ? "th" : "td";
                sb.Append(IsTotal(block.Rows[r]) ? "<tr class='t'>" : "<tr>");
                for (var c = 0; c < block.Rows[r].Length; c++)
                {
                    var text = Html(block.Rows[r][c]);
                    if (block.Links?.TryGetValue((r, c), out var url) == true)
                        text = $"<a href=\"{WebUtility.HtmlEncode(url)}\">{text}</a>";
                    sb.Append('<').Append(tag).Append(" width='").Append(block.Widths[c]).Append("%'>")
                      .Append(text).Append("</").Append(tag).Append('>');
                }
                sb.Append("</tr>");
            }
            sb.Append("</table>");
        }
        sb.Append("</div></body></html>");
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    // ── PDF ─────────────────────────────────────────────────────────────────
    public byte[] BuildPdf(PackageQuotationDto q, PackageExportFiles files)
    {
        var document = new Document();
        var normal = document.Styles["Normal"]!;
        normal.Font.Name = "Arial";
        normal.Font.Size = 8;

        var page = document.AddSection();
        page.PageSetup = document.DefaultPageSetup.Clone();
        page.PageSetup.PageWidth = Unit.FromCentimeter(29.7);     // A4 landscape
        page.PageSetup.PageHeight = Unit.FromCentimeter(21);
        page.PageSetup.LeftMargin = page.PageSetup.RightMargin = Unit.FromCentimeter(1.2);
        page.PageSetup.TopMargin = page.PageSetup.BottomMargin = Unit.FromCentimeter(1.2);
        const double width = 27.0;   // cm between the margins

        var blue = new Color(7, 57, 184);
        var light = new Color(234, 241, 255);
        var band = page.AddTable();
        band.Borders.Width = 0.5;
        band.AddColumn(Unit.FromCentimeter(width));
        var title = band.AddRow();
        title.Shading.Color = new Color(201, 216, 240);
        title.TopPadding = title.BottomPadding = 5;
        var heading1 = title.Cells[0].AddParagraph(RfqTitle(q));
        var heading2 = title.Cells[0].AddParagraph(HeadingTitle(q, "-"));
        foreach (var p in new[] { heading1, heading2 })
        {
            p.Format.Alignment = ParagraphAlignment.Center;
            p.Format.Font.Size = 13;
            p.Format.Font.Bold = true;
            p.Format.Font.Color = blue;
        }
        foreach (var block in Build(q, files))
        {
            var heading = page.AddParagraph(block.Title);
            heading.Format.Font.Size = 10;
            heading.Format.Font.Bold = true;
            heading.Format.Font.Color = blue;
            heading.Format.SpaceBefore = 8;
            heading.Format.SpaceAfter = 3;
            heading.Format.KeepWithNext = true;

            var table = page.AddTable();
            table.Borders.Width = 0.5;
            foreach (var w in block.Widths) table.AddColumn(Unit.FromCentimeter(width * w / 100));
            for (var r = 0; r < block.Rows.Count; r++)
            {
                var row = table.AddRow();
                if (block.HasHeader && r == 0)
                {
                    row.HeadingFormat = true;
                    row.Shading.Color = blue;
                    row.Format.Font.Color = Colors.White;
                    row.Format.Font.Bold = true;
                }
                if (IsTotal(block.Rows[r]))
                {
                    row.Shading.Color = light;
                    row.Format.Font.Bold = true;
                }
                for (var c = 0; c < block.Rows[r].Length; c++)
                {
                    var paragraph = row.Cells[c].AddParagraph();
                    if (block.Links?.TryGetValue((r, c), out var url) == true)
                    {
                        var link = paragraph.AddHyperlink(url, HyperlinkType.Web);
                        link.AddFormattedText(block.Rows[r][c]).Color = blue;
                    }
                    else
                    {
                        paragraph.AddText(block.Rows[r][c]);
                    }
                }
            }
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }
}
