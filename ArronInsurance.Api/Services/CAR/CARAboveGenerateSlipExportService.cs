using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using ArronInsurance.Api.Models.CAR;
using iTextSharp.text;
using iTextSharp.text.pdf;
using OfficeOpenXml;
using OfficeOpenXml.Style;

namespace ArronInsurance.Api.Services.CAR;

public interface ICARAboveGenerateSlipExportService
{
    byte[] BuildExcel(CARAboveGenerateSlipViewModel model);
    byte[] BuildWord(CARAboveGenerateSlipViewModel model);
    byte[] BuildPdf(CARAboveGenerateSlipViewModel model);
}

/// <summary>
/// Excel (EPPlus), Word (HTML .doc) and PDF (iTextSharp) exports for the CAR Generate Slip.
/// All three follow the section order of car-generate-slip.html:
///   1 Quotation Details · 2 Details for CAR Policy · 3 Location-wise Annexure · 4 Add-on Covers ·
///   5 Clauses · 6 Deductibles · 7 Special Conditions · 8 Exclusions · 9 Notes
/// Colours and fonts are the same as the CPM / MBD exports.
/// </summary>
public sealed class CARAboveGenerateSlipExportService : ICARAboveGenerateSlipExportService
{
    private static readonly CultureInfo India = new("hi-IN");
    private const string Title = "REQUEST FOR QUOTE — CONTRACTORS ALL RISKS (CAR)";

    private static readonly System.Drawing.Color TitleFill = System.Drawing.Color.FromArgb(201, 216, 240);
    private static readonly System.Drawing.Color HeadFill  = System.Drawing.Color.FromArgb(7, 57, 184);
    private static readonly System.Drawing.Color TotalFill = System.Drawing.Color.FromArgb(234, 241, 255);
    private static readonly System.Drawing.Color BlueText  = System.Drawing.Color.FromArgb(7, 57, 184);

    // =========================================================================
    // SHARED CONTENT
    // =========================================================================
    private static List<(string Label, string Value)> DetailRows(CARAboveGenerateSlipViewModel m)
    {
        var projectName = string.Join(", ", m.Projects.Select(x => x.ProjectName.Trim()).Where(x => x.Length > 0).Distinct());
        return
        [
            ("Quote Number", m.UniqueNumber),
            ("Name of Insured", m.InsuredName),
            ("Additional Insured", "TBA"),
            ("Location of Risk", m.Address),
            ("Occupancy", m.Occupancy),
            ("Project Name", string.IsNullOrWhiteSpace(projectName) ? m.ProjectDescription : projectName),
            ("Project Description / Scope of Work", m.ProjectDescription),
            ("Surrounding Exposures", ""),
            ("Claim Details", "Fresh Proposal"),
            ("Type of Policy", string.IsNullOrWhiteSpace(m.PolicyType) ? "Contractors All Risks Policy" : m.PolicyType),
            ("Coverage",
                "Section I: Property Damage — All Risks cover including fire, accidental damages, earthquake, heavy wind and rains, " +
                "flood, cyclone, storm, inundation, lightning, tsunami, hailstorm and other natural catastrophes, " +
                "electrical/electronic/mechanical breakdown during the project period.\n" +
                "Section II: Third Party Liability (including Cross Liability) — Legal liability arising out of performance of the " +
                "project work in respect of death/injury, third-party property damage and associated litigation costs."),
            ("Policy Period (Testing Period Included)", m.PolicyPeriod),
            ("Project Period", m.ProjectPeriod),
            ("Testing Period", "No additional testing period required"),
            ("Extended Maintenance Period", "12 Months"),
            ("Project Cost / Sum Insured", Money(m.ProjectCost)),
            ("Intermediary", "The policy will be placed through an intermediary. Details will be provided subsequently.")
        ];
    }

    private static readonly string[] AnnexureHeads =
    [
        "Sr.", "Company / Insured", "Project Name", "Occupancy", "State", "EQ Zone", "Contract Price",
        "Total Sum Insured", "Basic Premium", "STFI", "Earthquake", "Terrorism", "Premium Before GST", "GST", "Final Premium"
    ];
    private const int FirstAmountColumn = 6;

    /// <summary>One annexure row per location. Project groups are stored in location order.</summary>
    private static List<object?[]> AnnexureRows(CARAboveGenerateSlipViewModel m)
    {
        bool matched = m.Projects.Count == m.Locations.Count;
        var rows = new List<object?[]>();
        for (int i = 0; i < m.Locations.Count; i++)
        {
            var l = m.Locations[i];
            var project = matched ? m.Projects[i] : null;
            var contract = project?.Rows.Where(r => !r.IsTotal && r.Heading.Trim().Equals("Contract Price", StringComparison.OrdinalIgnoreCase)).ToList();
            rows.Add(
            [
                l.LocationNo, l.CompanyName, project?.ProjectName ?? "-", l.Occupancy, l.StateName, l.EQZone,
                contract is { Count: > 0 } ? contract.Sum(r => r.Amount) : (object?)null,
                l.TotalSI, l.BasicPremium, l.StfiAmt, l.EqAmt, l.TerrorismAmt, l.TotalPremium, l.GstAmt, l.FinalPremium
            ]);
        }
        return rows;
    }

    private static object?[] AnnexureTotals(CARAboveGenerateSlipViewModel m)
    {
        var contracts = AnnexureRows(m).Select(r => r[FirstAmountColumn]).OfType<decimal>().ToList();
        return
        [
            contracts.Count > 0 ? contracts.Sum() : (object?)null, m.TotalSI, m.TotalBasicPremium, m.TotalSTFI, m.TotalEQ,
            m.TotalTerrorism, m.TotalPremiumBeforeGST, m.TotalGST, m.GrandTotal
        ];
    }

    private static (string Label, decimal Amount)[] BreakUp(CARAboveGenerateSlipViewModel m) =>
    [
        ("Basic Premium", m.TotalBasicPremium),
        ("STFI Premium", m.TotalSTFI),
        ("Earthquake Premium", m.TotalEQ),
        ("NatCat Total", m.TotalNatCat),
        ("Terrorism Premium", m.TotalTerrorism),
        ("Premium Before GST", m.TotalPremiumBeforeGST),
        ("GST", m.TotalGST),
        ("Final Premium / Premium Payable", m.GrandTotal)
    ];

    private static List<string> Lines(IEnumerable<string> rows) => rows.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();

    // =========================================================================
    // EXCEL
    // =========================================================================
    // Main sheet columns A..O; the annexure uses all of them, other sections merge across.
    private static readonly double[] Widths = [6, 24, 22, 26, 14, 9, 15, 16, 14, 12, 12, 12, 16, 13, 16];
    private const int Cols = 15;

    public byte[] BuildExcel(CARAboveGenerateSlipViewModel model)
    {
        if (model == null) throw new ArgumentNullException(nameof(model));
        ExcelPackage.License.SetNonCommercialPersonal("Deepak Dubey");

        using var package = new ExcelPackage();
        BuildMainSheet(package, model);
        BuildProjectSheets(package, model);
        return package.GetAsByteArray();
    }

    private static ExcelWorksheet NewSheet(ExcelPackage package, string name, double[] widths)
    {
        var ws = package.Workbook.Worksheets.Add(name);
        ws.View.ShowGridLines = false;
        ws.Cells.Style.Font.Name = "Arial";
        ws.Cells.Style.Font.Size = 10;
        for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
        ws.PrinterSettings.Orientation = eOrientation.Landscape;
        ws.PrinterSettings.PaperSize = ePaperSize.A4;
        ws.PrinterSettings.LeftMargin = 0.3;
        ws.PrinterSettings.RightMargin = 0.3;
        ws.PrinterSettings.FitToPage = true;
        ws.PrinterSettings.FitToWidth = 1;
        ws.PrinterSettings.FitToHeight = 0;
        return ws;
    }

    private static void Border(ExcelRange r)
    {
        r.Style.Border.Top.Style = ExcelBorderStyle.Thin;
        r.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
        r.Style.Border.Left.Style = ExcelBorderStyle.Thin;
        r.Style.Border.Right.Style = ExcelBorderStyle.Thin;
        r.Style.Border.Top.Color.SetColor(System.Drawing.Color.Black);
        r.Style.Border.Bottom.Color.SetColor(System.Drawing.Color.Black);
        r.Style.Border.Left.Color.SetColor(System.Drawing.Color.Black);
        r.Style.Border.Right.Color.SetColor(System.Drawing.Color.Black);
    }

    private static void Fill(ExcelRange r, System.Drawing.Color fill, System.Drawing.Color text)
    {
        r.Style.Font.Bold = true;
        r.Style.Font.Color.SetColor(text);
        r.Style.Fill.PatternType = ExcelFillStyle.Solid;
        r.Style.Fill.BackgroundColor.SetColor(fill);
    }

    /// <summary>
    /// Writes one bordered row. Each cell spans "Span" columns from the previous one, and the row
    /// is made tall enough for the longest wrapped text (Excel does not auto-fit merged cells).
    /// </summary>
    private static void Row(ExcelWorksheet ws, int row, params (object? Value, int Span)[] cells)
    {
        int col = 1, lines = 1;
        foreach (var (value, span) in cells)
        {
            var range = ws.Cells[row, col, row, col + span - 1];
            if (span > 1) range.Merge = true;
            var first = ws.Cells[row, col];
            first.Value = value;
            range.Style.WrapText = true;
            range.Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            Border(range);
            if (value is decimal)
            {
                first.Style.Numberformat.Format = "#,##,##0.00";
                range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
            }
            else if (value is int)
            {
                range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            }
            else if (value is string text)
            {
                double width = 0;
                for (int c = col; c < col + span; c++) width += ws.Column(c).Width;
                int needed = text.Replace("\r\n", "\n").Split('\n')
                    .Sum(line => Math.Max(1, (int)Math.Ceiling(line.Length / Math.Max(1, width * 1.05))));
                lines = Math.Max(lines, needed);
            }
            col += span;
        }
        ws.Row(row).Height = Math.Max(18, 13.5 * lines + 4);
    }

    private static void Header(ExcelWorksheet ws, int row, params (object? Value, int Span)[] cells)
    {
        Row(ws, row, cells);
        var r = ws.Cells[row, 1, row, cells.Sum(c => c.Span)];
        Fill(r, HeadFill, System.Drawing.Color.White);
        r.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        r.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
    }

    private static void SectionBar(ExcelWorksheet ws, ref int row, int number, string heading)
    {
        row++;
        Row(ws, row, (number, 1), (heading, Cols - 1));
        Fill(ws.Cells[row, 1, row, Cols], TitleFill, BlueText);
        ws.Row(row).Height = 20;
        row++;
    }

    private static void Empty(ExcelWorksheet ws, ref int row, string text) => Row(ws, row++, (text, Cols));

    private static void BuildMainSheet(ExcelPackage package, CARAboveGenerateSlipViewModel m)
    {
        var ws = NewSheet(package, "RFQ", Widths);
        int row = 1;

        Row(ws, row, (Title + (string.IsNullOrWhiteSpace(m.InsuredName) ? "" : "\n" + m.InsuredName), Cols));
        Fill(ws.Cells[row, 1, row, Cols], TitleFill, BlueText);
        ws.Cells[row, 1].Style.Font.Size = 12;
        ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        ws.Row(row).Height = 34;
        row++;

        // 1. Quotation details
        SectionBar(ws, ref row, 1, "QUOTATION DETAILS");
        Header(ws, row++, ("Sr.", 1), ("Particulars", 2), ("Description", Cols - 3));
        int sr = 1;
        foreach (var (label, value) in DetailRows(m))
        {
            Row(ws, row, (sr++, 1), (label, 2), (value ?? "", Cols - 3));
            ws.Cells[row, 2].Style.Font.Bold = true;
            row++;
        }

        // 2. Details for CAR policy
        SectionBar(ws, ref row, 2, "DETAILS FOR CAR POLICY");
        if (m.Projects.Count == 0) Empty(ws, ref row, "No project details recorded.");
        foreach (var project in m.Projects)
        {
            Row(ws, row, (project.ProjectName, Cols));
            Fill(ws.Cells[row, 1, row, Cols], TotalFill, BlueText);
            row++;
            Header(ws, row++, ("Sr No", 1), ("Headings", 4), ("Amount (₹)", 3), ("Remarks", 7));
            foreach (var item in project.Rows.Where(x => !x.IsTotal))
                Row(ws, row++, (item.SrNo, 1), (item.Heading, 4), (item.Amount, 3), (item.Remarks, 7));
            Row(ws, row, ("", 1), ("Total Sum Insured", 4), (project.TotalAmount, 3), ("", 7));
            Fill(ws.Cells[row, 1, row, Cols], TotalFill, System.Drawing.Color.Black);
            row++;
        }

        // 3. Location-wise annexure + premium break-up
        SectionBar(ws, ref row, 3, "LOCATION-WISE ANNEXURE");
        if (m.Locations.Count == 0) Empty(ws, ref row, "No location data available.");
        else
        {
            Header(ws, row++, AnnexureHeads.Select(h => ((object?)h, 1)).ToArray());
            foreach (var values in AnnexureRows(m))
                Row(ws, row++, values.Select(v => (v, 1)).ToArray());
            var totals = new List<(object? Value, int Span)> { ("TOTAL", FirstAmountColumn) };
            totals.AddRange(AnnexureTotals(m).Select(v => (v, 1)));
            Row(ws, row, totals.ToArray());
            Fill(ws.Cells[row, 1, row, Cols], TotalFill, System.Drawing.Color.Black);
            row += 2;

            Header(ws, row++, ("", 1), ("Premium Break-up", 3), ("Amount (₹)", 3));
            var breakUp = BreakUp(m);
            for (int i = 0; i < breakUp.Length; i++)
            {
                Row(ws, row, ("", 1), (breakUp[i].Label, 3), (breakUp[i].Amount, 3));
                if (i == breakUp.Length - 1) Fill(ws.Cells[row, 1, row, 7], TitleFill, BlueText);
                row++;
            }
        }

        // 4 & 5. Add-on covers and clauses
        SectionBar(ws, ref row, 4, "ADD-ON COVERS");
        NameValue(ws, ref row, "Add-On Cover", "Details / Value", m.Addons.Select(x => (x.Name, x.Value)).ToList(), "No add-on covers selected.");
        SectionBar(ws, ref row, 5, "CLAUSES");
        NameValue(ws, ref row, "Clause", "Value / Description", m.Clauses.Select(x => (x.Name, x.Value)).ToList(), "No clauses selected.");

        // 6. Deductibles
        SectionBar(ws, ref row, 6, "DEDUCTIBLES");
        NameValue(ws, ref row, "Deductible", "Value", m.Deductibles.Select(x => (x.Description, x.Value)).ToList(), "Deductibles to be advised.");

        // 7 & 8. Special conditions and exclusions
        SectionBar(ws, ref row, 7, "SPECIAL CONDITIONS");
        Numbered(ws, ref row, Lines(m.SpecialConditions), "No special conditions.");
        SectionBar(ws, ref row, 8, "EXCLUSIONS");
        Numbered(ws, ref row, Lines(m.Exclusions), "No exclusions specified.");

        // 9. Notes
        SectionBar(ws, ref row, 9, "NOTES");
        Empty(ws, ref row, string.IsNullOrWhiteSpace(m.Notes) ? "-" : m.Notes.Trim());
    }

    private static void NameValue(ExcelWorksheet ws, ref int row, string nameHead, string valueHead,
        List<(string Name, string Value)> rows, string empty)
    {
        if (rows.Count == 0) { Empty(ws, ref row, empty); return; }
        Header(ws, row++, ("S.No.", 1), (nameHead, 4), (valueHead, Cols - 5));
        int i = 1;
        foreach (var (name, value) in rows) Row(ws, row++, (i++, 1), (name, 4), (value, Cols - 5));
    }

    private static void Numbered(ExcelWorksheet ws, ref int row, List<string> rows, string empty)
    {
        if (rows.Count == 0) { Empty(ws, ref row, empty); return; }
        int i = 1;
        foreach (var text in rows) Row(ws, row++, (i++, 1), (text, Cols - 1));
    }

    /// <summary>One tab per project with its Contract Price / Sum Insured break-up.</summary>
    private static void BuildProjectSheets(ExcelPackage package, CARAboveGenerateSlipViewModel m)
    {
        int index = 0;
        foreach (var project in m.Projects)
        {
            var ws = NewSheet(package, SheetName(project.ProjectName, index++), [8, 55, 22, 40]);
            int row = 1;
            Row(ws, row, ("Details for CAR Policy — " + project.ProjectName, 4));
            Fill(ws.Cells[row, 1, row, 4], TitleFill, BlueText);
            ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            ws.Row(row).Height = 24;
            row += 2;
            Header(ws, row++, ("Sr No", 1), ("Headings", 1), ("Amount (₹)", 1), ("Remarks", 1));
            foreach (var item in project.Rows.Where(x => !x.IsTotal))
                Row(ws, row++, (item.SrNo, 1), (item.Heading, 1), (item.Amount, 1), (item.Remarks, 1));
            Row(ws, row, ("", 1), ("Total Sum Insured", 1), (project.TotalAmount, 1), ("", 1));
            Fill(ws.Cells[row, 1, row, 4], TotalFill, System.Drawing.Color.Black);
        }
    }

    private static string SheetName(string? name, int index)
    {
        if (string.IsNullOrWhiteSpace(name)) name = "Project";
        foreach (char c in new[] { ':', '\\', '/', '?', '*', '[', ']' })
            name = name.Replace(c, '-');
        name = name.Trim();
        string suffix = "-" + (index + 1);
        if (name.Length > 31 - suffix.Length) name = name.Substring(0, 31 - suffix.Length);
        return name + suffix;
    }

    // =========================================================================
    // WORD (.doc via HTML)
    // =========================================================================
    public byte[] BuildWord(CARAboveGenerateSlipViewModel model)
    {
        if (model == null) throw new ArgumentNullException(nameof(model));
        var m = model;
        var sb = new StringBuilder(32 * 1024);
        sb.Append("<!DOCTYPE html><html xmlns:o='urn:schemas-microsoft-com:office:office' xmlns:w='urn:schemas-microsoft-com:office:word' xmlns='http://www.w3.org/TR/REC-html40'>");
        sb.Append("<head><meta http-equiv='Content-Type' content='text/html; charset=utf-8'/><meta name='ProgId' content='Word.Document'/><style>");
        sb.Append("@page Section1 { size:11.69in 8.27in; margin:0.45in; mso-page-orientation:landscape; } div.Section1 { page:Section1; }");
        sb.Append("body{font-family:Arial,Helvetica,sans-serif;color:#111827;font-size:10pt;}");
        sb.Append("h1{color:#0739b8;font-size:15pt;background:#C9D8F0;padding:8pt 12pt;border:1pt solid #A0B8D8;text-align:center;}");
        sb.Append("h2{color:#0739b8;font-size:12pt;border-bottom:2pt solid #0739b8;padding-bottom:3pt;margin-top:16pt;}");
        sb.Append("h3{color:#0739b8;font-size:10pt;margin:10pt 0 4pt;}");
        sb.Append("table{width:100%;border-collapse:collapse;font-size:9pt;margin-bottom:8pt;}");
        sb.Append("th{background:#0739b8;color:#fff;border:1pt solid #000;padding:4pt;text-align:center;}");
        sb.Append("td{border:1pt solid #000;padding:4pt;vertical-align:top;}");
        sb.Append("td.c{text-align:center;width:36pt;}td.r{text-align:right;}td.l{font-weight:bold;width:190pt;}");
        sb.Append("tr.t td{font-weight:bold;background:#EAF1FF;} table.annex{font-size:7pt;} table.annex td,table.annex th{padding:2pt;}");
        sb.Append(".s{color:#6b7280;font-size:8.5pt;}</style></head><body><div class='Section1'>");

        sb.Append("<h1>").Append(H(Title));
        if (!string.IsNullOrWhiteSpace(m.InsuredName))
            sb.Append("<br/><span style='font-size:10pt;font-weight:normal'>").Append(H(m.InsuredName)).Append("</span>");
        sb.Append("</h1>");

        WordHeading(sb, 1, "QUOTATION DETAILS");
        sb.Append("<table><thead><tr><th style='width:36pt'>Sr.</th><th style='width:190pt'>Particulars</th><th>Description</th></tr></thead><tbody>");
        int sr = 1;
        foreach (var (label, value) in DetailRows(m))
            sb.Append("<tr><td class='c'>").Append(sr++).Append("</td><td class='l'>").Append(H(label)).Append("</td><td>").Append(HM(value)).Append("</td></tr>");
        sb.Append("</tbody></table>");

        WordHeading(sb, 2, "DETAILS FOR CAR POLICY");
        if (m.Projects.Count == 0) WordEmpty(sb, "No project details recorded.");
        foreach (var project in m.Projects)
        {
            sb.Append("<h3>").Append(H(project.ProjectName)).Append("</h3>");
            sb.Append("<table><thead><tr><th style='width:40pt'>Sr No</th><th>Headings</th><th style='width:120pt'>Amount (Rs.)</th><th>Remarks</th></tr></thead><tbody>");
            foreach (var item in project.Rows.Where(x => !x.IsTotal))
                sb.Append("<tr><td class='c'>").Append(H(item.SrNo)).Append("</td><td>").Append(H(item.Heading))
                  .Append("</td><td class='r'>").Append(Money(item.Amount)).Append("</td><td>").Append(HM(item.Remarks)).Append("</td></tr>");
            sb.Append("<tr class='t'><td></td><td>Total Sum Insured</td><td class='r'>").Append(Money(project.TotalAmount)).Append("</td><td></td></tr></tbody></table>");
        }

        WordHeading(sb, 3, "LOCATION-WISE ANNEXURE");
        if (m.Locations.Count == 0) WordEmpty(sb, "No location data available.");
        else
        {
            sb.Append("<table class='annex'><thead><tr>");
            foreach (var head in AnnexureHeads) sb.Append("<th>").Append(H(head)).Append("</th>");
            sb.Append("</tr></thead><tbody>");
            foreach (var values in AnnexureRows(m))
            {
                sb.Append("<tr>");
                foreach (var v in values) sb.Append(v is decimal ? "<td class='r'>" : "<td>").Append(H(Text(v))).Append("</td>");
                sb.Append("</tr>");
            }
            sb.Append("<tr class='t'><td colspan='").Append(FirstAmountColumn).Append("'>TOTAL</td>");
            foreach (var v in AnnexureTotals(m)) sb.Append("<td class='r'>").Append(H(Text(v))).Append("</td>");
            sb.Append("</tr></tbody></table>");

            sb.Append("<table style='width:55%'><thead><tr><th>Premium Break-up</th><th>Amount (Rs.)</th></tr></thead><tbody>");
            var breakUp = BreakUp(m);
            for (int i = 0; i < breakUp.Length; i++)
                sb.Append(i == breakUp.Length - 1 ? "<tr class='t'><td>" : "<tr><td>").Append(H(breakUp[i].Label))
                  .Append("</td><td class='r'>").Append(Money(breakUp[i].Amount)).Append("</td></tr>");
            sb.Append("</tbody></table>");
        }

        WordHeading(sb, 4, "ADD-ON COVERS");
        WordNameValue(sb, "Add-On Cover", "Details / Value", m.Addons.Select(x => (x.Name, x.Value)).ToList(), "No add-on covers selected.");
        WordHeading(sb, 5, "CLAUSES");
        WordNameValue(sb, "Clause", "Value / Description", m.Clauses.Select(x => (x.Name, x.Value)).ToList(), "No clauses selected.");
        WordHeading(sb, 6, "DEDUCTIBLES");
        WordNameValue(sb, "Deductible", "Value", m.Deductibles.Select(x => (x.Description, x.Value)).ToList(), "Deductibles to be advised.");
        WordHeading(sb, 7, "SPECIAL CONDITIONS");
        WordNumbered(sb, Lines(m.SpecialConditions), "No special conditions.");
        WordHeading(sb, 8, "EXCLUSIONS");
        WordNumbered(sb, Lines(m.Exclusions), "No exclusions specified.");
        WordHeading(sb, 9, "NOTES");
        sb.Append("<p>").Append(HM(string.IsNullOrWhiteSpace(m.Notes) ? "-" : m.Notes.Trim())).Append("</p>");

        sb.Append("</div></body></html>");
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    private static void WordHeading(StringBuilder sb, int number, string text) =>
        sb.Append("<h2>").Append(number).Append(". ").Append(H(text)).Append("</h2>");

    private static void WordEmpty(StringBuilder sb, string text) => sb.Append("<p class='s'>").Append(H(text)).Append("</p>");

    private static void WordNameValue(StringBuilder sb, string nameHead, string valueHead, List<(string Name, string Value)> rows, string empty)
    {
        if (rows.Count == 0) { WordEmpty(sb, empty); return; }
        sb.Append("<table><thead><tr><th style='width:36pt'>S.No.</th><th>").Append(H(nameHead)).Append("</th><th>").Append(H(valueHead)).Append("</th></tr></thead><tbody>");
        int i = 1;
        foreach (var (name, value) in rows)
            sb.Append("<tr><td class='c'>").Append(i++).Append("</td><td>").Append(HM(name)).Append("</td><td>").Append(HM(value)).Append("</td></tr>");
        sb.Append("</tbody></table>");
    }

    private static void WordNumbered(StringBuilder sb, List<string> rows, string empty)
    {
        if (rows.Count == 0) { WordEmpty(sb, empty); return; }
        sb.Append("<table><tbody>");
        int i = 1;
        foreach (var text in rows)
            sb.Append("<tr><td class='c'>").Append(i++).Append("</td><td>").Append(HM(text)).Append("</td></tr>");
        sb.Append("</tbody></table>");
    }

    // =========================================================================
    // PDF (iTextSharp, landscape A4)
    // =========================================================================
    private static readonly BaseColor PdfBlue = new(7, 57, 184);
    private static readonly BaseColor PdfTitle = new(201, 216, 240);
    private static readonly BaseColor PdfTotal = new(234, 241, 255);

    private static Font PdfFont(float size, bool bold = false, BaseColor? color = null) =>
        new(Font.FontFamily.HELVETICA, size, bold ? Font.BOLD : Font.NORMAL, color ?? BaseColor.BLACK);

    public byte[] BuildPdf(CARAboveGenerateSlipViewModel model)
    {
        if (model == null) throw new ArgumentNullException(nameof(model));
        var m = model;
        using var ms = new MemoryStream();
        using (var doc = new Document(PageSize.A4.Rotate(), 24f, 24f, 32f, 32f))
        {
            PdfWriter.GetInstance(doc, ms);
            doc.Open();

            var title = new PdfPTable(1) { WidthPercentage = 100 };
            title.AddCell(new PdfPCell(new Phrase(Title + (string.IsNullOrWhiteSpace(m.InsuredName) ? "" : "\n" + m.InsuredName), PdfFont(13, true, PdfBlue)))
            { BackgroundColor = PdfTitle, Padding = 8, HorizontalAlignment = Element.ALIGN_CENTER });
            doc.Add(title);

            PdfHeading(doc, 1, "QUOTATION DETAILS");
            var details = PdfGrid([6f, 26f, 68f], 8f, "Sr.", "Particulars", "Description");
            int sr = 1;
            foreach (var (label, value) in DetailRows(m))
            {
                Cell(details, (sr++).ToString(), align: Element.ALIGN_CENTER);
                Cell(details, label, bold: true);
                Cell(details, value);
            }
            doc.Add(details);

            PdfHeading(doc, 2, "DETAILS FOR CAR POLICY");
            if (m.Projects.Count == 0) PdfEmpty(doc, "No project details recorded.");
            foreach (var project in m.Projects)
            {
                doc.Add(new Paragraph(project.ProjectName, PdfFont(9, true, PdfBlue)) { SpacingAfter = 3 });
                var table = PdfGrid([8f, 42f, 18f, 32f], 8f, "Sr No", "Headings", "Amount (Rs.)", "Remarks");
                foreach (var item in project.Rows.Where(x => !x.IsTotal))
                {
                    Cell(table, item.SrNo, align: Element.ALIGN_CENTER);
                    Cell(table, item.Heading);
                    Cell(table, Money(item.Amount), align: Element.ALIGN_RIGHT);
                    Cell(table, item.Remarks);
                }
                Cell(table, "", fill: PdfTotal);
                Cell(table, "Total Sum Insured", bold: true, fill: PdfTotal);
                Cell(table, Money(project.TotalAmount), bold: true, align: Element.ALIGN_RIGHT, fill: PdfTotal);
                Cell(table, "", fill: PdfTotal);
                doc.Add(table);
            }

            PdfHeading(doc, 3, "LOCATION-WISE ANNEXURE");
            if (m.Locations.Count == 0) PdfEmpty(doc, "No location data available.");
            else
            {
                var table = PdfGrid([3.5f, 10f, 8f, 9f, 6f, 4.5f, 7.5f, 7.5f, 6.5f, 6f, 6f, 6f, 7.5f, 6f, 7.5f], 6.5f, AnnexureHeads);
                foreach (var values in AnnexureRows(m))
                    foreach (var v in values)
                        Cell(table, Text(v), size: 6.5f, align: v is decimal ? Element.ALIGN_RIGHT : Element.ALIGN_LEFT);
                table.AddCell(new PdfPCell(new Phrase("TOTAL", PdfFont(6.5f, true))) { Colspan = FirstAmountColumn, BackgroundColor = PdfTotal, Padding = 3 });
                foreach (var v in AnnexureTotals(m))
                    Cell(table, Text(v), bold: true, size: 6.5f, align: Element.ALIGN_RIGHT, fill: PdfTotal);
                doc.Add(table);

                var breakTable = PdfGrid([68f, 32f], 8f, "Premium Break-up", "Amount (Rs.)");
                breakTable.WidthPercentage = 50;
                breakTable.HorizontalAlignment = Element.ALIGN_LEFT;
                breakTable.KeepTogether = true;
                var breakUp = BreakUp(m);
                for (int i = 0; i < breakUp.Length; i++)
                {
                    bool final = i == breakUp.Length - 1;
                    Cell(breakTable, breakUp[i].Label, bold: final, fill: final ? PdfTitle : null);
                    Cell(breakTable, Money(breakUp[i].Amount), bold: final, align: Element.ALIGN_RIGHT, fill: final ? PdfTitle : null);
                }
                doc.Add(breakTable);
            }

            PdfHeading(doc, 4, "ADD-ON COVERS");
            PdfNameValue(doc, "Add-On Cover", "Details / Value", m.Addons.Select(x => (x.Name, x.Value)).ToList(), "No add-on covers selected.");
            PdfHeading(doc, 5, "CLAUSES");
            PdfNameValue(doc, "Clause", "Value / Description", m.Clauses.Select(x => (x.Name, x.Value)).ToList(), "No clauses selected.");
            PdfHeading(doc, 6, "DEDUCTIBLES");
            PdfNameValue(doc, "Deductible", "Value", m.Deductibles.Select(x => (x.Description, x.Value)).ToList(), "Deductibles to be advised.");
            PdfHeading(doc, 7, "SPECIAL CONDITIONS");
            PdfNumbered(doc, Lines(m.SpecialConditions), "No special conditions.");
            PdfHeading(doc, 8, "EXCLUSIONS");
            PdfNumbered(doc, Lines(m.Exclusions), "No exclusions specified.");
            PdfHeading(doc, 9, "NOTES");
            doc.Add(new Paragraph(string.IsNullOrWhiteSpace(m.Notes) ? "-" : m.Notes.Trim(), PdfFont(9)));

            doc.Close();
        }
        return ms.ToArray();
    }

    private static void PdfHeading(Document doc, int number, string text) =>
        doc.Add(new Paragraph(number + ". " + text, PdfFont(11, true, PdfBlue)) { SpacingBefore = 10, SpacingAfter = 5 });

    private static void PdfEmpty(Document doc, string text) => doc.Add(new Paragraph(text, PdfFont(8.5f)));

    private static PdfPTable PdfGrid(float[] widths, float size, params string[] headers)
    {
        var table = new PdfPTable(widths) { WidthPercentage = 100, SpacingAfter = 6, HeaderRows = 1, SplitLate = false };
        foreach (var head in headers)
            table.AddCell(new PdfPCell(new Phrase(head, PdfFont(size, true, BaseColor.WHITE)))
            { BackgroundColor = PdfBlue, Padding = 3, HorizontalAlignment = Element.ALIGN_CENTER });
        return table;
    }

    private static void Cell(PdfPTable table, string? text, bool bold = false, int align = Element.ALIGN_LEFT,
        BaseColor? fill = null, float size = 8f)
    {
        var cell = new PdfPCell(new Phrase(text ?? "", PdfFont(size, bold))) { Padding = 3, HorizontalAlignment = align };
        if (fill != null) cell.BackgroundColor = fill;
        table.AddCell(cell);
    }

    private static void PdfNameValue(Document doc, string nameHead, string valueHead, List<(string Name, string Value)> rows, string empty)
    {
        if (rows.Count == 0) { PdfEmpty(doc, empty); return; }
        var table = PdfGrid([6f, 40f, 54f], 8f, "S.No.", nameHead, valueHead);
        int i = 1;
        foreach (var (name, value) in rows)
        {
            Cell(table, (i++).ToString(), align: Element.ALIGN_CENTER);
            Cell(table, name);
            Cell(table, value);
        }
        doc.Add(table);
    }

    private static void PdfNumbered(Document doc, List<string> rows, string empty)
    {
        if (rows.Count == 0) { PdfEmpty(doc, empty); return; }
        var table = new PdfPTable(new[] { 6f, 94f }) { WidthPercentage = 100, SpacingAfter = 6, SplitLate = false };
        int i = 1;
        foreach (var text in rows)
        {
            Cell(table, (i++).ToString(), align: Element.ALIGN_CENTER);
            Cell(table, text);
        }
        doc.Add(table);
    }

    // =========================================================================
    // COMMON
    // =========================================================================
    private static string Money(decimal value) => value.ToString("N2", India);

    private static string Text(object? value) => value switch
    {
        null => "-",
        decimal d => Money(d),
        _ => value.ToString() ?? ""
    };

    private static string H(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    private static string HM(string? value) => H(value).Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "<br/>");
}
