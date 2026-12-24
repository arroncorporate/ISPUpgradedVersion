using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using DrawingColor = System.Drawing.Color;
using IAR.MVC10.Models.Utilities;
using iTextSharp.text;
using PdfFont = iTextSharp.text.Font;
using iTextSharp.text.pdf;

namespace IAR.MVC10.Services.Utilities;

public static class UtilitiesPrintPolicyExportBuilder
{
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
    private static readonly DrawingColor Blue = DrawingColor.FromArgb(6, 56, 189);
    private static readonly DrawingColor PaleBlue = DrawingColor.FromArgb(224, 235, 250);

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? "");
    private static string Money(decimal value) => value.ToString("#,##,##0.000", India);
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
    private static string Dict(Dictionary<string, object?>? d, params string[] keys)
    {
        if (d == null) return "";
        foreach (var key in keys)
            if (d.TryGetValue(key, out var value) && value != null && value != DBNull.Value)
                return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        return "";
    }
    private static decimal Dec(Dictionary<string, object?>? d, params string[] keys)
        => decimal.TryParse(Dict(d, keys), NumberStyles.Any, CultureInfo.InvariantCulture, out var n) ? n : 0m;

    public static byte[] BuildWord(UtilitiesIndustrialPrintPolicyViewModel m)
        => Encoding.UTF8.GetBytes(BuildWordHtml(m));

    public static string BuildWordHtml(UtilitiesIndustrialPrintPolicyViewModel m)
    {
        var productLabel = string.IsNullOrWhiteSpace(m.ProductName) ||
            m.ProductName.Equals("Utilities - Industrial", StringComparison.OrdinalIgnoreCase)
            ? "UTILITIES INDUSTRIAL"
            : m.ProductName.ToUpperInvariant();
        var b = new StringBuilder();
        b.Append(@"<html xmlns:o='urn:schemas-microsoft-com:office:office' xmlns:w='urn:schemas-microsoft-com:office:word' xmlns='http://www.w3.org/TR/REC-html40'><head><meta charset='utf-8'/><style>
        @page { size: A4; margin: 16mm 14mm; }
        body{font-family:Arial,Helvetica,sans-serif;color:#10184f;font-size:11px}
        h2{color:#0638bd;font-size:16px;margin:18px 0 7px;border-bottom:2px solid #0638bd;padding-bottom:4px}
        h3{font-size:12px;margin:12px 0 4px;color:#10184f}
        table{width:100%;border-collapse:collapse;font-size:10px;margin:6px 0 14px}
        th{background:#0638bd;color:#fff;border:1px solid #111;padding:6px;text-align:center}
        td{border:1px solid #111;padding:6px;vertical-align:top}
        .num{text-align:right}.total{font-weight:bold;background:#edf3fc}.label{font-weight:bold;width:30%}
        </style></head><body>");
        b.Append("<h2>1. RFQ - " + E(productLabel) + "</h2><table>");
        int n = 1;
        void Row(string label, string value)
        {
            b.Append("<tr><td style='width:5%;text-align:center'>").Append(n++).Append("</td><td class='label'>")
             .Append(E(label)).Append("</td><td>").Append(E(string.IsNullOrWhiteSpace(value) ? "—" : value)).Append("</td></tr>");
        }
        Row("Quote Number", m.UniqueNumber);
        Row("Name of Insured", m.InsuredName);
        Row("Correspondence Address", m.InsuredAddress);
        Row("Occupancy", m.Occupancy);
        Row("Policy Period", m.PolicyPeriod);
        Row("Previous Policy No.", m.PreviousPolicyNumber);
        Row("Previous Policy Date", m.PreviousPolicyDate);
        Row("Subject Matter Insured", m.SubjectMatterInsured);
        Row("Coverage", m.Coverage);
        Row("Sum Insured (Bifurcation in Annexure 1)", "Values in INR");
        Row("", m.TotalSumInsured.ToString("N0", India));
        b.Append("</table>");

        b.Append("<h2>2. ANNEXURE A - LOCATION WISE SUM INSURED</h2><table><tr><th>Sr.</th><th>Company / Insured</th><th>Building</th><th>Other Contents</th><th>Total Sum Insured</th></tr>");
        int i = 1; decimal building = 0, contents = 0, total = 0;
        foreach (var x in m.Locations)
        {
            var name = Dict(x, "util_Insured_Name", "util_InsuredName", "util_Co_Code", "CompanyName");
            var bld = Dec(x, "util_Building_amount", "BuildingAmount");
            var oth = Dec(x, "util_OtherContents_amount", "OtherContentsAmount");
            var sum = Dec(x, "util_TotalSumInsured", "TotalSumInsured");
            if (sum == 0) sum = bld + oth;
            building += bld; contents += oth; total += sum;
            b.Append("<tr><td>").Append(i++).Append("</td><td>").Append(E(name)).Append("</td><td class='num'>").Append(Money(bld)).Append("</td><td class='num'>").Append(Money(oth)).Append("</td><td class='num'>").Append(Money(sum)).Append("</td></tr>");
        }
        b.Append("<tr class='total'><td colspan='2'>TOTAL</td><td class='num'>").Append(Money(building)).Append("</td><td class='num'>").Append(Money(contents)).Append("</td><td class='num'>").Append(Money(total)).Append("</td></tr></table>");

        b.Append("<h2>3. " + E(productLabel) + " CLAIM EXPERIENCE</h2>");
        if (m.ClaimCompanies.Count == 0) b.Append("<p>No claim experience available.</p>");
        foreach (var company in m.ClaimCompanies)
        {
            b.Append("<h3>").Append(E(company.CompanyName)).Append("</h3><table><tr><th>Year</th><th>Premium bef. GST</th><th>Incurred Claims</th><th>Claims Ratio</th></tr>");
            foreach (var r in company.Rows)
                b.Append("<tr").Append(r.IsTotal ? " class='total'" : "").Append("><td>").Append(E(r.Year)).Append("</td><td class='num'>").Append(Money(r.Premium)).Append("</td><td class='num'>").Append(Money(r.Incurred)).Append("</td><td class='num'>").Append(r.Ratio.ToString("N2", India)).Append("%</td></tr>");
            b.Append("</table>");
        }

        b.Append("<h2>4. PREMIUM DETAILS</h2><table>");
        void PremiumRow(string label, decimal value) => b.Append("<tr><td>").Append(E(label)).Append("</td><td class='num'>").Append(Money(value)).Append("</td></tr>");
        PremiumRow("Basic Premium", m.BasicPremium);
        PremiumRow("Earthquake Premium", m.EarthquakePremium);
        PremiumRow("STFI Premium", m.StfiPremium);
        PremiumRow("FLOP Premium", m.FlopPremium);
        PremiumRow("Net Premium", m.NetPremium);
        PremiumRow("Gross Premium", m.GrossPremium);
        PremiumRow("GST @ " + m.GstRate.ToString("0.##", India) + "%", m.GstAmount);
        b.Append("<tr class='total'><td>Total Payable Premium</td><td class='num'>").Append(Money(m.PayablePremium)).Append("</td></tr></table>");

        b.Append("<h2>5. ADD ON COVERS</h2><table><tr><th>Add On Cover</th><th>Values / Limit</th></tr>");
        foreach (var a in m.Addons) b.Append("<tr><td>").Append(E(a.Name)).Append("</td><td>").Append(E(a.Value)).Append("</td></tr>");
        if (m.Addons.Count == 0) b.Append("<tr><td colspan='2'>No add-on cover information was returned.</td></tr>");
        b.Append("</table><h2>6. CLAUSES</h2><ul>");
        foreach (var c in m.Clauses) b.Append("<li>").Append(E(c.Name)).Append("</li>");
        if (m.Clauses.Count == 0) b.Append("<li>No clauses available.</li>");
        b.Append("</ul>");
        if (!string.IsNullOrWhiteSpace(m.SpecialConditions)) b.Append("<h2>7. SPECIAL CONDITIONS</h2><p>").Append(E(m.SpecialConditions).Replace("\n", "<br/>")).Append("</p>");
        if (m.HasDeductibles)
        {
            b.Append("<h2>8. DEDUCTIBLES</h2><table><thead><tr><th>Deductible</th><th>Deductible Value</th></tr></thead><tbody>");
            foreach (var d in m.Deductibles)
                b.Append("<tr><td>").Append(E(d.Deductible)).Append("</td><td>").Append(E(d.DeductibleValue)).Append("</td></tr>");
            b.Append("</tbody></table>");
        }
        if (!string.IsNullOrWhiteSpace(m.Notes)) b.Append("<h2>9. NOTES</h2><p>").Append(E(m.Notes).Replace("\n", "<br/>")).Append("</p>");
        b.Append("</body></html>");
        return b.ToString();
    }

    public static byte[] BuildExcel(UtilitiesIndustrialPrintPolicyViewModel m)
    {
        ExcelPackage.License.SetNonCommercialPersonal("Arron Insurance");
        using var package = new ExcelPackage();
        var head = DrawingColor.FromArgb(0xC9, 0xD8, 0xF0);   // same header blue as the Storage slip export

        var productLabel = string.IsNullOrWhiteSpace(m.ProductName) ||
            m.ProductName.Equals("Utilities - Industrial", StringComparison.OrdinalIgnoreCase)
            ? "UTILITIES INDUSTRIAL"
            : m.ProductName.ToUpperInvariant();
        var safeSheetPrefix = productLabel.StartsWith("FIRE", StringComparison.OrdinalIgnoreCase) ? "Fire Industrial" : "Utilities";

        // ---------------- Sheet 1: RFQ, add-ons, clauses, special conditions, notes ----------------
        var ws = package.Workbook.Worksheets.Add(("RFQ-" + safeSheetPrefix).Substring(0, Math.Min(31, ("RFQ-" + safeSheetPrefix).Length)));
        ws.View.ShowGridLines = false;
        ws.Cells.Style.Font.Name = "Arial"; ws.Cells.Style.Font.Size = 10;
        ws.Column(1).Width = 8;
        if (safeSheetPrefix == "Fire Industrial") ws.Column(1).Style.WrapText = false;
        ws.Column(2).Width = 38; ws.Column(3).Width = 60;
        var r = 1;

        ws.Cells[r, 1, r, 3].Merge = true;
        ws.Cells[r, 1].Value = "REQUEST FOR QUOTE - " + productLabel;
        XlBox(ws.Cells[r, 1, r, 3], head, true, ExcelHorizontalAlignment.Center); r++;

        var heads = new[] { "S.No.", "Particulars", "Description" };
        for (var c = 1; c <= 3; c++) ws.Cells[r, c].Value = heads[c - 1];
        XlBox(ws.Cells[r, 1, r, 3], null, true, ExcelHorizontalAlignment.Left); r++;

        // Same RFQ fields as the slip page (Sum Insured / Premium summary is intentionally not part of the RFQ sheet).
        var fields = new (string Label, string Value)[]
        {
            ("Quote Number", m.UniqueNumber),
            ("Name of Insured:", m.InsuredName),
            ("Correspondence Address", m.InsuredAddress),
            ("Occupancy", m.Occupancy),
            ("Policy Period", m.PolicyPeriod),
            ("Previous Policy No.", m.PreviousPolicyNumber),
            ("Previous Policy Date", m.PreviousPolicyDate),
            ("Subject Matter Insured", m.SubjectMatterInsured),
            ("Coverage", m.Coverage),
            ("Sum Insured (Bifurcation in Annexure 1)", m.TotalSumInsured.ToString("N0", India))
        };
        var n = 1;
        foreach (var (label, value) in fields)
        {
            if (string.IsNullOrWhiteSpace(value) && label is not ("Quote Number" or "Name of Insured:")) continue;
            var isSumInsured = label == "Sum Insured (Bifurcation in Annexure 1)";
            ws.Cells[r, 1].Value = n++; ws.Cells[r, 2].Value = label; ws.Cells[r, 3].Value = isSumInsured ? "Values in INR" : value ?? "";
            XlBox(ws.Cells[r, 1, r, 3], null, false, ExcelHorizontalAlignment.Left);
            ws.Cells[r, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            if (safeSheetPrefix == "Fire Industrial")
            {
                ws.Cells[r, 1].Style.WrapText = false;
                ws.Cells[r, 1].Style.VerticalAlignment = ExcelVerticalAlignment.Center;
            }
            ws.Cells[r, 1, r, 2].Style.Font.Bold = true;
            ws.Cells[r, 3].Style.WrapText = true; ws.Cells[r, 1, r, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            r++;
            if (isSumInsured)
            {
                ws.Cells[r, 3].Value = value ?? "";
                XlBox(ws.Cells[r, 1, r, 3], null, true, ExcelHorizontalAlignment.Right);
                ws.Cells[r, 3].Style.Numberformat.Format = "#,##0";
                ws.Cells[r, 3].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
                r++;
            }
        }

        if (m.Addons.Count > 0)
        {
            ws.Cells[r, 1].Value = n++; ws.Cells[r, 2].Value = "ADD ON COVER:"; ws.Cells[r, 3].Value = "Values";
            XlBox(ws.Cells[r, 1, r, 3], head, true, ExcelHorizontalAlignment.Left); r++;
            foreach (var a in m.Addons)
            {
                ws.Cells[r, 2].Value = a.Name; ws.Cells[r, 3].Value = a.Value;
                XlBox(ws.Cells[r, 1, r, 3], null, false, ExcelHorizontalAlignment.Left);
                if (safeSheetPrefix == "Fire Industrial")
                {
                    ws.Cells[r, 1].Style.WrapText = false;
                    ws.Cells[r, 2, r, 3].Style.WrapText = true;
                    ws.Cells[r, 1, r, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
                    ws.Cells[r, 1].Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                    var nameLines = WrappedLineCount(a.Name, 38);
                    var valueLines = WrappedLineCount(a.Value, 60);
                    ws.Row(r).Height = Math.Max(15, 15 * Math.Max(nameLines, valueLines));
                }
                else
                {
                    ws.Cells[r, 3].Style.WrapText = true;
                    ws.Cells[r, 1, r, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
                }
                r++;
            }
        }
        if (m.Clauses.Count > 0)
        {
            ws.Cells[r, 1].Value = n++; ws.Cells[r, 2, r, 3].Merge = true; ws.Cells[r, 2].Value = "Clauses";
            XlBox(ws.Cells[r, 1, r, 3], head, true, ExcelHorizontalAlignment.Left); r++;
            foreach (var c in m.Clauses)
            {
                ws.Cells[r, 2, r, 3].Merge = true; ws.Cells[r, 2].Value = c.Name;
                XlBox(ws.Cells[r, 1, r, 3], null, false, ExcelHorizontalAlignment.Left);
                ws.Cells[r, 2].Style.WrapText = true; ws.Cells[r, 1, r, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
                ws.Row(r).Height = Math.Max(15, 15 * (1 + (c.Name?.Length ?? 0) / 95)); r++;
            }
        }
        foreach (var (title, body) in new[] { ("Special Conditions", m.SpecialConditions) })
        {
            if (string.IsNullOrWhiteSpace(body)) continue;
            ws.Cells[r, 1].Value = n++; ws.Cells[r, 2, r, 3].Merge = true; ws.Cells[r, 2].Value = title;
            XlBox(ws.Cells[r, 1, r, 3], head, true, ExcelHorizontalAlignment.Left); r++;
            ws.Cells[r, 2, r, 3].Merge = true; ws.Cells[r, 2].Value = body;
            XlBox(ws.Cells[r, 1, r, 3], null, false, ExcelHorizontalAlignment.Left);
            ws.Cells[r, 2].Style.WrapText = true; ws.Cells[r, 1, r, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            ws.Row(r).Height = Math.Max(15, 15 * (1 + body.Length / 95 + body.Count(ch => ch == '\n'))); r++;
        }
        if (m.HasDeductibles)
        {
            ws.Cells[r, 1].Value = n++; ws.Cells[r, 2].Value = "DEDUCTIBLES"; ws.Cells[r, 3].Value = "DEDUCTIBLE VALUE";
            XlBox(ws.Cells[r, 1, r, 3], head, true, ExcelHorizontalAlignment.Left); r++;
            foreach (var d in m.Deductibles)
            {
                ws.Cells[r, 2].Value = d.Deductible; ws.Cells[r, 3].Value = d.DeductibleValue;
                XlBox(ws.Cells[r, 1, r, 3], null, false, ExcelHorizontalAlignment.Left);
                ws.Cells[r, 3].Style.WrapText = true; ws.Cells[r, 1, r, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
                ws.Row(r).Height = Math.Max(15, 15 * (1 + (d.DeductibleValue?.Length ?? 0) / 95)); r++;
            }
        }
        foreach (var (title, body) in new[] { ("Notes", m.Notes) })
        {
            if (string.IsNullOrWhiteSpace(body)) continue;
            ws.Cells[r, 1].Value = n++; ws.Cells[r, 2, r, 3].Merge = true; ws.Cells[r, 2].Value = title;
            XlBox(ws.Cells[r, 1, r, 3], head, true, ExcelHorizontalAlignment.Left); r++;
            ws.Cells[r, 2, r, 3].Merge = true; ws.Cells[r, 2].Value = body;
            XlBox(ws.Cells[r, 1, r, 3], null, false, ExcelHorizontalAlignment.Left);
            ws.Cells[r, 2].Style.WrapText = true; ws.Cells[r, 1, r, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            ws.Row(r).Height = Math.Max(15, 15 * (1 + body.Length / 95 + body.Count(ch => ch == '\n'))); r++;
        }

        // ---------------- Sheet 2: Annexure A ----------------
        var annex = package.Workbook.Worksheets.Add("Annexure A");
        annex.View.ShowGridLines = false;
        annex.Cells.Style.Font.Name = "Arial"; annex.Cells.Style.Font.Size = 10;
        var widths = new[] { 8d, 34d, 20d, 20d, 22d, 22d };
        for (var c = 0; c < widths.Length; c++) annex.Column(c + 1).Width = widths[c];
        var ar = 1;
        annex.Cells[ar, 1, ar, 6].Merge = true; annex.Cells[ar, 1].Value = "ANNEXURE A - Location Wise Sum Insured Bifurcation";
        XlBox(annex.Cells[ar, 1, ar, 6], head, true, ExcelHorizontalAlignment.Center); ar++;
        var hdr = new[] { "Sr. No.", "Company Name", "Building Amount (₹)", "Other Contents (₹)", "Total Sum Insured (₹)", "Premium Payable (₹)" };
        for (var c = 0; c < hdr.Length; c++) annex.Cells[ar, c + 1].Value = hdr[c];
        if (safeSheetPrefix == "Fire Industrial")
        {
            annex.Column(1).Style.WrapText = false;
            annex.Cells[ar, 1].Style.WrapText = false;
        }
        XlBox(annex.Cells[ar, 1, ar, 6], head, true, ExcelHorizontalAlignment.Center); ar++;

        decimal buildingTotal = 0m, contentsTotal = 0m, sumTotal = 0m, payableTotal = 0m;
        var serial = 1;
        foreach (var location in m.Locations)
        {
            var building = Dec(location, "util_Building_amount", "fire_Building_amount", "BuildingAmount");
            var contents = Dec(location, "util_OtherContents_amount", "fire_OtherContents_amount", "OtherContentsAmount")
                + Dec(location, "fire_PlantAndMachinery_amount") + Dec(location, "fire_StockAndPocess_amount") + Dec(location, "fire_Furniture_amount");
            var sum = Dec(location, "util_TotalSumInsured", "fire_TotalSumInsured", "TotalSumInsured");
            if (sum == 0m) sum = building + contents;
            var payable = Dec(location, "util_PayablePremium", "util_Premium_Payable", "fire_PayablePremium", "PayablePremium");
            var company = Dict(location, "util_Insured_Name", "util_InsuredName", "fire_Insured_Name", "fire_InsuredName", "CompanyName", "util_Co_Code", "fire_Co_Code");

            annex.Cells[ar, 1].Value = serial++; annex.Cells[ar, 2].Value = company;
            annex.Cells[ar, 3].Value = building; annex.Cells[ar, 4].Value = contents;
            annex.Cells[ar, 5].Value = sum; annex.Cells[ar, 6].Value = payable;
            XlBox(annex.Cells[ar, 1, ar, 6], null, false, ExcelHorizontalAlignment.Right);
            annex.Cells[ar, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            annex.Cells[ar, 2].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
            annex.Cells[ar, 3, ar, 6].Style.Numberformat.Format = "#,##0.00"; ar++;
            buildingTotal += building; contentsTotal += contents; sumTotal += sum; payableTotal += payable;
        }
        if (m.Locations.Count == 0)
        {
            annex.Cells[ar, 1].Value = 1; annex.Cells[ar, 2].Value = m.InsuredName;
            annex.Cells[ar, 3].Value = m.BuildingAmount; annex.Cells[ar, 4].Value = m.OtherContentsAmount;
            annex.Cells[ar, 5].Value = m.TotalSumInsured; annex.Cells[ar, 6].Value = m.PayablePremium;
            buildingTotal = m.BuildingAmount; contentsTotal = m.OtherContentsAmount; sumTotal = m.TotalSumInsured; payableTotal = m.PayablePremium;
            XlBox(annex.Cells[ar, 1, ar, 6], null, false, ExcelHorizontalAlignment.Right);
            annex.Cells[ar, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            annex.Cells[ar, 2].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
            annex.Cells[ar, 3, ar, 6].Style.Numberformat.Format = "#,##0.00"; ar++;
        }
        annex.Cells[ar, 1, ar, 2].Merge = true; annex.Cells[ar, 1].Value = "TOTAL";
        annex.Cells[ar, 3].Value = buildingTotal; annex.Cells[ar, 4].Value = contentsTotal;
        annex.Cells[ar, 5].Value = sumTotal; annex.Cells[ar, 6].Value = payableTotal;
        XlBox(annex.Cells[ar, 1, ar, 6], head, true, ExcelHorizontalAlignment.Right);
        annex.Cells[ar, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        annex.Cells[ar, 3, ar, 6].Style.Numberformat.Format = "#,##0.00";

        // ---------------- Sheet 3: Claim experience (one block per company, then the consolidated total) ----------------
        if (m.ClaimCompanies.Count > 0)
        {
            var claims = package.Workbook.Worksheets.Add("Claim Experience");
            claims.View.ShowGridLines = false;
            claims.Cells.Style.Font.Name = "Arial"; claims.Cells.Style.Font.Size = 10;
            claims.Column(1).Width = 14; claims.Column(2).Width = 20; claims.Column(3).Width = 20; claims.Column(4).Width = 16;
            var cr = 1;
            foreach (var company in m.ClaimCompanies)
            {
                claims.Cells[cr, 1, cr, 4].Merge = true; claims.Cells[cr, 1].Value = company.CompanyName;
                XlBox(claims.Cells[cr, 1, cr, 4], head, true, ExcelHorizontalAlignment.Left); cr++;
                var ch = new[] { "Year", "Premium bef. GST", "Incurred Claims", "Claims Ratio" };
                for (var c = 0; c < 4; c++) claims.Cells[cr, c + 1].Value = ch[c];
                XlBox(claims.Cells[cr, 1, cr, 4], head, true, ExcelHorizontalAlignment.Center); cr++;
                foreach (var row in company.Rows)
                {
                    claims.Cells[cr, 1].Value = row.Year; claims.Cells[cr, 2].Value = row.Premium; claims.Cells[cr, 3].Value = row.Incurred;
                    claims.Cells[cr, 4].Value = row.Ratio / 100m;
                    XlBox(claims.Cells[cr, 1, cr, 4], row.IsTotal ? head : null, row.IsTotal, ExcelHorizontalAlignment.Right);
                    claims.Cells[cr, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                    claims.Cells[cr, 2, cr, 3].Style.Numberformat.Format = "#,##0.000"; claims.Cells[cr, 4].Style.Numberformat.Format = "0.00%"; cr++;
                }
                cr++;
            }
        }

        package.Workbook.Properties.Title = productLabel + " Quotation Slip";
        package.Workbook.Properties.Subject = "RFQ, Annexure and Claim Experience";
        return package.GetAsByteArray();
    }

    private static void XlBox(ExcelRange rng, DrawingColor? fill, bool bold, ExcelHorizontalAlignment h)
    {
        rng.Style.Font.Name = "Arial"; rng.Style.Font.Bold = bold; rng.Style.Font.Color.SetColor(DrawingColor.Black);
        rng.Style.HorizontalAlignment = h; rng.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
        if (fill.HasValue) { rng.Style.Fill.PatternType = ExcelFillStyle.Solid; rng.Style.Fill.BackgroundColor.SetColor(fill.Value); }
        var b = rng.Style.Border;
        b.Top.Style = b.Bottom.Style = b.Left.Style = b.Right.Style = ExcelBorderStyle.Thin;
        b.Top.Color.SetColor(DrawingColor.Black); b.Bottom.Color.SetColor(DrawingColor.Black);
        b.Left.Color.SetColor(DrawingColor.Black); b.Right.Color.SetColor(DrawingColor.Black);
    }

    public static byte[] BuildPdf(UtilitiesIndustrialPrintPolicyViewModel m)
    {
        var productLabel = string.IsNullOrWhiteSpace(m.ProductName) ||
            m.ProductName.Equals("Utilities - Industrial", StringComparison.OrdinalIgnoreCase)
            ? "UTILITIES INDUSTRIAL"
            : m.ProductName.ToUpperInvariant();
        using var ms = new MemoryStream();
        using var doc = new Document(PageSize.A4, 30, 30, 30, 35);
        PdfWriter.GetInstance(doc, ms); doc.Open();
        var blue = new BaseColor(6,56,189); var pale = new BaseColor(224,235,250); var black = BaseColor.BLACK;
        var normal = FontFactory.GetFont(FontFactory.HELVETICA, 8.5f, PdfFont.NORMAL, black);
        var bold = FontFactory.GetFont(FontFactory.HELVETICA_BOLD, 8.5f, PdfFont.BOLD, black);
        var white = FontFactory.GetFont(FontFactory.HELVETICA_BOLD, 8.5f, PdfFont.BOLD, BaseColor.WHITE);
        void Heading(string title) { var p=new Paragraph(title,FontFactory.GetFont(FontFactory.HELVETICA_BOLD,13f,PdfFont.BOLD,blue)); p.SpacingBefore=10;p.SpacingAfter=5;doc.Add(p); }
        PdfPTable Table(float[] widths) { var t=new PdfPTable(widths);t.WidthPercentage=100;t.SpacingAfter=10;return t; }
        void Cell(PdfPTable t,string value,PdfFont font,BaseColor? bg=null,int align=Element.ALIGN_LEFT,int colspan=1) {
            var c=new PdfPCell(new Phrase(value ?? "",font)){Padding=5,HorizontalAlignment=align,VerticalAlignment=Element.ALIGN_MIDDLE,Colspan=colspan,BackgroundColor=bg ?? BaseColor.WHITE,BorderColor=black};t.AddCell(c);
        }
        void Head(PdfPTable t, params string[] headers) { foreach(var h in headers)Cell(t,h,white,blue,Element.ALIGN_CENTER); }
        //doc.Add(new Paragraph("ARRON INSURANCE BROKERS PVT LTD",FontFactory.GetFont(FontFactory.HELVETICA_BOLD,15f,PdfFont.BOLD,blue)){Alignment=Element.ALIGN_CENTER,SpacingAfter=3});
        //doc.Add(new Paragraph("" + productLabel + " QUOTATION SLIP",FontFactory.GetFont(FontFactory.HELVETICA_BOLD,11f,PdfFont.BOLD,black)){Alignment=Element.ALIGN_CENTER,SpacingAfter=8});
        Heading("1. RFQ - " + productLabel);
        var rfq=Table(new float[]{0.5f,2.2f,5.3f}); int n=1;
        foreach(var f in new (string,string)[]{("Quote Number",m.UniqueNumber),("Name of Insured",m.InsuredName),("Correspondence Address",m.InsuredAddress),("Occupancy",m.Occupancy),("Policy Period",m.PolicyPeriod),("Previous Policy No.",m.PreviousPolicyNumber),("Previous Policy Date",m.PreviousPolicyDate),("Subject Matter Insured",m.SubjectMatterInsured),("Coverage",m.Coverage),("Sum Insured (Bifurcation in Annexure 1)",m.TotalSumInsured.ToString("N0",India))}) {
            var isSumInsured = f.Item1 == "Sum Insured (Bifurcation in Annexure 1)";
            Cell(rfq,(n++).ToString(),normal,pale,Element.ALIGN_CENTER);Cell(rfq,f.Item1,bold,pale);Cell(rfq,isSumInsured?"Values in INR":string.IsNullOrWhiteSpace(f.Item2)?"—":f.Item2,normal);
            if (isSumInsured) { Cell(rfq,"",normal,pale,Element.ALIGN_CENTER); Cell(rfq,"",bold,pale); Cell(rfq,f.Item2,bold,null,Element.ALIGN_RIGHT); }
        } doc.Add(rfq);
        Heading("2. ANNEXURE A - LOCATION WISE SUM INSURED");
        var an=Table(new float[]{0.5f,3f,1.5f,1.5f,1.5f});Head(an,"Sr.","Company / Insured","Building","Other Contents","Total Sum Insured");
        int i=1;decimal bldT=0,othT=0,sumT=0;
        foreach(var x in m.Locations){var bld=Dec(x,"fire_Building_amount","util_Building_amount","BuildingAmount");var oth=Dec(x,"fire_OtherContents_amount","util_OtherContents_amount","OtherContentsAmount")+Dec(x,"fire_PlantAndMachinery_amount")+Dec(x,"fire_StockAndPocess_amount")+Dec(x,"fire_Furniture_amount");var sum=Dec(x,"fire_TotalSumInsured","util_TotalSumInsured","TotalSumInsured");if(sum==0)sum=bld+oth;bldT+=bld;othT+=oth;sumT+=sum;Cell(an,(i++).ToString(),normal);Cell(an,Dict(x,"fire_Insured_Name","fire_InsuredName","util_Insured_Name","util_InsuredName","fire_Co_Code","util_Co_Code","CompanyName"),normal);Cell(an,Money(bld),normal,null,Element.ALIGN_RIGHT);Cell(an,Money(oth),normal,null,Element.ALIGN_RIGHT);Cell(an,Money(sum),bold,null,Element.ALIGN_RIGHT);}
        Cell(an,"TOTAL",bold,pale,Element.ALIGN_LEFT,2);Cell(an,Money(bldT),bold,pale,Element.ALIGN_RIGHT);Cell(an,Money(othT),bold,pale,Element.ALIGN_RIGHT);Cell(an,Money(sumT),bold,pale,Element.ALIGN_RIGHT);doc.Add(an);
        Heading("3. " + productLabel + " CLAIM EXPERIENCE");
        foreach(var company in m.ClaimCompanies){doc.Add(new Paragraph(company.CompanyName,bold){SpacingBefore=4,SpacingAfter=3});var ct=Table(new float[]{1.5f,2.3f,2.3f,1.4f});Head(ct,"Year","Premium bef. GST","Incurred Claims","Claims Ratio");foreach(var row in company.Rows){var bg=row.IsTotal?pale:null;var f=row.IsTotal?bold:normal;Cell(ct,row.Year,f,bg);Cell(ct,Money(row.Premium),f,bg,Element.ALIGN_RIGHT);Cell(ct,Money(row.Incurred),f,bg,Element.ALIGN_RIGHT);Cell(ct,row.Ratio.ToString("N2",India)+"%",f,bg,Element.ALIGN_RIGHT);}doc.Add(ct);}
        if(m.ClaimCompanies.Count==0)doc.Add(new Paragraph("No claim experience available.",normal));
        Heading("4. PREMIUM DETAILS");var prem=Table(new float[]{5f,2f});
        foreach(var p in new (string,decimal)[]{("Basic Premium",m.BasicPremium),("Earthquake Premium",m.EarthquakePremium),("STFI Premium",m.StfiPremium),("FLOP Premium",m.FlopPremium),("Net Premium",m.NetPremium),("Gross Premium",m.GrossPremium),("GST @ "+m.GstRate.ToString("0.##",India)+"%",m.GstAmount)}){Cell(prem,p.Item1,normal);Cell(prem,Money(p.Item2),normal,null,Element.ALIGN_RIGHT);}
        Cell(prem,"Total Payable Premium",bold,pale);Cell(prem,Money(m.PayablePremium),bold,pale,Element.ALIGN_RIGHT);doc.Add(prem);
        Heading("5. ADD ON COVERS");var ad=Table(new float[]{4f,4f});Head(ad,"Add On Cover","Values / Limit");foreach(var a in m.Addons){Cell(ad,a.Name,normal);Cell(ad,a.Value,normal);}if(m.Addons.Count==0)Cell(ad,"No add-on cover information was returned.",normal,null,Element.ALIGN_LEFT,2);doc.Add(ad);
        Heading("6. CLAUSES");foreach(var c in m.Clauses)doc.Add(new Paragraph("• "+c.Name,normal));if(m.Clauses.Count==0)doc.Add(new Paragraph("No clauses available.",normal));
         if(!string.IsNullOrWhiteSpace(m.SpecialConditions)){Heading("7. SPECIAL CONDITIONS");doc.Add(new Paragraph(m.SpecialConditions,normal));}
         if(m.HasDeductibles){Heading("8. DEDUCTIBLES");var ded=Table(new float[]{2.5f,5.5f});Head(ded,"Deductible","Deductible Value");foreach(var d in m.Deductibles){Cell(ded,d.Deductible,normal);Cell(ded,d.DeductibleValue,normal);}doc.Add(ded);}
         if(!string.IsNullOrWhiteSpace(m.Notes)){Heading("9. NOTES");doc.Add(new Paragraph(m.Notes,normal));}
        doc.Close(); return ms.ToArray();
    }

    private static void Setup(ExcelWorksheet ws, int cols)
    {
        ws.View.ShowGridLines = false;
        ws.Cells.Style.Font.Name = "Arial";
        ws.Cells.Style.Font.Size = 10;
        ws.Cells.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
        ws.PrinterSettings.Orientation = eOrientation.Landscape;
        ws.PrinterSettings.FitToPage = true;
        ws.PrinterSettings.FitToWidth = 1;
        ws.PrinterSettings.FitToHeight = 0;
        ws.PrinterSettings.RepeatRows = new OfficeOpenXml.ExcelAddress("1:2");
    }

    private static void FormatRows(ExcelWorksheet ws)
    {
        if (ws.Dimension == null) return;
        for (int row = 1; row <= ws.Dimension.End.Row; row++)
        {
            ws.Row(row).Height = 21;
            for (int col = 1; col <= ws.Dimension.End.Column; col++)
            {
                if (ws.Cells[row, col].Style.WrapText)
                    ws.Row(row).CustomHeight = false;
            }
        }
        ws.Cells[ws.Dimension.Address].Style.VerticalAlignment = ExcelVerticalAlignment.Center;
    }
    private static void Title(ExcelWorksheet ws, int row, int cols, string title)
    {
        ws.Cells[row, 1, row, cols].Merge = true;
        ws.Cells[row, 1].Value = title;
        ws.Cells[row, 1, row, cols].Style.Fill.PatternType = ExcelFillStyle.Solid;
        ws.Cells[row, 1, row, cols].Style.Fill.BackgroundColor.SetColor(PaleBlue);
        ws.Cells[row, 1, row, cols].Style.Font.Color.SetColor(DrawingColor.Black);
        ws.Cells[row, 1, row, cols].Style.Font.Bold = true;
        ws.Cells[row, 1, row, cols].Style.Font.Size = 12;
        ws.Cells[row, 1, row, cols].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
        Border(ws.Cells[row, 1, row, cols]);
        ws.Row(row).Height = 24;
    }

    private static void Header(ExcelWorksheet ws, int row, string[] values)
    {
        for (int c = 1; c <= values.Length; c++)
        {
            ws.Cells[row, c].Value = values[c - 1];
            ws.Cells[row, c].Style.Font.Bold = true;
            ws.Cells[row, c].Style.HorizontalAlignment =
                c == 1 ? ExcelHorizontalAlignment.Center : ExcelHorizontalAlignment.Center;
            ws.Cells[row, c].Style.WrapText = true;
            Border(ws.Cells[row, c]);
        }
        ws.Row(row).Height = 28;
    }

    private static void Section(ExcelRange range){range.Style.Fill.PatternType=ExcelFillStyle.Solid;range.Style.Fill.BackgroundColor.SetColor(PaleBlue);range.Style.Font.Bold=true;Border(range);}
    private static void Total(ExcelRange range){range.Style.Fill.PatternType=ExcelFillStyle.Solid;range.Style.Fill.BackgroundColor.SetColor(PaleBlue);range.Style.Font.Bold=true;Border(range);}
    private static void Border(ExcelRange range){range.Style.Border.Top.Style=ExcelBorderStyle.Thin;range.Style.Border.Bottom.Style=ExcelBorderStyle.Thin;range.Style.Border.Left.Style=ExcelBorderStyle.Thin;range.Style.Border.Right.Style=ExcelBorderStyle.Thin;range.Style.Border.Top.Color.SetColor(DrawingColor.Black);range.Style.Border.Bottom.Color.SetColor(DrawingColor.Black);range.Style.Border.Left.Color.SetColor(DrawingColor.Black);range.Style.Border.Right.Color.SetColor(DrawingColor.Black);}
}
