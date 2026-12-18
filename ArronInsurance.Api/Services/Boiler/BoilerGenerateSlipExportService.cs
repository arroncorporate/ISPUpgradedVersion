using System.Globalization;
using System.Net;
using System.Text;
using ArronInsurance.Api.DTOs.Boiler;
using iTextSharp.text;
using iTextSharp.text.pdf;
using OfficeOpenXml;
using OfficeOpenXml.Style;

namespace ArronInsurance.Api.Services.Boiler;

/// <summary>Excel / Word / PDF builders for Boiler Generate Slip (mirrors MbdGenerateSlipExportService).</summary>
public interface IBoilerGenerateSlipExportService
{
    byte[] BuildExcel(BoilerGenerateSlipDTO model);
    byte[] BuildWord(BoilerGenerateSlipDTO model);
    byte[] BuildPdf(BoilerGenerateSlipDTO model);
}

/// <summary>
/// Section order (same as boiler-generate-slip.html and the old Print_Boiler_Risk_Calc_Master.aspx):
///   1 Quotation Details · 2 Category Detail · 3 Add-On Covers · 4 Premium Calculation · 5 Claims Details
/// Excel : "RFQ-Boiler" (slip), "Category Detail" and "Claims Details" tabs; totals, discount, GST and premium payable
///         are live formulas, as in the old page's Excel export.
/// Word  : Word-compatible HTML (.doc), same as the old page and CPM / MBD.
/// PDF   : iTextSharp, landscape A4.
/// Amounts are shown with 2 decimals (old slip: ToString("n2")), sums insured with none ("n0"),
/// add-on rates with 6 decimals ("n6").
/// </summary>
public sealed class BoilerGenerateSlipExportService : IBoilerGenerateSlipExportService
{
    private static readonly CultureInfo India = new("hi-IN");
    private const string AmountFormat = "#,##,##0";
    private const string MoneyFormat = "#,##,##0.00";

    private static readonly System.Drawing.Color XlTitleFill = System.Drawing.Color.FromArgb(201, 216, 240);
    private static readonly System.Drawing.Color XlHeadFill = System.Drawing.Color.FromArgb(7, 57, 184);
    private static readonly System.Drawing.Color XlTotalFill = System.Drawing.Color.FromArgb(234, 241, 255);
    private static readonly System.Drawing.Color XlBlueText = System.Drawing.Color.FromArgb(7, 57, 184);

    // ══════════════════════════════════════════════════════════════════════
    //  Shared content
    // ══════════════════════════════════════════════════════════════════════
    private static string SlipTitle(BoilerGenerateSlipDTO m) => "Request for Quote for Renewal of " + m.ProductName + " Policy";

    /// <summary>Quote slip particulars — the old print page rows plus Quote Number.</summary>
    internal static List<(string Sr, string Label, string Value)> DetailRows(BoilerGenerateSlipDTO m)
    {
        var rows = new List<(string Label, string Value)>
        {
            ("Quote Number", m.QuoteNumber),
            ("Name of Insured", m.InsuredName)
        };
        if (!string.IsNullOrWhiteSpace(m.GstNo)) rows.Add(("GST No.", m.GstNo));
        rows.Add(("Correspondence Address", m.Address));
        if (!string.IsNullOrWhiteSpace(m.OtherDetail)) rows.Add(("Other Detail", m.OtherDetail));
        rows.Add(("Policy Period", m.PolicyPeriod));
        if (!string.IsNullOrWhiteSpace(m.PreviousPolicyNo)) rows.Add(("Previous Policy No.", m.PreviousPolicyNo));
        if (m.PreviousPolicyExpiryDate is not null)
            rows.Add(("Previous Policy Expiry Date", BoilerGenerateSlipDTO.DateOrNa(m.PreviousPolicyExpiryDate)));
        rows.Add(("Property Cover At", m.CoverAt));
        if (!string.IsNullOrWhiteSpace(m.BoilerDescription)) rows.Add(("Description of Boiler", m.BoilerDescription));
        rows.Add(("Insurance Company", m.InsuranceCompanyName));
        // Only particulars that have a value are shown (same as the slip page).
        return rows.Where(r => !string.IsNullOrWhiteSpace(r.Value)).Select((r, i) => ((i + 1).ToString(), r.Label, r.Value ?? "")).ToList();
    }

    /// <summary>Old slip "PREMIUM CALCULATION" block.</summary>
    internal static List<(string Label, string Hint, decimal Amount, bool Bold)> PremiumRows(BoilerGenerateSlipDTO m)
    {
        var p = m.Premium;
        return
        [
            ("Total Premium", "", p.BoilerPremium + p.SurrPremium, false),   // Boiler + Surrounding Property
            ("Premium for TPL (Add-On Covers)", "", p.TplPremium, false),
            ("Total", "", p.TotalPremium, true),
            ("Discount", "@ " + Pct(p.DiscountPercent), p.DiscountAmount, false),
            ("Premium After Discount", "", p.AfterDiscountPremium, true),
            ("GST", "@ " + Pct(p.GstRate), p.GstAmount, false),
            ("Premium Payable", "", p.PayablePremium, true)
        ];
    }

    private static string Amt(decimal v) => Math.Round(v, 0, MidpointRounding.ToEven).ToString("N0", India);
    private static string Money(decimal v) => v.ToString("N2", India);
    private static string Rate(decimal v) => v.ToString("0.######", CultureInfo.InvariantCulture);
    private static string Rate6(decimal v) => Math.Round(v, 6).ToString("N6", India);
    private static string Pct(decimal v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture) + "%";

    // ══════════════════════════════════════════════════════════════════════
    //  EXCEL — "RFQ-Boiler" (slip) · "Category Detail" · "Claims Details"
    // ══════════════════════════════════════════════════════════════════════
    public byte[] BuildExcel(BoilerGenerateSlipDTO model)
    {
        ArgumentNullException.ThrowIfNull(model);
        // Same license call as the CPM / MBD / Engineering exports (EPPlus 8).
        ExcelPackage.License.SetNonCommercialPersonal("Deepak Dubey");

        using var package = new ExcelPackage();
        var rfq = NewSheet(package, "RFQ-Boiler", 7, 42, 45, 45);
        // Extra tabs only when they have data (no Category tab → its premium is 0 in the formulas).
        var totals = model.Categories.Count > 0 ? BuildCategorySheet(package, model) : null;
        BuildRfqSheet(rfq, model, totals);
        if (ClaimBlocks(model).Count > 0) BuildClaimSheet(package, model);
        return package.GetAsByteArray();
    }

    private const string CategorySheet = "Category Detail";

    private static ExcelWorksheet NewSheet(ExcelPackage p, string name, params double[] widths)
    {
        var ws = p.Workbook.Worksheets.Add(name);
        ws.View.ShowGridLines = false;
        ws.Cells.Style.Font.Name = "Arial";
        ws.Cells.Style.Font.Size = 10;
        for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
        return ws;
    }

    private static void XlBorder(ExcelRange r)
    {
        r.Style.Border.Top.Style = ExcelBorderStyle.Thin;
        r.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
        r.Style.Border.Left.Style = ExcelBorderStyle.Thin;
        r.Style.Border.Right.Style = ExcelBorderStyle.Thin;
    }

    private static void XlFill(ExcelRange r, System.Drawing.Color color, bool bold = true)
    {
        r.Style.Font.Bold = bold;
        r.Style.Fill.PatternType = ExcelFillStyle.Solid;
        r.Style.Fill.BackgroundColor.SetColor(color);
        XlBorder(r);
    }

    private static void XlTitle(ExcelWorksheet ws, int row, int cols, string text)
    {
        var r = ws.Cells[row, 1, row, cols];
        r.Merge = true;
        r.Value = text;
        r.Style.Font.Bold = true;
        r.Style.Font.Size = 12;
        r.Style.Font.Color.SetColor(XlBlueText);
        r.Style.Fill.PatternType = ExcelFillStyle.Solid;
        r.Style.Fill.BackgroundColor.SetColor(XlTitleFill);
        r.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        r.Style.WrapText = true;
        XlBorder(r);
        ws.Row(row).Height = 32;
    }

    private static void XlHeader(ExcelWorksheet ws, int row, int startCol, params string[] headers)
    {
        for (int c = 0; c < headers.Length; c++) ws.Cells[row, startCol + c].Value = headers[c];
        var r = ws.Cells[row, startCol, row, startCol + headers.Length - 1];
        r.Style.Font.Bold = true;
        r.Style.Font.Color.SetColor(System.Drawing.Color.White);
        r.Style.Fill.PatternType = ExcelFillStyle.Solid;
        r.Style.Fill.BackgroundColor.SetColor(XlHeadFill);
        r.Style.WrapText = true;
        r.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
        XlBorder(r);
    }

    // RFQ sheet uses 4 columns: Sr | Particulars | Description (C:D merged).
    private static void XlSection(ExcelWorksheet ws, int row, string sr, string label, string right = "")
    {
        ws.Cells[row, 1].Value = sr;
        ws.Cells[row, 2].Value = label;
        ws.Cells[row, 3, row, 4].Merge = true;
        ws.Cells[row, 3].Value = right;
        ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        XlFill(ws.Cells[row, 1, row, 4], XlTitleFill);
        ws.Cells[row, 1, row, 4].Style.Font.Color.SetColor(XlBlueText);
    }

    private static void XlRow(ExcelWorksheet ws, int row, string sr, string label, object? value, bool boldLabel = true)
    {
        ws.Cells[row, 1].Value = sr;
        ws.Cells[row, 2].Value = label;
        ws.Cells[row, 3, row, 4].Merge = true;
        ws.Cells[row, 3].Value = value;
        ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        ws.Cells[row, 2].Style.Font.Bold = boldLabel;
        var r = ws.Cells[row, 1, row, 4];
        r.Style.WrapText = true;
        r.Style.VerticalAlignment = ExcelVerticalAlignment.Top;
        XlBorder(r);
        if (value is string s)
        {
            var lines = Math.Max(s.Count(ch => ch == '\n') + 1, (int)Math.Ceiling(s.Length / 85.0));
            if (lines > 1) ws.Row(row).Height = 14 * lines;
        }
    }

    /// <summary>Premium line: label in B, amount (live formula) in C:D.</summary>
    private static void XlPremium(ExcelWorksheet ws, int row, string label, string formula, bool bold)
    {
        XlRow(ws, row, "", label, null, bold);
        ws.Cells[row, 3].Formula = formula;
        ws.Cells[row, 3].Style.Numberformat.Format = MoneyFormat;
        ws.Cells[row, 3].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
        ws.Cells[row, 3].Style.Font.Bold = bold;
    }

    /// <summary>Cell references of the Category Detail totals used by the RFQ sheet formulas.</summary>
    private sealed record CategoryTotals(string TotalPremium);

    private sealed class SectionNo { private int _n; public string Next() => (++_n).ToString(); }

    private const string CoverBoiler = "Boiler";
    private const string CoverSurr = "Surrounding Property";

    private static void BuildRfqSheet(ExcelWorksheet ws, BoilerGenerateSlipDTO m, CategoryTotals? cat)
    {
        int row = 1;
        XlTitle(ws, row, 4, SlipTitle(m) + (string.IsNullOrWhiteSpace(m.EntityName) ? "" : $"  ({m.EntityName.Trim()})"));
        row += 2;

        string catRef(string cell) => $"'{CategorySheet}'!{cell}";
        var sec = new SectionNo();

        // Quotation details
        XlSection(ws, row++, sec.Next(), "Quotation Details");
        XlHeader(ws, row, 1, "Sr.", "Particulars", "Description", "");
        ws.Cells[row, 3, row, 4].Merge = true; row++;
        foreach (var (sr, label, value) in DetailRows(m))
            XlRow(ws, row++, sr, label, value);
        row++;

        // Category detail summary — only when boilers were added
        if (cat is not null)
        {
            XlSection(ws, row++, sec.Next(), "Category Detail");
            XlRow(ws, row++, "", "Number of Boilers", m.Categories.Count.ToString());
            XlRow(ws, row++, "", "Details", $"Refer '{CategorySheet}' sheet");
            row++;
        }

        // Add-on covers — only when selected. Sr | Add-On Cover (@ rate) | Sum Insured | Premium
        int addonFirst = row, addonLast = row - 1;
        if (m.Addons.Count > 0)
        {
            XlSection(ws, row++, sec.Next(), "Add-On Covers");
            XlHeader(ws, row++, 1, "Sr.", "Add-On Cover", "Sum Insured (Rs.)", "Premium (Rs.)");
            addonFirst = row;
            int i = 1;
            foreach (var a in m.Addons)
            {
                ws.Cells[row, 1].Value = i++;
                ws.Cells[row, 2].Value = a.Name + $"  @ {Rate6(a.Rate)}";
                ws.Cells[row, 3].Value = Math.Round(a.SumInsured, 0);
                ws.Cells[row, 4].Value = Math.Round(a.Premium, 2);
                ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                var rg = ws.Cells[row, 1, row, 4]; rg.Style.WrapText = true; rg.Style.VerticalAlignment = ExcelVerticalAlignment.Top; XlBorder(rg);
                row++;
            }
            addonLast = row - 1;
            ws.Cells[row, 1, row, 3].Merge = true;
            ws.Cells[row, 1].Value = "Total";
            ws.Cells[row, 4].Formula = $"SUM(D{addonFirst}:D{addonLast})";
            XlFill(ws.Cells[row, 1, row, 4], XlTotalFill);
            ws.Cells[addonFirst, 3, row, 3].Style.Numberformat.Format = AmountFormat;
            ws.Cells[addonFirst, 4, row, 4].Style.Numberformat.Format = MoneyFormat;
            row++;
            row++;
        }

        // Premium calculation — same chain as the old page (PremiumCalculation()).
        var p = m.Premium;
        string tpl = addonLast >= addonFirst ? $"ROUND(SUM(D{addonFirst}:D{addonLast}),2)" : "0";
        string disc = p.DiscountPercent.ToString("0.####", CultureInfo.InvariantCulture);
        string gst = p.GstRate.ToString("0.####", CultureInfo.InvariantCulture);
        XlSection(ws, row++, sec.Next(), "Premium Calculation", "Amount (Rs.)");
        int catRow = row; XlPremium(ws, row++, "Total Premium", cat is null ? "0" : $"ROUND({catRef(cat.TotalPremium)},2)", false);
        int tplRow = row; XlPremium(ws, row++, "Premium for TPL (Add-On Covers)", tpl, false);
        int totalRow = row; XlPremium(ws, row++, "Total", $"ROUND(C{catRow}+C{tplRow},2)", true);
        int discRow = row; XlPremium(ws, row++, "Discount  @ " + Pct(p.DiscountPercent), $"ROUND(C{totalRow}*{disc}/100,2)", false);
        int afterRow = row; XlPremium(ws, row++, "Premium After Discount", $"C{totalRow}-C{discRow}", true);
        int gstRow = row; XlPremium(ws, row++, "GST  @ " + Pct(p.GstRate), $"ROUND(C{afterRow}*{gst}/100,2)", false);
        XlPremium(ws, row, "Premium Payable", $"ROUND(C{afterRow}+C{gstRow},2)", true);
        XlFill(ws.Cells[row, 1, row, 4], XlTotalFill);

        // Claims Details (detail on its own tab, same as MBD) — only when claims were added
        if (ClaimBlocks(m).Count > 0)
        {
            row += 2;
            XlSection(ws, row++, sec.Next(), "Claims Details");
            XlRow(ws, row, "", "Details", $"Refer '{ClaimSheet}' sheet");
        }

        ws.PrinterSettings.Orientation = eOrientation.Portrait;
        ws.PrinterSettings.FitToPage = true;
        ws.PrinterSettings.FitToWidth = 1;
        ws.PrinterSettings.FitToHeight = 0;
    }

    /// <summary>
    /// Old "Category Detail", two rows per boiler: first the Boiler sum insured / rate / premium,
    /// below it the Surrounding Property ones. Sr / Type / Reg No. / Year span both rows.
    /// </summary>
    private static CategoryTotals BuildCategorySheet(ExcelPackage p, BoilerGenerateSlipDTO m)
    {
        // A Sr | B Type of Boiler | C Reg No. | D Year of Mfg | E Cover | F Sum Insured | G Rate (‰) | H Premium
        var ws = NewSheet(p, CategorySheet, 7, 45, 16, 11, 22, 18, 11, 16);
        XlTitle(ws, 1, 8, "Insured: " + m.InsuredName);
        int row = 3;
        XlHeader(ws, row++, 1, "Sr.", "Type of Boiler", "Reg No.", "Year of Mfg",
            "Cover", "Sum Insured (Rs.)", "Rate (‰)", "Premium (Rs.)");
        int first = row;
        foreach (var c in m.Categories)
        {
            foreach (var col in new[] { 1, 2, 3, 4 }) ws.Cells[row, col, row + 1, col].Merge = true;
            ws.Cells[row, 1].Value = c.SrNo;
            ws.Cells[row, 2].Value = c.Description;
            ws.Cells[row, 3].Value = c.RegNo;
            ws.Cells[row, 4].Value = c.MfgYear == 0 ? "" : c.MfgYear;

            ws.Cells[row, 5].Value = CoverBoiler;
            ws.Cells[row, 6].Value = c.BoilerSumInsured;
            ws.Cells[row, 7].Value = c.BoilerRate;
            ws.Cells[row, 8].Formula = $"IF(F{row}=0,0,ROUND(F{row}*G{row}/1000,2))";

            ws.Cells[row + 1, 5].Value = CoverSurr;
            ws.Cells[row + 1, 6].Value = c.SurrSumInsured;
            ws.Cells[row + 1, 7].Value = c.SurrRate;
            ws.Cells[row + 1, 8].Formula = $"IF(F{row + 1}=0,0,ROUND(F{row + 1}*G{row + 1}/1000,2))";

            var range = ws.Cells[row, 1, row + 1, 8];
            range.Style.WrapText = true;
            range.Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            XlBorder(range);
            foreach (var r in new[] { row, row + 1 }) XlBorder(ws.Cells[r, 5, r, 8]);
            row += 2;
        }

        // One TOTAL row with the consolidated premium only (same as the calculator page).
        int totalRow = row;
        ws.Cells[totalRow, 1, totalRow, 7].Merge = true;
        ws.Cells[totalRow, 1].Value = "TOTAL";
        ws.Cells[totalRow, 8].Formula = totalRow > first ? $"SUM(H{first}:H{totalRow - 1})" : "0";
        XlFill(ws.Cells[totalRow, 1, totalRow, 8], XlTotalFill);
        ws.Cells[first, 6, totalRow, 6].Style.Numberformat.Format = AmountFormat;
        ws.Cells[first, 7, totalRow, 7].Style.Numberformat.Format = "0.00####";
        ws.Cells[first, 8, totalRow, 8].Style.Numberformat.Format = MoneyFormat;
        ws.View.FreezePanes(4, 1);
        ws.PrinterSettings.Orientation = eOrientation.Landscape;
        ws.PrinterSettings.FitToPage = true;
        ws.PrinterSettings.FitToWidth = 1;
        ws.PrinterSettings.FitToHeight = 0;
        return new CategoryTotals($"H{totalRow}");
    }

    private static List<BoilerGenerateSlipClaimGroupDTO> ClaimBlocks(BoilerGenerateSlipDTO m)
    {
        var list = new List<BoilerGenerateSlipClaimGroupDTO>(m.ClaimGroups);
        if (list.Count > 0 && m.ClaimConsolidated is { } c) list.Add(c);
        return list;
    }

    private const string ClaimSheet = "Claims Details";

    /// <summary>Same layout as the MBD "Claim Experience" tab: one block per company (+ consolidated).</summary>
    private static void BuildClaimSheet(ExcelPackage p, BoilerGenerateSlipDTO m)
    {
        var ws = NewSheet(p, ClaimSheet, 14, 18, 18, 18, 18, 14, 30);
        var blocks = ClaimBlocks(m);
        if (blocks.Count == 0) { ws.Cells[1, 1].Value = "No claim experience recorded."; return; }

        int row = 1;
        foreach (var g in blocks)
        {
            var title = ws.Cells[row, 1, row, 7];
            title.Merge = true;
            title.Value = g.CompanyName + (string.IsNullOrWhiteSpace(g.LineOfBusiness) ? "" : "  —  " + g.LineOfBusiness);
            title.Style.Font.Bold = true;
            title.Style.Font.Color.SetColor(XlBlueText);
            XlBorder(title);
            row++;

            string[] heads = ["Year", "Premium bef. GST", "Claims Paid", "Outstanding", "Incurred Claims", "Claims Ratio", "Remarks"];
            for (int c = 0; c < heads.Length; c++) ws.Cells[row, c + 1].Value = heads[c];
            XlFill(ws.Cells[row, 1, row, 7], XlTitleFill);
            ws.Cells[row, 1, row, 7].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            row++;

            int first = row;
            foreach (var r in g.Rows)
            {
                ws.Cells[row, 1].Value = r.Year;
                ws.Cells[row, 2].Value = r.Premium;
                ws.Cells[row, 3].Value = r.ClaimPaid;
                ws.Cells[row, 4].Value = r.ClaimOutstanding;
                ws.Cells[row, 5].Formula = $"C{row}+D{row}";
                ws.Cells[row, 6].Formula = $"IF(B{row}=0,0,E{row}/B{row})";
                ws.Cells[row, 7].Value = r.Remarks;
                ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                XlBorder(ws.Cells[row, 1, row, 7]);
                row++;
            }

            ws.Cells[row, 1].Value = "TOTAL";
            ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            foreach (var col in new[] { "B", "C", "D", "E" })
                ws.Cells[$"{col}{row}"].Formula = row > first ? $"SUM({col}{first}:{col}{row - 1})" : "0";
            ws.Cells[row, 6].Formula = $"IF(B{row}=0,0,E{row}/B{row})";
            XlFill(ws.Cells[row, 1, row, 7], XlTitleFill);

            ws.Cells[first, 2, row, 5].Style.Numberformat.Format = MoneyFormat;
            ws.Cells[first, 6, row, 6].Style.Numberformat.Format = "0.00%";
            ws.Cells[first, 2, row, 6].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
            row += 2;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  WORD (HTML saved as .doc — same approach as the old page and CPM / MBD)
    // ══════════════════════════════════════════════════════════════════════
    public byte[] BuildWord(BoilerGenerateSlipDTO m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var sb = new StringBuilder(32 * 1024);
        sb.Append("<!DOCTYPE html><html xmlns:o='urn:schemas-microsoft-com:office:office' xmlns:w='urn:schemas-microsoft-com:office:word' xmlns='http://www.w3.org/TR/REC-html40'><head>");
        sb.Append("<meta http-equiv='Content-Type' content='text/html; charset=utf-8'/><meta name='ProgId' content='Word.Document'/><style>");
        sb.Append("@page Section1 { size:11.69in 8.27in; margin:0.45in; mso-page-orientation:landscape; } div.Section1 { page:Section1; }");
        sb.Append("body{font-family:Arial,Helvetica,sans-serif;color:#111827;font-size:10pt;}");
        sb.Append("h1{color:#0739b8;font-size:15pt;background:#C9D8F0;padding:8pt 12pt;border:1pt solid #A0B8D8;text-align:center;}");
        sb.Append("h2{color:#0739b8;font-size:12pt;border-bottom:2pt solid #0739b8;padding-bottom:3pt;margin-top:16pt;}");
        sb.Append("table{width:100%;border-collapse:collapse;font-size:9pt;margin-bottom:8pt;}");
        sb.Append("th{background:#0739b8;color:#fff;border:1pt solid #000;padding:4pt;text-align:left;}");
        sb.Append("td{border:1pt solid #000;padding:4pt;vertical-align:top;}");
        sb.Append("td.c{text-align:center;width:36pt;}td.r{text-align:right;white-space:nowrap;}td.l{font-weight:bold;width:200pt;}");
        sb.Append("tr.t td{font-weight:bold;background:#EAF1FF;} .s{color:#6b7280;font-size:8.5pt;} table.claim th{background:#C9D8F0;color:#0739b8;text-align:center;}");
        sb.Append("</style></head><body><div class='Section1'>");

        sb.Append("<h1>").Append(H(SlipTitle(m)));
        if (!string.IsNullOrWhiteSpace(m.EntityName))
            sb.Append("<br/><span style='font-size:9pt;font-weight:normal'>").Append(H(m.EntityName)).Append("</span>");
        sb.Append("</h1>");

        var sec = new SectionNo();

        // Quotation details
        sb.Append("<h2>").Append(sec.Next()).Append(". Quotation Details</h2><table><tbody>");
        foreach (var (sr, label, value) in DetailRows(m))
            sb.Append("<tr><td class='c'>").Append(H(sr)).Append("</td><td class='l'>").Append(H(label)).Append("</td><td>").Append(HM(value)).Append("</td></tr>");
        sb.Append("</tbody></table>");

        // Category detail — only when boilers were added
        if (m.Categories.Count > 0)
        {
            sb.Append("<h2>").Append(sec.Next()).Append(". Category Detail</h2>");
            // Two rows per boiler: Boiler first, Surrounding Property below.
            sb.Append("<table><thead><tr><th style='width:30pt'>Sr.</th><th>Type of Boiler</th><th>Reg No.</th><th>Year of Mfg</th>")
              .Append("<th>Cover</th><th>Sum Insured</th><th>Rate (&#8240;)</th><th>Premium</th></tr></thead><tbody>");
            foreach (var c in m.Categories)
            {
                sb.Append("<tr><td class='c' rowspan='2'>").Append(c.SrNo).Append("</td><td rowspan='2'>").Append(H(c.Description))
                  .Append("</td><td rowspan='2'>").Append(H(c.RegNo)).Append("</td><td class='c' rowspan='2'>").Append(c.MfgYear == 0 ? "" : c.MfgYear.ToString())
                  .Append("</td><td>").Append(CoverBoiler).Append("</td><td class='r'>").Append(Amt(c.BoilerSumInsured))
                  .Append("</td><td class='r'>").Append(Rate(c.BoilerRate)).Append("</td><td class='r'>").Append(Money(c.BoilerPremium)).Append("</td></tr>");
                sb.Append("<tr><td>").Append(CoverSurr).Append("</td><td class='r'>").Append(Amt(c.SurrSumInsured))
                  .Append("</td><td class='r'>").Append(Rate(c.SurrRate)).Append("</td><td class='r'>").Append(Money(c.SurrPremium)).Append("</td></tr>");
            }
            // One Total row with the consolidated premium only (same as the calculator page).
            sb.Append("<tr class='t'><td colspan='7'>Total</td><td class='r'>")
              .Append(Money(m.Categories.Sum(c => c.BoilerPremium + c.SurrPremium))).Append("</td></tr></tbody></table>");
        }

        // Add-ons — only when selected
        if (m.Addons.Count > 0)
        {
            sb.Append("<h2>").Append(sec.Next()).Append(". Add-On Covers</h2>");
            sb.Append("<table><thead><tr><th style='width:36pt'>Index</th><th>Add-On Cover</th><th>Sum Insured</th><th>Percentage</th><th>Premium</th></tr></thead><tbody>");
            int i = 1;
            foreach (var a in m.Addons)
                sb.Append("<tr><td class='c'>").Append(i++).Append("</td><td>").Append(H(a.Name)).Append("</td><td class='r'>").Append(Amt(a.SumInsured))
                  .Append("</td><td class='r'>").Append(Rate6(a.Rate)).Append("</td><td class='r'>").Append(Money(a.Premium)).Append("</td></tr>");
            sb.Append("<tr class='t'><td colspan='4'>Total</td><td class='r'>").Append(Money(m.AddonTotalPremium)).Append("</td></tr></tbody></table>");
        }

        // Premium calculation
        sb.Append("<h2>").Append(sec.Next()).Append(". Premium Calculation</h2><table style='width:60%'><tbody>");
        foreach (var (label, hint, amount, bold) in PremiumRows(m))
            sb.Append(bold ? "<tr class='t'>" : "<tr>").Append("<td>").Append(H(label)).Append(hint == "" ? "" : " <span class='s'>" + H(hint) + "</span>")
              .Append("</td><td class='r' style='width:160pt'>Rs. ").Append(Money(amount)).Append("</td></tr>");
        sb.Append("</tbody></table>");

        // 5 — Claims Details (same as MBD)
        var blocks = ClaimBlocks(m);
        if (blocks.Count > 0)
        {
            sb.Append("<h2>").Append(sec.Next()).Append(". Claims Details</h2>");
            foreach (var g in blocks)
            {
                sb.Append("<h3>").Append(H(g.CompanyName)).Append(string.IsNullOrWhiteSpace(g.LineOfBusiness) ? "" : " — " + H(g.LineOfBusiness))
                  .Append("</h3><table class='claim'><thead><tr><th>Year</th><th>Premium bef. GST</th><th>Claims Paid</th><th>Outstanding</th><th>Incurred Claims</th><th>Claims Ratio</th><th>Remarks</th></tr></thead><tbody>");
                foreach (var r in g.Rows)
                    sb.Append("<tr><td class='c' style='width:auto'>").Append(H(r.Year)).Append("</td><td class='r'>").Append(Money(r.Premium))
                      .Append("</td><td class='r'>").Append(Money(r.ClaimPaid)).Append("</td><td class='r'>").Append(Money(r.ClaimOutstanding))
                      .Append("</td><td class='r'>").Append(Money(r.IncurredClaims)).Append("</td><td class='r'>").Append(Pct(r.ClaimRatio))
                      .Append("</td><td>").Append(H(r.Remarks)).Append("</td></tr>");
                sb.Append("<tr class='t'><td class='c' style='width:auto'>TOTAL</td><td class='r'>").Append(Money(g.TotalPremium)).Append("</td><td class='r'>")
                  .Append(Money(g.TotalPaid)).Append("</td><td class='r'>").Append(Money(g.TotalOutstanding)).Append("</td><td class='r'>")
                  .Append(Money(g.TotalIncurred)).Append("</td><td class='r'>").Append(Pct(g.TotalRatio)).Append("</td><td></td></tr></tbody></table>");
            }
        }

        sb.Append("</div></body></html>");
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    private static string H(string? s) => WebUtility.HtmlEncode(s ?? "");
    private static string HM(string? s) => H(s).Replace("\r\n", "<br/>").Replace("\n", "<br/>");

    // ══════════════════════════════════════════════════════════════════════
    //  PDF (iTextSharp, landscape A4)
    // ══════════════════════════════════════════════════════════════════════
    private static readonly BaseColor PdfBlue = new(7, 57, 184);
    private static readonly BaseColor PdfLight = new(234, 241, 255);
    private static readonly BaseColor PdfTitleFill = new(201, 216, 240);
    private static Font PdfFont(float size, int style = Font.NORMAL, BaseColor? color = null)
        => new(Font.FontFamily.HELVETICA, size, style, color ?? BaseColor.BLACK);

    public byte[] BuildPdf(BoilerGenerateSlipDTO m)
    {
        ArgumentNullException.ThrowIfNull(m);
        using var ms = new MemoryStream();
        using (var doc = new Document(PageSize.A4.Rotate(), 28f, 28f, 32f, 32f))
        {
            PdfWriter.GetInstance(doc, ms);
            doc.Open();

            var titleTable = new PdfPTable(1) { WidthPercentage = 100 };
            var title = SlipTitle(m) + (string.IsNullOrWhiteSpace(m.EntityName) ? "" : "\n" + m.EntityName);
            titleTable.AddCell(new PdfPCell(new Phrase(title, PdfFont(13, Font.BOLD, PdfBlue)))
            { BackgroundColor = PdfTitleFill, Padding = 8, HorizontalAlignment = Element.ALIGN_CENTER });
            doc.Add(titleTable);

            var sec = new SectionNo();

            // Quotation details
            Heading(doc, sec.Next() + ". Quotation Details");
            var det = new PdfPTable(new[] { 6f, 30f, 64f }) { WidthPercentage = 100, SpacingAfter = 4 };
            foreach (var (sr, label, value) in DetailRows(m))
            {
                Cell(det, sr, align: Element.ALIGN_CENTER);
                Cell(det, label, bold: true);
                Cell(det, value);
            }
            doc.Add(det);

            // Category detail — only when boilers were added
            if (m.Categories.Count > 0)
            {
                Heading(doc, sec.Next() + ". Category Detail");
                // Two rows per boiler: Boiler first, Surrounding Property below.
                var ct = Table(new[] { 4f, 32f, 11f, 7f, 14f, 12f, 8f, 12f },
                    "Sr.", "Type of Boiler", "Reg No.", "Year of Mfg", "Cover", "Sum Insured", "Rate (‰)", "Premium");
                PdfPCell Span(string text, int align = Element.ALIGN_LEFT) =>
                    new(new Phrase(text, PdfFont(8))) { Rowspan = 2, Padding = 4, HorizontalAlignment = align };
                foreach (var c in m.Categories)
                {
                    ct.AddCell(Span(c.SrNo.ToString(), Element.ALIGN_CENTER));
                    ct.AddCell(Span(c.Description));
                    ct.AddCell(Span(c.RegNo));
                    ct.AddCell(Span(c.MfgYear == 0 ? "" : c.MfgYear.ToString(), Element.ALIGN_CENTER));
                    Cell(ct, CoverBoiler);
                    Cell(ct, Amt(c.BoilerSumInsured), align: Element.ALIGN_RIGHT); Cell(ct, Rate(c.BoilerRate), align: Element.ALIGN_RIGHT);
                    Cell(ct, Money(c.BoilerPremium), align: Element.ALIGN_RIGHT);
                    Cell(ct, CoverSurr);
                    Cell(ct, Amt(c.SurrSumInsured), align: Element.ALIGN_RIGHT); Cell(ct, Rate(c.SurrRate), align: Element.ALIGN_RIGHT);
                    Cell(ct, Money(c.SurrPremium), align: Element.ALIGN_RIGHT);
                }
                // One Total row with the consolidated premium only (same as the calculator page).
                ct.AddCell(new PdfPCell(new Phrase("Total", PdfFont(8, Font.BOLD))) { Colspan = 7, BackgroundColor = PdfLight, Padding = 4 });
                Cell(ct, Money(m.Categories.Sum(c => c.BoilerPremium + c.SurrPremium)), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                doc.Add(ct);
            }

            // Add-ons — only when selected
            if (m.Addons.Count > 0)
            {
                Heading(doc, sec.Next() + ". Add-On Covers");
                var at = Table(new[] { 6f, 46f, 18f, 12f, 18f }, "Index", "Add-On Cover", "Sum Insured", "Percentage", "Premium");
                int i = 1;
                foreach (var a in m.Addons)
                {
                    Cell(at, (i++).ToString(), align: Element.ALIGN_CENTER); Cell(at, a.Name);
                    Cell(at, Amt(a.SumInsured), align: Element.ALIGN_RIGHT); Cell(at, Rate6(a.Rate), align: Element.ALIGN_RIGHT);
                    Cell(at, Money(a.Premium), align: Element.ALIGN_RIGHT);
                }
                at.AddCell(new PdfPCell(new Phrase("Total", PdfFont(8, Font.BOLD))) { Colspan = 4, BackgroundColor = PdfLight, Padding = 4 });
                Cell(at, Money(m.AddonTotalPremium), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                doc.Add(at);
            }

            // Premium calculation
            Heading(doc, sec.Next() + ". Premium Calculation");
            var pt = new PdfPTable(new[] { 70f, 30f }) { WidthPercentage = 60, HorizontalAlignment = Element.ALIGN_LEFT };
            foreach (var (label, hint, amount, bold) in PremiumRows(m))
            {
                var fill = label == "Premium Payable" ? PdfTitleFill : (bold ? PdfLight : null);
                Cell(pt, label + (hint == "" ? "" : "  " + hint), bold: bold, fill: fill);
                Cell(pt, "Rs. " + Money(amount), bold: bold, align: Element.ALIGN_RIGHT, fill: fill);
            }
            doc.Add(pt);

            // 5 — Claims Details (same as MBD)
            var blocks = ClaimBlocks(m);
            if (blocks.Count > 0)
            {
                Heading(doc, sec.Next() + ". Claims Details");
                foreach (var g in blocks)
                {
                    var t = new PdfPTable(new[] { 12f, 15f, 15f, 15f, 15f, 10f, 18f }) { WidthPercentage = 100, SpacingAfter = 6 };
                    var head = g.CompanyName.ToUpperInvariant() + (string.IsNullOrWhiteSpace(g.LineOfBusiness) ? "" : "  -  " + g.LineOfBusiness);
                    t.AddCell(new PdfPCell(new Phrase(head, PdfFont(8, Font.BOLD, PdfBlue))) { Colspan = 7, Padding = 4 });
                    foreach (var hd in new[] { "Year", "Premium bef. GST", "Claims Paid", "Outstanding", "Incurred Claims", "Claims Ratio", "Remarks" })
                        t.AddCell(new PdfPCell(new Phrase(hd, PdfFont(7.5f, Font.BOLD, PdfBlue))) { BackgroundColor = PdfTitleFill, Padding = 3, HorizontalAlignment = Element.ALIGN_CENTER });
                    foreach (var r in g.Rows)
                    {
                        Cell(t, r.Year, align: Element.ALIGN_CENTER);
                        Cell(t, Money(r.Premium), align: Element.ALIGN_RIGHT);
                        Cell(t, Money(r.ClaimPaid), align: Element.ALIGN_RIGHT);
                        Cell(t, Money(r.ClaimOutstanding), align: Element.ALIGN_RIGHT);
                        Cell(t, Money(r.IncurredClaims), align: Element.ALIGN_RIGHT);
                        Cell(t, Pct(r.ClaimRatio), align: Element.ALIGN_RIGHT);
                        Cell(t, r.Remarks);
                    }
                    Cell(t, "TOTAL", bold: true, align: Element.ALIGN_CENTER, fill: PdfLight);
                    Cell(t, Money(g.TotalPremium), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                    Cell(t, Money(g.TotalPaid), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                    Cell(t, Money(g.TotalOutstanding), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                    Cell(t, Money(g.TotalIncurred), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                    Cell(t, Pct(g.TotalRatio), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                    Cell(t, "", fill: PdfLight);
                    doc.Add(t);
                }
            }

            doc.Close();
        }
        return ms.ToArray();
    }

    private static PdfPTable Table(float[] widths, params string[] headers)
    {
        var t = new PdfPTable(widths) { WidthPercentage = 100, SpacingAfter = 4 };
        foreach (var h in headers)
            t.AddCell(new PdfPCell(new Phrase(h, PdfFont(8, Font.BOLD, BaseColor.WHITE))) { BackgroundColor = PdfBlue, Padding = 4 });
        t.HeaderRows = 1;
        return t;
    }

    private static void Cell(PdfPTable t, string? text, bool bold = false, int align = Element.ALIGN_LEFT, BaseColor? fill = null)
    {
        var c = new PdfPCell(new Phrase(text ?? "", PdfFont(8, bold ? Font.BOLD : Font.NORMAL))) { Padding = 4, HorizontalAlignment = align };
        if (fill != null) c.BackgroundColor = fill;
        t.AddCell(c);
    }

    private static void Heading(Document doc, string text) =>
        doc.Add(new Paragraph(text, PdfFont(11, Font.BOLD, PdfBlue)) { SpacingBefore = 10, SpacingAfter = 4 });

    private static void Note(Document doc, string text) => doc.Add(new Paragraph(text ?? "", PdfFont(9)) { SpacingAfter = 4 });
}
