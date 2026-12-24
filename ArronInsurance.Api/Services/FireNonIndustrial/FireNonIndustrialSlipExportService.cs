using System.Drawing;
using System.Globalization;
using System.Net;
using System.Text;
using IAR.MVC10.Models.FireNonIndustrial;
using iTextSharp.text;
using iTextSharp.text.pdf;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using PdfBaseColor = iTextSharp.text.BaseColor;
using PdfDocument = iTextSharp.text.Document;
using PdfFont = iTextSharp.text.Font;
using PdfPageSize = iTextSharp.text.PageSize;
using PdfParagraph = iTextSharp.text.Paragraph;
using PdfWriter = iTextSharp.text.pdf.PdfWriter;

namespace IAR.MVC10.Services.FireNonIndustrial;

/// <summary>
/// Excel / Word / PDF builders for the Fire NON-INDUSTRIAL POLICY quote slip.
/// Same look, libraries (EPPlus + iTextSharp + Word-HTML) and section order as IAR's
/// GenerateSlipExportService, using the NON-INDUSTRIAL POLICY RFQ fields and Annexure columns.
/// Static on purpose: no new dependency-injection registration is needed.
/// </summary>
public static class FireNonIndustrialSlipExport
{
    private static readonly CultureInfo India = new("hi-IN");
    private const string RfqTitle = "RFQ - NON-INDUSTRIAL POLICY";

    private static IEnumerable<(string Label, string Value)> RfqRows(FireNonIndustrialSlipViewModel m) => new[]
    {
        ("Quote Number", m.UniqueNumber),
        ("Name of Insured:", m.InsuredName),
        ("Correspondence Address", m.Address),
        ("Occupancy", m.Occupancy),
        ("Policy Period", m.PolicyPeriod),
        ("Previous Policy No.", m.PreviousPolicyNumber),
        ("Previous Policy Date", m.PreviousPolicyDate),
        ("Subject Matter Insured", m.SubjectMatter),
        ("Coverage", m.Coverage),
        ("Sum Insured (Bifurcation in Annexure 1)", m.TotalSumInsured.ToString("N0", India))
    }.Where(x => !string.IsNullOrWhiteSpace(x.Item2) || x.Item1 is "Quote Number" or "Name of Insured:");

    private static string N0(decimal v) => v.ToString("N0", India);
    private static string N2(decimal v) => v.ToString("N2", India);

    private static int WrappedLineCount(string? text, int charactersPerLine)
    {
        if (string.IsNullOrEmpty(text)) return 1;

        var lineCount = 0;
        foreach (var paragraph in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var paragraphLines = 1;
            var lineLength = 0;
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (word.Length > charactersPerLine)
                {
                    if (lineLength > 0) paragraphLines++;
                    paragraphLines += (word.Length - 1) / charactersPerLine;
                    lineLength = (word.Length - 1) % charactersPerLine + 1;
                }
                else if (lineLength == 0)
                {
                    lineLength = word.Length;
                }
                else if (lineLength + 1 + word.Length <= charactersPerLine)
                {
                    lineLength += 1 + word.Length;
                }
                else
                {
                    paragraphLines++;
                    lineLength = word.Length;
                }
            }
            lineCount += paragraphLines;
        }
        return lineCount;
    }

    // =====================================================================
    // EXCEL
    // =====================================================================
    public static byte[] BuildExcel(FireNonIndustrialSlipViewModel m)
    {
        ExcelPackage.License.SetNonCommercialPersonal("Deepak Dubey");   // same licence call as IAR export
        using var package = new ExcelPackage();
        var head = Color.FromArgb(0xC9, 0xD8, 0xF0);

        // ---------------- Sheet 1: RFQ, add-ons, clauses, special conditions, notes ----------------
        var ws = package.Workbook.Worksheets.Add("RFQ");
        ws.View.ShowGridLines = false;
        ws.Cells.Style.Font.Name = "Arial"; ws.Cells.Style.Font.Size = 10;
        ws.Column(1).Width = 8; ws.Column(1).Style.WrapText = false; ws.Column(1).Style.VerticalAlignment = ExcelVerticalAlignment.Center;
        ws.Column(2).Width = 38; ws.Column(3).Width = 60;
        var r = 1;

        ws.Cells[r, 1, r, 3].Merge = true;
        ws.Cells[r, 1].Value = "REQUEST FOR QUOTE - NON-INDUSTRIAL POLICY POLICY";
        Box(ws.Cells[r, 1, r, 3], head, true, ExcelHorizontalAlignment.Center); r++;

        for (var c = 1; c <= 3; c++) ws.Cells[r, c].Value = new[] { "S.No.", "Particulars", "Description" }[c - 1];
        Box(ws.Cells[r, 1, r, 3], null, true, ExcelHorizontalAlignment.Left); r++;

        var n = 1;
        foreach (var (label, value) in RfqRows(m))
        {
            var isSumInsured = label == "Sum Insured (Bifurcation in Annexure 1)";
            ws.Cells[r, 1].Value = n++; ws.Cells[r, 2].Value = label; ws.Cells[r, 3].Value = isSumInsured ? "Values in INR" : value ?? "";
            Box(ws.Cells[r, 1, r, 3], null, false, ExcelHorizontalAlignment.Left);
            ws.Cells[r, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            ws.Cells[r, 1, r, 2].Style.Font.Bold = true;
            ws.Cells[r, 1].Style.WrapText = false;
            ws.Cells[r, 3].Style.WrapText = true; ws.Cells[r, 1, r, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            ws.Cells[r, 1].Style.VerticalAlignment = ExcelVerticalAlignment.Center;
            r++;
            if (isSumInsured)
            {
                ws.Cells[r, 1].Value = "";
                ws.Cells[r, 2].Value = "";
                ws.Cells[r, 3].Value = value ?? "";
                Box(ws.Cells[r, 1, r, 3], null, true, ExcelHorizontalAlignment.Right);
                ws.Cells[r, 3].Style.Numberformat.Format = "#,##0";
                ws.Cells[r, 3].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
                r++;
            }
        }

        if (m.HasAddons)
        {
            ws.Cells[r, 1].Value = n++; ws.Cells[r, 2].Value = "ADD ON COVER:"; ws.Cells[r, 3].Value = "Values";
            Box(ws.Cells[r, 1, r, 3], head, true, ExcelHorizontalAlignment.Left); r++;
            foreach (var a in m.Addons)
            {
                ws.Cells[r, 2].Value = a.AddonName; ws.Cells[r, 3].Value = a.AddonValue;
                Box(ws.Cells[r, 1, r, 3], null, false, ExcelHorizontalAlignment.Left);
                ws.Cells[r, 1].Style.WrapText = false;
                ws.Cells[r, 2, r, 3].Style.WrapText = true;
                ws.Cells[r, 1, r, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
                ws.Cells[r, 1].Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                var nameLines = WrappedLineCount(a.AddonName, 38);
                var valueLines = WrappedLineCount(a.AddonValue, 60);
                ws.Row(r).Height = Math.Max(15, 15 * Math.Max(nameLines, valueLines));
                r++;
            }
        }
        if (m.HasClauses)
        {
            ws.Cells[r, 1].Value = n++; ws.Cells[r, 2, r, 3].Merge = true; ws.Cells[r, 2].Value = "Clauses";
            Box(ws.Cells[r, 1, r, 3], head, true, ExcelHorizontalAlignment.Left); r++;
            foreach (var c in m.Clauses)
            {
                ws.Cells[r, 2, r, 3].Merge = true; ws.Cells[r, 2].Value = c;
                Box(ws.Cells[r, 1, r, 3], null, false, ExcelHorizontalAlignment.Left);
                ws.Cells[r, 2].Style.WrapText = true; ws.Cells[r, 1, r, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
                ws.Row(r).Height = Math.Max(15, 15 * (1 + (c?.Length ?? 0) / 95)); r++;
            }
        }
        foreach (var (title, text, show) in new[] { ("Special Conditions", m.SpecialConditions, m.HasSpecialConditions), ("Deductibles", "", m.HasDeductibles), ("Notes", m.Notes, m.HasNotes) })
        {
            if (!show) continue;
            if (title == "Deductibles")
            {
                ws.Cells[r, 1].Value = n++; ws.Cells[r, 2, r, 3].Merge = true; ws.Cells[r, 2].Value = "Deductibles";
                Box(ws.Cells[r, 1, r, 3], head, true, ExcelHorizontalAlignment.Left); r++;
                foreach (var d in m.Deductibles)
                {
                    ws.Cells[r, 2].Value = d.Deductible; ws.Cells[r, 3].Value = d.DeductibleValue;
                    Box(ws.Cells[r, 1, r, 3], null, false, ExcelHorizontalAlignment.Left);
                    ws.Cells[r, 2, r, 3].Style.WrapText = true; ws.Cells[r, 1, r, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
                    ws.Row(r).Height = Math.Max(15, 15 * (1 + (d.DeductibleValue?.Length ?? 0) / 60)); r++;
                }
                continue;
            }
            ws.Cells[r, 1].Value = n++; ws.Cells[r, 2, r, 3].Merge = true; ws.Cells[r, 2].Value = title;
            Box(ws.Cells[r, 1, r, 3], head, true, ExcelHorizontalAlignment.Left); r++;
            ws.Cells[r, 2, r, 3].Merge = true; ws.Cells[r, 2].Value = text;
            Box(ws.Cells[r, 1, r, 3], null, false, ExcelHorizontalAlignment.Left);
            ws.Cells[r, 2].Style.WrapText = true; ws.Cells[r, 1, r, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            ws.Row(r).Height = Math.Max(15, 15 * (1 + text.Length / 95 + text.Count(ch => ch == '\n'))); r++;
        }

        // ---------------- Sheet 2: Annexure A ----------------
        var ws2 = package.Workbook.Worksheets.Add("Annexure A");
        ws2.View.ShowGridLines = false;
        ws2.Cells.Style.Font.Name = "Arial"; ws2.Cells.Style.Font.Size = 10;
        var widths = new[] { 8d, 34d, 20d, 22d, 22d, 24d, 20d, 22d, 22d };
        for (var c = 0; c < widths.Length; c++) ws2.Column(c + 1).Width = widths[c];
        var ar = 1;
        ws2.Cells[ar, 1, ar, 9].Merge = true; ws2.Cells[ar, 1].Value = "ANNEXURE A - Location Wise Sum Insured Bifurcation";
        Box(ws2.Cells[ar, 1, ar, 9], head, true, ExcelHorizontalAlignment.Center); ar++;
        var hdr = new[] { "Sr. No.", "Location / Company Name", "Building Amount (₹)", "Plant & Machinery (₹)", "Stock & Stock in Process (₹)", "Furniture, Fixture And Fittings (₹)", "Other Contents (₹)", "Total Sum Insured (₹)", "Premium Payable (₹)" };
        for (var c = 0; c < hdr.Length; c++) ws2.Cells[ar, c + 1].Value = hdr[c];
        Box(ws2.Cells[ar, 1, ar, 9], head, true, ExcelHorizontalAlignment.Center); ar++;
        foreach (var x in m.Locations)
        {
            ws2.Cells[ar, 1].Value = x.SrNo; ws2.Cells[ar, 2].Value = x.CompanyName;
            ws2.Cells[ar, 3].Value = x.Building; ws2.Cells[ar, 4].Value = x.PlantAndMachinery;
            ws2.Cells[ar, 5].Value = x.Stock; ws2.Cells[ar, 6].Value = x.Furniture;
            ws2.Cells[ar, 7].Value = x.OtherContents; ws2.Cells[ar, 8].Value = x.TotalSumInsured; ws2.Cells[ar, 9].Value = x.PremiumPayable;
            Box(ws2.Cells[ar, 1, ar, 9], null, false, ExcelHorizontalAlignment.Right);
            ws2.Cells[ar, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            ws2.Cells[ar, 2].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
            ws2.Cells[ar, 3, ar, 9].Style.Numberformat.Format = "#,##0.00"; ar++;
        }
        ws2.Cells[ar, 1, ar, 2].Merge = true; ws2.Cells[ar, 1].Value = "TOTAL";
        ws2.Cells[ar, 3].Value = m.TotalBuilding; ws2.Cells[ar, 4].Value = m.TotalPlantAndMachinery;
        ws2.Cells[ar, 5].Value = m.TotalStock; ws2.Cells[ar, 6].Value = m.TotalFurniture;
        ws2.Cells[ar, 7].Value = m.TotalOtherContents; ws2.Cells[ar, 8].Value = m.TotalSumInsured; ws2.Cells[ar, 9].Value = m.TotalPremiumPayable;
        Box(ws2.Cells[ar, 1, ar, 9], head, true, ExcelHorizontalAlignment.Right);
        ws2.Cells[ar, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        ws2.Cells[ar, 3, ar, 9].Style.Numberformat.Format = "#,##0.00";

        // ---------------- Sheet 3: Claim experience ----------------
        if (m.HasClaims)
        {
            var ws3 = package.Workbook.Worksheets.Add("Claim Experience");
            ws3.View.ShowGridLines = false;
            ws3.Cells.Style.Font.Name = "Arial"; ws3.Cells.Style.Font.Size = 10;
            ws3.Column(1).Width = 14; ws3.Column(2).Width = 20; ws3.Column(3).Width = 20; ws3.Column(4).Width = 16;
            var cr = 1;
            foreach (var company in m.ClaimCompanies)
            {
                ws3.Cells[cr, 1, cr, 4].Merge = true; ws3.Cells[cr, 1].Value = company.CompanyName;
                Box(ws3.Cells[cr, 1, cr, 4], head, true, ExcelHorizontalAlignment.Left); cr++;
                var ch = new[] { "Year", "Premium bef. GST", "Incurred Claims", "Claims Ratio" };
                for (var c = 0; c < 4; c++) ws3.Cells[cr, c + 1].Value = ch[c];
                Box(ws3.Cells[cr, 1, cr, 4], head, true, ExcelHorizontalAlignment.Center); cr++;
                foreach (var row in company.Rows)
                {
                    ws3.Cells[cr, 1].Value = row.Year; ws3.Cells[cr, 2].Value = row.Premium; ws3.Cells[cr, 3].Value = row.Incurred;
                    ws3.Cells[cr, 4].Value = row.Ratio / 100m;
                    Box(ws3.Cells[cr, 1, cr, 4], row.IsTotal ? head : null, row.IsTotal, ExcelHorizontalAlignment.Right);
                    ws3.Cells[cr, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                    ws3.Cells[cr, 2, cr, 3].Style.Numberformat.Format = "#,##0.000"; ws3.Cells[cr, 4].Style.Numberformat.Format = "0.00%"; cr++;
                }
                cr++;
            }
        }
        return package.GetAsByteArray();
    }

    private static void Box(ExcelRange rng, Color? fill, bool bold, ExcelHorizontalAlignment h)
    {
        rng.Style.Font.Name = "Arial"; rng.Style.Font.Bold = bold; rng.Style.Font.Color.SetColor(Color.Black);
        rng.Style.HorizontalAlignment = h; rng.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
        if (fill.HasValue) { rng.Style.Fill.PatternType = ExcelFillStyle.Solid; rng.Style.Fill.BackgroundColor.SetColor(fill.Value); }
        var b = rng.Style.Border;
        b.Top.Style = b.Bottom.Style = b.Left.Style = b.Right.Style = ExcelBorderStyle.Thin;
        b.Top.Color.SetColor(Color.Black); b.Bottom.Color.SetColor(Color.Black); b.Left.Color.SetColor(Color.Black); b.Right.Color.SetColor(Color.Black);
    }

    // =====================================================================
    // WORD (HTML-based .doc, same technique as IAR)
    // =====================================================================
    public static byte[] BuildWord(FireNonIndustrialSlipViewModel m)
    {
        static string Enc(string? v) => WebUtility.HtmlEncode(v ?? "").Replace("\r\n", "\n").Replace("\n", "<br/>");
        static void Td(StringBuilder sb, string? v, string cls = "") => sb.Append("<td").Append(cls == "" ? "" : $" class='{cls}'").Append('>').Append(Enc(v)).Append("</td>");

        var sb = new StringBuilder();
        sb.Append(@"<html xmlns:o='urn:schemas-microsoft-com:office:office' xmlns:w='urn:schemas-microsoft-com:office:word' xmlns='http://www.w3.org/TR/REC-html40'>
<head><meta charset='utf-8'/><style>
body { font-family: Arial, Helvetica, sans-serif; color:#10184f; font-size:12px; }
h2 { color:#0638bd; font-size:16px; border-bottom:2px solid #0638bd; padding-bottom:4px; }
table { width:100%; border-collapse:collapse; font-size:11px; margin-bottom:14px; }
th { background:#f3f7fd; color:#0a278d; border:1px solid #dce4f0; padding:8px; text-align:center; }
td { border:1px solid #dce4f0; padding:8px; vertical-align:top; }
.label { font-weight:bold; width:220px; } .num { text-align:right; } .total td { font-weight:bold; background:#f5f8fc; }
</style></head><body>");

        sb.Append("<h2>1. ").Append(RfqTitle).Append("</h2><table>");
        var i = 1;
        foreach (var (label, value) in RfqRows(m))
        {
            var isSumInsured = label == "Sum Insured (Bifurcation in Annexure 1)";
            sb.Append("<tr><td>").Append(i++).Append("</td><td class='label'>").Append(Enc(label)).Append("</td><td>")
                .Append(Enc(isSumInsured ? "Values in INR" : value)).Append("</td></tr>");
            if (isSumInsured)
                sb.Append("<tr><td></td><td></td><td class='num'><b>").Append(Enc(value)).Append("</b></td></tr>");
        }
        sb.Append("</table>");

        sb.Append("<h2>2. ANNEXURE A</h2><table><thead><tr>");
        foreach (var h in new[] { "Sr. No.", "Location / Company Name", "Building Amount (₹)", "Plant & Machinery (₹)", "Stock & Stock in Process (₹)", "Furniture, Fixture And Fittings (₹)", "Other Contents (₹)", "Total Sum Insured (₹)", "Premium Payable (₹)" })
            sb.Append("<th>").Append(Enc(h)).Append("</th>");
        sb.Append("</tr></thead><tbody>");
        foreach (var x in m.Locations)
        {
            sb.Append("<tr>"); Td(sb, x.SrNo.ToString()); Td(sb, x.CompanyName);
            Td(sb, N0(x.Building), "num"); Td(sb, N0(x.PlantAndMachinery), "num"); Td(sb, N0(x.Stock), "num"); Td(sb, N0(x.Furniture), "num"); Td(sb, N0(x.OtherContents), "num"); Td(sb, N0(x.TotalSumInsured), "num"); Td(sb, N0(x.PremiumPayable), "num");
            sb.Append("</tr>");
        }
        sb.Append("<tr class='total'><td colspan='2'>TOTAL</td>");
        foreach (var t in new[] { m.TotalBuilding, m.TotalPlantAndMachinery, m.TotalStock, m.TotalFurniture, m.TotalOtherContents, m.TotalSumInsured, m.TotalPremiumPayable }) Td(sb, N0(t), "num");
        sb.Append("</tr></tbody></table>");

        if (m.HasClaims)
        {
            sb.Append("<h2>3. NON-INDUSTRIAL POLICY POLICY CLAIM EXPERIENCE</h2><table><thead><tr><th>Company</th><th>Year</th><th>Premium bef. GST</th><th>Incurred Claims</th><th>Claims Ratio</th></tr></thead><tbody>");
            foreach (var company in m.ClaimCompanies)
                foreach (var row in company.Rows)
                {
                    sb.Append("<tr").Append(row.IsTotal ? " class='total'" : "").Append('>');
                    Td(sb, company.CompanyName); Td(sb, row.Year); Td(sb, row.Premium.ToString("N3", India), "num");
                    Td(sb, row.Incurred.ToString("N3", India), "num"); Td(sb, N2(row.Ratio) + "%", "num");
                    sb.Append("</tr>");
                }
            sb.Append("</tbody></table>");
        }
        if (m.HasAddons)
        {
            sb.Append("<h2>4. ADD ON COVERS</h2><table><thead><tr><th>Add On Cover</th><th>Values / Limit</th></tr></thead><tbody>");
            foreach (var a in m.Addons) { sb.Append("<tr>"); Td(sb, a.AddonName); Td(sb, a.AddonValue); sb.Append("</tr>"); }
            sb.Append("</tbody></table>");
        }
        if (m.HasClauses)
        {
            sb.Append("<h2>5. CLAUSES</h2><ul>");
            foreach (var c in m.Clauses) sb.Append("<li>").Append(Enc(c)).Append("</li>");
            sb.Append("</ul>");
        }
        if (m.HasSpecialConditions) sb.Append("<h2>6. SPECIAL CONDITIONS</h2><div>").Append(Enc(m.SpecialConditions)).Append("</div>");
        if (m.HasDeductibles)
        {
            sb.Append("<h2>7. DEDUCTIBLES</h2><table><thead><tr><th>Deductible</th><th>Deductible Value</th></tr></thead><tbody>");
            foreach (var d in m.Deductibles) { sb.Append("<tr>"); Td(sb, d.Deductible); Td(sb, d.DeductibleValue); sb.Append("</tr>"); }
            sb.Append("</tbody></table>");
        }
        if (m.HasNotes) sb.Append("<h2>8. NOTES</h2><div>").Append(Enc(m.Notes)).Append("</div>");
        sb.Append("</body></html>");
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    // =====================================================================
    // PDF (iTextSharp, same fonts / colours as IAR)
    // =====================================================================
    public static byte[] BuildPdf(FireNonIndustrialSlipViewModel m)
    {
        using var ms = new MemoryStream();
        using var document = new PdfDocument(PdfPageSize.A4, 30f, 30f, 30f, 35f);
        PdfWriter.GetInstance(document, ms);
        document.Open();

        var titleFont = FontFactory.GetFont(FontFactory.HELVETICA_BOLD, 14f, PdfFont.BOLD, new PdfBaseColor(7, 56, 183));
        var headerFont = FontFactory.GetFont(FontFactory.HELVETICA_BOLD, 9f, PdfFont.BOLD, new PdfBaseColor(255, 255, 255));
        var bodyFont = FontFactory.GetFont(FontFactory.HELVETICA, 8f, PdfFont.NORMAL, new PdfBaseColor(0, 0, 0));
        var boldFont = FontFactory.GetFont(FontFactory.HELVETICA_BOLD, 8f, PdfFont.BOLD, new PdfBaseColor(0, 0, 0));
        var blue = new PdfBaseColor(7, 59, 194);

        Section(document, "1. " + RfqTitle, titleFont);
        var rfq = new PdfPTable(3) { WidthPercentage = 100 };
        rfq.SetWidths(new[] { 8f, 30f, 62f });
        var i = 1;
        foreach (var (label, value) in RfqRows(m))
        {
            var isSumInsured = label == "Sum Insured (Bifurcation in Annexure 1)";
            rfq.AddCell(Cell((i++).ToString(), boldFont, Element.ALIGN_CENTER));
            rfq.AddCell(Cell(label, boldFont, Element.ALIGN_LEFT));
            rfq.AddCell(Cell(isSumInsured ? "Values in INR" : value, bodyFont, Element.ALIGN_LEFT));
            if (isSumInsured)
            {
                rfq.AddCell(Cell("", bodyFont, Element.ALIGN_CENTER));
                rfq.AddCell(Cell("", bodyFont, Element.ALIGN_LEFT));
                rfq.AddCell(Cell(value, boldFont, Element.ALIGN_RIGHT));
            }
        }
        document.Add(rfq);

        Section(document, "2. ANNEXURE A", titleFont);
        var t = new PdfPTable(9) { WidthPercentage = 100, HeaderRows = 1 };
        t.SetWidths(new[] { 5f, 19f, 11f, 11f, 11f, 11f, 10f, 11f, 11f });
        // Helvetica (WinAnsi) has no rupee glyph, so the PDF headers use plain text (same as IAR's PDF).
        foreach (var h in new[] { "Sr.", "Location / Company", "Building", "Plant & Mach.", "Stock", "Furn., Fixt. & Fittings", "Other Contents", "Total SI", "Premium" })
            t.AddCell(Cell(h, headerFont, Element.ALIGN_CENTER, blue));
        foreach (var x in m.Locations)
        {
            t.AddCell(Cell(x.SrNo.ToString(), bodyFont, Element.ALIGN_CENTER));
            t.AddCell(Cell(x.CompanyName, bodyFont, Element.ALIGN_LEFT));
            t.AddCell(Cell(N0(x.Building), bodyFont, Element.ALIGN_RIGHT));
            t.AddCell(Cell(N0(x.PlantAndMachinery), bodyFont, Element.ALIGN_RIGHT));
            t.AddCell(Cell(N0(x.Stock), bodyFont, Element.ALIGN_RIGHT));
            t.AddCell(Cell(N0(x.Furniture), bodyFont, Element.ALIGN_RIGHT));
            t.AddCell(Cell(N0(x.OtherContents), bodyFont, Element.ALIGN_RIGHT));
            t.AddCell(Cell(N0(x.TotalSumInsured), boldFont, Element.ALIGN_RIGHT));
            t.AddCell(Cell(N0(x.PremiumPayable), bodyFont, Element.ALIGN_RIGHT));
        }
        var totalLabel = Cell("TOTAL", boldFont, Element.ALIGN_CENTER); totalLabel.Colspan = 2; t.AddCell(totalLabel);
        foreach (var v in new[] { m.TotalBuilding, m.TotalPlantAndMachinery, m.TotalStock, m.TotalFurniture, m.TotalOtherContents, m.TotalSumInsured, m.TotalPremiumPayable })
            t.AddCell(Cell(N0(v), boldFont, Element.ALIGN_RIGHT));
        document.Add(t);

        if (m.HasClaims)
        {
            Section(document, "3. NON-INDUSTRIAL POLICY POLICY CLAIM EXPERIENCE", titleFont);
            foreach (var company in m.ClaimCompanies)
            {
                document.Add(new PdfParagraph(company.CompanyName, boldFont));
                var ct = new PdfPTable(4) { WidthPercentage = 100 };
                ct.SetWidths(new[] { 20f, 30f, 30f, 20f });
                foreach (var h in new[] { "Year", "Premium bef. GST", "Incurred Claims", "Claims Ratio" }) ct.AddCell(Cell(h, headerFont, Element.ALIGN_CENTER, blue));
                foreach (var row in company.Rows)
                {
                    var f = row.IsTotal ? boldFont : bodyFont;
                    ct.AddCell(Cell(row.Year, f, Element.ALIGN_CENTER));
                    ct.AddCell(Cell(row.Premium.ToString("N3", India), f, Element.ALIGN_RIGHT));
                    ct.AddCell(Cell(row.Incurred.ToString("N3", India), f, Element.ALIGN_RIGHT));
                    ct.AddCell(Cell(N2(row.Ratio) + "%", f, Element.ALIGN_RIGHT));
                }
                document.Add(ct); document.Add(new PdfParagraph(" ", bodyFont));
            }
        }
        if (m.HasAddons)
        {
            Section(document, "4. ADD ON COVERS", titleFont);
            var at = new PdfPTable(2) { WidthPercentage = 100 };
            at.SetWidths(new[] { 60f, 40f });
            at.AddCell(Cell("Add On Cover", headerFont, Element.ALIGN_CENTER, blue));
            at.AddCell(Cell("Values / Limit", headerFont, Element.ALIGN_CENTER, blue));
            foreach (var a in m.Addons) { at.AddCell(Cell(a.AddonName, bodyFont, Element.ALIGN_LEFT)); at.AddCell(Cell(a.AddonValue, bodyFont, Element.ALIGN_LEFT)); }
            document.Add(at);
        }
        if (m.HasClauses)
        {
            Section(document, "5. CLAUSES", titleFont);
            foreach (var c in m.Clauses) document.Add(new PdfParagraph("• " + c, bodyFont));
        }
        if (m.HasSpecialConditions) { Section(document, "6. SPECIAL CONDITIONS", titleFont); document.Add(new PdfParagraph(m.SpecialConditions, bodyFont)); }
        if (m.HasDeductibles)
        {
            Section(document, "7. DEDUCTIBLES", titleFont);
            var dt = new PdfPTable(2) { WidthPercentage = 100 };
            dt.SetWidths(new[] { 30f, 70f });
            dt.AddCell(Cell("Deductible", headerFont, Element.ALIGN_CENTER, blue));
            dt.AddCell(Cell("Deductible Value", headerFont, Element.ALIGN_CENTER, blue));
            foreach (var d in m.Deductibles) { dt.AddCell(Cell(d.Deductible, bodyFont, Element.ALIGN_LEFT)); dt.AddCell(Cell(d.DeductibleValue, bodyFont, Element.ALIGN_LEFT)); }
            document.Add(dt);
        }
        if (m.HasNotes) { Section(document, "8. NOTES", titleFont); document.Add(new PdfParagraph(m.Notes, bodyFont)); }

        document.Close();
        return ms.ToArray();
    }

    private static void Section(PdfDocument d, string text, PdfFont f) => d.Add(new PdfParagraph(text, f) { SpacingBefore = 8f, SpacingAfter = 6f });

    private static PdfPCell Cell(string? text, PdfFont font, int align, PdfBaseColor? bg = null)
    {
        var c = new PdfPCell(new Phrase(text ?? "", font)) { HorizontalAlignment = align, VerticalAlignment = Element.ALIGN_MIDDLE, Padding = 4f };
        if (bg != null) c.BackgroundColor = bg;
        return c;
    }
}
