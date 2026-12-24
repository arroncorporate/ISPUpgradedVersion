using System.Globalization;
using System.Net;
using System.Text;
using ArronInsurance.Api.DTOs.MBD;
using iTextSharp.text;
using iTextSharp.text.pdf;
using OfficeOpenXml;
using OfficeOpenXml.Style;

namespace ArronInsurance.Api.Services.MBD;

/// <summary>Excel / Word / PDF builders for MBD Generate Slip (mirrors CPMGenerateSlipExportService).</summary>
public interface IMbdGenerateSlipExportService
{
    byte[] BuildExcel(MbdGenerateSlipDTO model);
    byte[] BuildWord(MbdGenerateSlipDTO model);
    byte[] BuildPdf(MbdGenerateSlipDTO model);
}

/// <summary>
/// Section order (same as mbd-generate-slip.html):
///   Quotation Details · Description &amp; Premium · Add-On Covers · Premium Breakdown ·
///   Excess · Coverage · All Other Terms/Conditions/Exclusions · Claim Experience
///   Sections without data (and their headings) are skipped; numbers close up.
/// Excel : 3 tabs like CPM — "RFQ-MBD", "Annexure A" (Description &amp; Premium) and "Claim Experience";
///         totals, discount, GST and net payable stay live formulas (old MBD_print_policy export).
/// Word  : Word-compatible HTML (.doc), same as the old page and CPM.
/// PDF   : iTextSharp, landscape A4.
/// </summary>
public sealed class MbdGenerateSlipExportService : IMbdGenerateSlipExportService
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
    private static string SlipTitle(MbdGenerateSlipDTO m) => "Request for Quote for Renewal of " + m.ProductName + " Policy";

    private static string SubTitle(MbdGenerateSlipDTO m) =>
        "MBD — Generate Slip" + (string.IsNullOrWhiteSpace(m.EntityName) ? "" : $" ({m.EntityName.Trim()})");

    /// <summary>Quote slip particulars — the old print page rows plus the new MBD fields.</summary>
    internal static List<(string Sr, string Label, string Value)> DetailRows(MbdGenerateSlipDTO m)
    {
        var rows = new List<(string Label, string Value)>
        {
            ("Quote Number", m.QuoteNumber),
            ("Name Of Insured", m.InsuredName),
            ("Address", m.Address)
        };
        if (!string.IsNullOrWhiteSpace(m.OtherDetail)) rows.Add(("Other Detail", m.OtherDetail));
        rows.Add(("Policy Period", m.PolicyPeriod));
        rows.Add(("Expiring Year Policy No.", m.ExpiringYearPolicyNo));
        if (m.PreviousPolicyExpiryDate is not null)
            rows.Add(("Previous Policy Expiry Date", MbdGenerateSlipDTO.DateOrNa(m.PreviousPolicyExpiryDate)));
        rows.Add(("Location Cover", m.LocationCover));
        rows.Add(("Policy Type", m.PolicyType));
        rows.Add(("Insurance Company", m.InsuranceCompanyName));
        if (m.ShortPeriodInsurance > 0) rows.Add(("Short Period Insurance", m.ShortPeriodInsurance + "%"));
        if (m.Hypothecation.Count > 0) rows.Add(("Hypothecation", string.Join("\n", m.Hypothecation)));
        // Null / empty particulars are not shown; Sr. numbers close up.
        return rows.Where(r => !string.IsNullOrWhiteSpace(r.Value))
                   .Select((r, i) => ((i + 1).ToString(), r.Label, r.Value ?? "")).ToList();
    }

    private static bool Has(string? s) => !string.IsNullOrWhiteSpace(s);
    private sealed class SectionNo { private int _n; public string Next() => (++_n).ToString(); }

    internal static List<(string Label, string Hint, decimal Amount, bool Bold)> PremiumRows(MbdGenerateSlipDTO m)
    {
        var p = m.Premium;
        return
        [
            ("Total Premium", "", p.TotalPremium, true),
            ("Discount", "@ " + Pct(p.DiscountPercent), p.DiscountAmount, false),
            ("Premium After Discount", "", p.AfterDiscountPremium, true),
            ("Add GST", "@ " + Pct(p.GstRate), p.GstAmount, false),
            ("Net Payable", "", p.PayablePremium, true)
        ];
    }

    private static List<MbdGenerateSlipClaimGroupDTO> ClaimBlocks(MbdGenerateSlipDTO m)
    {
        var list = new List<MbdGenerateSlipClaimGroupDTO>(m.ClaimGroups);
        if (list.Count > 0 && m.ClaimConsolidated is { } c) list.Add(c);
        return list;
    }

    private static string Amt(decimal v) => Math.Round(v, 0, MidpointRounding.ToEven).ToString("N0", India);
    private static string Money(decimal v) => v.ToString("N2", India);
    private static string Num(decimal v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    private static string Pct(decimal v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture) + "%";
    private static string ExpiryName(MbdGenerateSlipDTO m) =>
        string.IsNullOrWhiteSpace(m.AnnexureFileName) ? "Download expiry policy" : m.AnnexureFileName.Trim();
    private static string OrDash(string? s) => string.IsNullOrWhiteSpace(s) ? "-" : s.Trim();

    // ══════════════════════════════════════════════════════════════════════
    //  EXCEL — 3 tabs, same structure as CPM Generate Slip:
    //    "RFQ-MBD" (slip) · "Annexure A" (Description & Premium) · "Claim Experience"
    // ══════════════════════════════════════════════════════════════════════
    public byte[] BuildExcel(MbdGenerateSlipDTO model)
    {
        ArgumentNullException.ThrowIfNull(model);
        // Same license call as the CPM / Engineering exports (EPPlus 8).
        ExcelPackage.License.SetNonCommercialPersonal("Deepak Dubey");

        using var package = new ExcelPackage();
        var rfq = NewSheet(package, "RFQ-MBD", 7, 42, 45, 45);
        // Extra tabs only when they have data (0 = no Annexure tab; formulas then use 0).
        int annexureTotalRow = model.RiskRows.Count > 0 ? BuildAnnexureSheet(package, model) : 0;
        BuildRfqSheet(rfq, model, annexureTotalRow);
        if (ClaimBlocks(model).Count > 0) BuildClaimSheet(package, model);
        BuildUploadedSheets(package, model);
        return package.GetAsByteArray();
    }

    private const string AnnexureSheet = "Annexure A";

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

    /// <summary>A text block merged across A:D (excess, coverage, other terms).</summary>
    private static void XlText(ExcelWorksheet ws, int row, string text)
    {
        text = OrDash(text);
        var r = ws.Cells[row, 1, row, 4];
        r.Merge = true;
        r.Value = text;
        r.Style.WrapText = true;
        r.Style.VerticalAlignment = ExcelVerticalAlignment.Top;
        XlBorder(r);
        var lines = Math.Max(text.Count(ch => ch == '\n') + 1, (int)Math.Ceiling(text.Length / 125.0));
        ws.Row(row).Height = Math.Max(16, 14 * lines);
    }

    /// <summary>Premium line: label in B, amount (live formula) in C:D.</summary>
    private static void XlPremium(ExcelWorksheet ws, int row, string label, string formula, bool bold)
    {
        XlRow(ws, row, "", label, null, bold);
        ws.Cells[row, 3].Formula = formula;
        ws.Cells[row, 3].Style.Numberformat.Format = AmountFormat;
        ws.Cells[row, 3].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
        ws.Cells[row, 3].Style.Font.Bold = bold;
    }

    private static void BuildRfqSheet(ExcelWorksheet ws, MbdGenerateSlipDTO m, int annexureTotalRow)
    {
        int row = 1;
        XlTitle(ws, row, 4, SlipTitle(m) +(string.IsNullOrWhiteSpace(m.EntityName) ? "" : $"  ({m.EntityName.Trim()})"));
        row += 2;

        var sec = new SectionNo();

        // Quotation details
        XlSection(ws, row++, sec.Next(), "Quotation Details");
        XlHeader(ws, row, 1, "Sr.", "Particulars", "Description", "");
        ws.Cells[row, 3, row, 4].Merge = true; row++;
        foreach (var (sr, label, value) in DetailRows(m)) XlRow(ws, row++, sr, label, value);
        if (!string.IsNullOrWhiteSpace(m.AnnexureUrl))
        {
            XlRow(ws, row, "", "Expiry Policy", ExpiryName(m));
            ws.Cells[row, 3].Hyperlink = new Uri(m.AnnexureUrl);
            ws.Cells[row, 3].Style.Font.UnderLine = true;
            ws.Cells[row, 3].Style.Font.Color.SetColor(System.Drawing.Color.FromArgb(29, 78, 216));
            row++;
        }
        row++;

        // Uploaded Excel file: name, download link and the tabs that hold its data
        if (HasFile(m))
        {
            XlSection(ws, row++, "", "Attached Excel File");
            XlRow(ws, row, "", "File Name", FileName(m));
            if (Has(m.DescriptionFileUrl))
            {
                ws.Cells[row, 3].Hyperlink = new Uri(m.DescriptionFileUrl);
                ws.Cells[row, 3].Style.Font.UnderLine = true;
                ws.Cells[row, 3].Style.Font.Color.SetColor(System.Drawing.Color.FromArgb(29, 78, 216));
            }
            row++;
            XlRow(ws, row++, "", "Contents", m.DescriptionSheets.Count > 0
                ? string.Join("\n", m.DescriptionSheets.Select((s, i) => $"Sheet '{UploadTabName(i, s.Name)}' — {s.Rows.Count} rows"))
                : m.DescriptionFileNote);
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
                ws.Cells[row, 2].Value = a.Name + (a.Rate == 0 ? "" : $"  @ {Num(a.Rate)}%");
                ws.Cells[row, 3].Value = a.SumInsured;
                ws.Cells[row, 4].Value = Math.Round(a.Premium, 0, MidpointRounding.ToEven);
                ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                var rg = ws.Cells[row, 1, row, 4]; rg.Style.WrapText = true; rg.Style.VerticalAlignment = ExcelVerticalAlignment.Top; XlBorder(rg);
                row++;
            }
            addonLast = row - 1;
            ws.Cells[row, 1, row, 3].Merge = true;
            ws.Cells[row, 1].Value = "Total";
            ws.Cells[row, 4].Formula = $"SUM(D{addonFirst}:D{addonLast})";
            XlFill(ws.Cells[row, 1, row, 4], XlTotalFill);
            ws.Cells[addonFirst, 3, row, 4].Style.Numberformat.Format = AmountFormat;
            row++;
            row++;
        }

        // Annexure — Description & Premium detail on its own tab (as CPM); only when rows exist.
        string annexRef(string col) => annexureTotalRow > 0 ? $"'{AnnexureSheet}'!{col}{annexureTotalRow}" : "0";
        if (annexureTotalRow > 0)
        {
            XlSection(ws, row++, sec.Next(), "Annexure — Description & Premium");
            XlPremium(ws, row++, "Total Value / Sum Insured", annexRef("D"), true);
            XlPremium(ws, row++, "Total Premium (Description)", annexRef("G"), true);
            XlRow(ws, row++, "", "Details", $"Refer '{AnnexureSheet}' sheet");
            row++;
        }

        // 4. Premium breakdown — same formula chain as the old Excel export
        //    (Total = ROUND(description + add-ons) → Discount @ → After Discount → GST @ → Net Payable).
        var p = m.Premium;
        string addonSum = addonLast >= addonFirst ? $"SUM(D{addonFirst}:D{addonLast})" : "0";
        string disc = p.DiscountPercent.ToString("0.####", CultureInfo.InvariantCulture);
        string gst = p.GstRate.ToString("0.####", CultureInfo.InvariantCulture);
        XlSection(ws, row++, sec.Next(), "Premium Breakdown", "Amount (Rs.)");
        int totalRow = row;
        XlPremium(ws, row++, "Total Premium", $"ROUND({annexRef("G")}+{addonSum},0)", true);
        int discRow = row;
        XlPremium(ws, row++, "Discount  @ " + Pct(p.DiscountPercent), $"C{totalRow}*{disc}/100", false);
        int afterRow = row;
        XlPremium(ws, row++, "Premium After Discount", $"C{totalRow}-C{discRow}", true);
        int gstRow = row;
        XlPremium(ws, row++, "Add GST  @ " + Pct(p.GstRate), $"C{afterRow}*{gst}/100", false);
        XlPremium(ws, row, "Net Payable", $"C{afterRow}+C{gstRow}", true);
        XlFill(ws.Cells[row, 1, row, 4], XlTotalFill);
        row += 1;

        // Excess, coverage, other terms — each only when entered
        foreach (var (title, text) in new[] { ("Excess", m.Excess), ("Coverage", m.Coverage), ("All Other Terms / Conditions / Exclusions", m.OtherTerms) })
        {
            if (!Has(text)) continue;
            row++;
            XlSection(ws, row++, sec.Next(), title);
            XlText(ws, row++, text);
        }

        // Claim experience (detail on its own tab) — only when claims were added
        if (ClaimBlocks(m).Count > 0)
        {
            row++;
            XlSection(ws, row++, sec.Next(), "MBD Claim Experience");
            XlRow(ws, row, "", "Details", "Refer 'Claim Experience' sheet");
        }

        ws.PrinterSettings.Orientation = eOrientation.Portrait;
        ws.PrinterSettings.FitToPage = true;
        ws.PrinterSettings.FitToWidth = 1;
        ws.PrinterSettings.FitToHeight = 0;
    }

    /// <summary>Description &amp; Premium rows ("Category" grid of the old slip). Returns the TOTAL row.</summary>
    private static int BuildAnnexureSheet(ExcelPackage p, MbdGenerateSlipDTO m)
    {
        var ws = NewSheet(p, AnnexureSheet, 9, 40, 40, 20, 12, 10, 18);
        XlTitle(ws, 1, 7, "Insured: " + m.InsuredName);
        int row = 3;
        XlHeader(ws, row++, 1, "Sr. No.", "Description", "Details", "Value / Sum Insured (Rs.)", "Risk Code", "Rate (%)", "Premium (Rs.)");
        int first = row;
        foreach (var r in m.RiskRows)
        {
            ws.Cells[row, 1].Value = r.SrNo;
            ws.Cells[row, 2].Value = r.Description;
            ws.Cells[row, 3].Value = r.Details;
            ws.Cells[row, 4].Value = r.SumInsured;
            ws.Cells[row, 5].Value = r.RiskCode;
            ws.Cells[row, 6].Value = r.Rate;
            ws.Cells[row, 7].Value = r.Premium;
            var range = ws.Cells[row, 1, row, 7];
            range.Style.WrapText = true;
            range.Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            XlBorder(range);
            row++;
        }
        ws.Cells[row, 1].Value = "TOTAL";
        ws.Cells[row, 1, row, 3].Merge = true;
        ws.Cells[row, 4].Formula = row > first ? $"SUM(D{first}:D{row - 1})" : "0";
        ws.Cells[row, 7].Formula = row > first ? $"SUM(G{first}:G{row - 1})" : "0";
        XlFill(ws.Cells[row, 1, row, 7], XlTotalFill);
        ws.Cells[first, 4, row, 4].Style.Numberformat.Format = AmountFormat;
        ws.Cells[first, 6, row, 6].Style.Numberformat.Format = "0.000";
        ws.Cells[first, 7, row, 7].Style.Numberformat.Format = AmountFormat;
        ws.View.FreezePanes(4, 1);
        ws.PrinterSettings.Orientation = eOrientation.Landscape;
        ws.PrinterSettings.FitToPage = true;
        ws.PrinterSettings.FitToWidth = 1;
        ws.PrinterSettings.FitToHeight = 0;
        return row;
    }

    private static bool HasFile(MbdGenerateSlipDTO m) => Has(m.DescriptionFilePath);
    private static string FileName(MbdGenerateSlipDTO m) => Has(m.DescriptionFileName) ? m.DescriptionFileName : "Uploaded file";

    private static string UploadTabName(int index, string name)
    {
        foreach (var c in new[] { ':', '\\', '/', '?', '*', '[', ']', '\'' }) name = name.Replace(c, '-');
        var tab = $"File {index + 1} - {name.Trim()}";
        return tab.Length > 31 ? tab[..31] : tab;
    }

    /// <summary>One tab per sheet of the uploaded file, with its values as they appear in the file.</summary>
    private static void BuildUploadedSheets(ExcelPackage p, MbdGenerateSlipDTO m)
    {
        for (int i = 0; i < m.DescriptionSheets.Count; i++)
        {
            var sheet = m.DescriptionSheets[i];
            var ws = NewSheet(p, UploadTabName(i, sheet.Name));
            int columns = sheet.Rows[0].Count;
            for (int r = 0; r < sheet.Rows.Count; r++)
                for (int c = 0; c < columns; c++)
                {
                    var text = sheet.Rows[r][c];
                    if (text.Length == 0) continue;
                    // Plain numbers stay numbers; codes with a leading zero and long ids stay text.
                    bool numeric = text.Length <= 15 && !(text.Length > 1 && text[0] == '0' && text[1] != '.')
                        && double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _);
                    ws.Cells[r + 1, c + 1].Value = numeric ? double.Parse(text, CultureInfo.InvariantCulture) : text;
                }
            var all = ws.Cells[1, 1, sheet.Rows.Count, columns];
            XlBorder(all);
            all.Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            for (int c = 1; c <= columns; c++)
            {
                int longest = sheet.Rows.Max(r => r[c - 1].Length);
                ws.Column(c).Width = Math.Clamp(longest + 2, 8, 45);
            }
            all.Style.WrapText = true;
            ws.PrinterSettings.Orientation = eOrientation.Landscape;
            ws.PrinterSettings.FitToPage = true;
            ws.PrinterSettings.FitToWidth = 1;
            ws.PrinterSettings.FitToHeight = 0;
        }
    }

    private static void BuildClaimSheet(ExcelPackage p, MbdGenerateSlipDTO m)
    {
        var ws = NewSheet(p, "Claim Experience", 14, 18, 18, 18, 18, 14, 30);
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
    //  WORD (HTML saved as .doc — same approach as the old page and CPM)
    // ══════════════════════════════════════════════════════════════════════
    public byte[] BuildWord(MbdGenerateSlipDTO m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var sb = new StringBuilder(32 * 1024);
        sb.Append("<!DOCTYPE html><html xmlns:o='urn:schemas-microsoft-com:office:office' xmlns:w='urn:schemas-microsoft-com:office:word' xmlns='http://www.w3.org/TR/REC-html40'><head>");
        sb.Append("<meta http-equiv='Content-Type' content='text/html; charset=utf-8'/><meta name='ProgId' content='Word.Document'/><style>");
        sb.Append("@page Section1 { size:11.69in 8.27in; margin:0.45in; mso-page-orientation:landscape; } div.Section1 { page:Section1; }");
        sb.Append("body{font-family:Arial,Helvetica,sans-serif;color:#111827;font-size:10pt;}");
        sb.Append("h1{color:#0739b8;font-size:15pt;background:#C9D8F0;padding:8pt 12pt;border:1pt solid #A0B8D8;text-align:center;}");
        sb.Append("h2{color:#0739b8;font-size:12pt;border-bottom:2pt solid #0739b8;padding-bottom:3pt;margin-top:16pt;}");
        sb.Append("h3{color:#0739b8;font-size:10pt;margin:10pt 0 4pt;text-transform:uppercase;}");
        sb.Append("table{width:100%;border-collapse:collapse;font-size:9pt;margin-bottom:8pt;}");
        sb.Append("th{background:#0739b8;color:#fff;border:1pt solid #000;padding:4pt;text-align:left;}");
        sb.Append("td{border:1pt solid #000;padding:4pt;vertical-align:top;}");
        sb.Append("td.c{text-align:center;width:36pt;}td.r{text-align:right;white-space:nowrap;}td.l{font-weight:bold;width:200pt;}");
        sb.Append("tr.t td{font-weight:bold;background:#EAF1FF;} table.claim th{background:#C9D8F0;color:#0739b8;text-align:center;}");
        sb.Append(".s{color:#6b7280;font-size:8.5pt;} p.block{white-space:pre-wrap;border:1pt solid #d1d5db;padding:6pt;}");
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
        if (!string.IsNullOrWhiteSpace(m.AnnexureUrl))
            sb.Append("<p><b>Expiry Policy:</b> <a href='").Append(H(m.AnnexureUrl)).Append("'>").Append(H(ExpiryName(m))).Append("</a></p>");

        // Uploaded Excel file — above Description & Premium, as on the page
        if (HasFile(m))
        {
            sb.Append("<h2>Attached Excel File</h2><p><b>File:</b> <a href='").Append(H(m.DescriptionFileUrl)).Append("'>").Append(H(FileName(m))).Append("</a></p>");
            if (Has(m.DescriptionFileNote)) sb.Append("<p class='s'>").Append(H(m.DescriptionFileNote)).Append("</p>");
        }

        // Description & Premium — only when rows exist
        if (m.RiskRows.Count > 0)
        {
            sb.Append("<h2>").Append(sec.Next()).Append(". Description &amp; Premium</h2>");
            sb.Append("<table><thead><tr><th style='width:40pt'>Sr. No.</th><th>Description</th><th>Details</th><th>Value / Sum Insured</th><th>Risk Code</th><th>Rate (%)</th><th>Premium</th></tr></thead><tbody>");
            foreach (var r in m.RiskRows)
                sb.Append("<tr><td class='c'>").Append(H(r.SrNo)).Append("</td><td>").Append(H(r.Description)).Append("</td><td>").Append(HM(r.Details))
                  .Append("</td><td class='r'>").Append(Amt(r.SumInsured)).Append("</td><td>").Append(H(r.RiskCode)).Append("</td><td class='r'>").Append(Num(r.Rate))
                  .Append("</td><td class='r'>").Append(Amt(r.Premium)).Append("</td></tr>");
            sb.Append("<tr class='t'><td colspan='3'>Total</td><td class='r'>").Append(Amt(m.RiskTotalValue)).Append("</td><td></td><td></td><td class='r'>")
              .Append(Amt(m.RiskTotalPremium)).Append("</td></tr></tbody></table>");
        }

        // Add-ons — only when selected
        if (m.Addons.Count > 0)
        {
            sb.Append("<h2>").Append(sec.Next()).Append(". Add-On Covers</h2>");
            sb.Append("<table><thead><tr><th style='width:36pt'>Sr.</th><th>Add-On Cover</th><th>Sum Insured</th><th>Rate (%)</th><th>Premium</th></tr></thead><tbody>");
            int i = 1;
            foreach (var a in m.Addons)
                sb.Append("<tr><td class='c'>").Append(i++).Append("</td><td>").Append(H(a.Name)).Append("</td><td class='r'>").Append(Amt(a.SumInsured))
                  .Append("</td><td class='r'>").Append(Num(a.Rate)).Append("</td><td class='r'>").Append(Amt(a.Premium)).Append("</td></tr>");
            sb.Append("<tr class='t'><td colspan='4'>Total</td><td class='r'>").Append(Amt(m.AddonTotalPremium)).Append("</td></tr></tbody></table>");
        }

        // Premium
        sb.Append("<h2>").Append(sec.Next()).Append(". Premium Breakdown</h2><table style='width:60%'><tbody>");
        foreach (var (label, hint, amount, bold) in PremiumRows(m))
            sb.Append(bold ? "<tr class='t'>" : "<tr>").Append("<td>").Append(H(label)).Append(hint == "" ? "" : " <span class='s'>" + H(hint) + "</span>")
              .Append("</td><td class='r' style='width:160pt'>Rs. ").Append(Amt(amount)).Append("</td></tr>");
        sb.Append("</tbody></table>");

        // Excess / Coverage / Other terms — each only when entered
        foreach (var (title, text) in new[] { ("Excess", m.Excess), ("Coverage", m.Coverage), ("All Other Terms / Conditions / Exclusions", m.OtherTerms) })
            if (Has(text))
                sb.Append("<h2>").Append(sec.Next()).Append(". ").Append(H(title)).Append("</h2><p class='block'>").Append(HM(text.Trim())).Append("</p>");

        // Claim experience — only when claims were added
        var blocks = ClaimBlocks(m);
        if (blocks.Count > 0)
        {
            sb.Append("<h2>").Append(sec.Next()).Append(". MBD Claim Experience</h2>");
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

    public byte[] BuildPdf(MbdGenerateSlipDTO m)
    {
        ArgumentNullException.ThrowIfNull(m);
        using var ms = new MemoryStream();
        using (var doc = new Document(PageSize.A4.Rotate(), 28f, 28f, 32f, 32f))
        {
            PdfWriter.GetInstance(doc, ms);
            doc.Open();

            var titleTable = new PdfPTable(1) { WidthPercentage = 100 };
            var title = SlipTitle(m) +(string.IsNullOrWhiteSpace(m.EntityName) ? "" : "\n" + m.EntityName);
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
            if (!string.IsNullOrWhiteSpace(m.AnnexureUrl))
            {
                var para = new Paragraph { SpacingAfter = 4 };
                para.Add(new Chunk("Expiry Policy: ", PdfFont(9, Font.BOLD)));
                para.Add(new Anchor(ExpiryName(m), PdfFont(9, Font.UNDERLINE, new BaseColor(29, 78, 216))) { Reference = m.AnnexureUrl });
                doc.Add(para);
            }

            // Uploaded Excel file — above Description & Premium, as on the page
            if (HasFile(m))
            {
                Heading(doc, "Attached Excel File");
                var link = new Paragraph { SpacingAfter = 4 };
                link.Add(new Chunk("File: ", PdfFont(9, Font.BOLD)));
                link.Add(new Anchor(FileName(m), PdfFont(9, Font.UNDERLINE, new BaseColor(29, 78, 216))) { Reference = m.DescriptionFileUrl });
                doc.Add(link);
                if (Has(m.DescriptionFileNote)) Note(doc, m.DescriptionFileNote);
            }

            // Description & Premium — only when rows exist
            if (m.RiskRows.Count > 0)
            {
                Heading(doc, sec.Next() + ". Description & Premium");
                var rt = Table(new[] { 6f, 22f, 26f, 13f, 9f, 9f, 15f },
                    "Sr. No.", "Description", "Details", "Value / Sum Insured", "Risk Code", "Rate (%)", "Premium");
                foreach (var r in m.RiskRows)
                {
                    Cell(rt, r.SrNo, align: Element.ALIGN_CENTER); Cell(rt, r.Description); Cell(rt, r.Details);
                    Cell(rt, Amt(r.SumInsured), align: Element.ALIGN_RIGHT); Cell(rt, r.RiskCode);
                    Cell(rt, Num(r.Rate), align: Element.ALIGN_RIGHT); Cell(rt, Amt(r.Premium), align: Element.ALIGN_RIGHT);
                }
                rt.AddCell(new PdfPCell(new Phrase("Total", PdfFont(8, Font.BOLD))) { Colspan = 3, BackgroundColor = PdfLight, Padding = 4 });
                Cell(rt, Amt(m.RiskTotalValue), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                Cell(rt, "", fill: PdfLight); Cell(rt, "", fill: PdfLight);
                Cell(rt, Amt(m.RiskTotalPremium), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                doc.Add(rt);
            }

            // Add-ons — only when selected
            if (m.Addons.Count > 0)
            {
                Heading(doc, sec.Next() + ". Add-On Covers");
                var at = Table(new[] { 6f, 46f, 18f, 12f, 18f }, "Sr.", "Add-On Cover", "Sum Insured", "Rate (%)", "Premium");
                int i = 1;
                foreach (var a in m.Addons)
                {
                    Cell(at, (i++).ToString(), align: Element.ALIGN_CENTER); Cell(at, a.Name);
                    Cell(at, Amt(a.SumInsured), align: Element.ALIGN_RIGHT); Cell(at, Num(a.Rate), align: Element.ALIGN_RIGHT);
                    Cell(at, Amt(a.Premium), align: Element.ALIGN_RIGHT);
                }
                at.AddCell(new PdfPCell(new Phrase("Total", PdfFont(8, Font.BOLD))) { Colspan = 4, BackgroundColor = PdfLight, Padding = 4 });
                Cell(at, Amt(m.AddonTotalPremium), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                doc.Add(at);
            }

            // Premium
            Heading(doc, sec.Next() + ". Premium Breakdown");
            var pt = new PdfPTable(new[] { 70f, 30f }) { WidthPercentage = 60, HorizontalAlignment = Element.ALIGN_LEFT };
            foreach (var (label, hint, amount, bold) in PremiumRows(m))
            {
                var fill = label == "Net Payable" ? PdfTitleFill : (bold ? PdfLight : null);
                Cell(pt, label + (hint == "" ? "" : "  " + hint), bold: bold, fill: fill);
                Cell(pt, "Rs. " + Amt(amount), bold: bold, align: Element.ALIGN_RIGHT, fill: fill);
            }
            doc.Add(pt);

            // Excess / Coverage / Other terms — each only when entered
            foreach (var (heading, text) in new[] { ("Excess", m.Excess), ("Coverage", m.Coverage), ("All Other Terms / Conditions / Exclusions", m.OtherTerms) })
                if (Has(text)) { Heading(doc, sec.Next() + ". " + heading); Block(doc, text); }

            // Claim experience — only when claims were added
            var blocks = ClaimBlocks(m);
            if (blocks.Count > 0)
            {
                Heading(doc, sec.Next() + ". MBD Claim Experience");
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

    private static void Block(Document doc, string text)
    {
        var t = new PdfPTable(1) { WidthPercentage = 100, SpacingAfter = 4 };
        t.AddCell(new PdfPCell(new Phrase(OrDash(text), PdfFont(9))) { Padding = 6 });
        doc.Add(t);
    }
}
