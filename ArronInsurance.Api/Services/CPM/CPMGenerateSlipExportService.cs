using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using ArronInsurance.Api.DTOs.CPM;
using iTextSharp.text;
using iTextSharp.text.pdf;
using OfficeOpenXml;
using OfficeOpenXml.Style;

namespace ArronInsurance.Api.Services.CPM;

/// <summary>Excel / Word / PDF builders for CPM Generate Slip (mirrors EngineeringAboveGenerateSlipExportService).</summary>
public interface ICPMGenerateSlipExportService
{
    byte[] BuildExcel(CPMGenerateSlipDTO model);
    byte[] BuildWord(CPMGenerateSlipDTO model);
    byte[] BuildPdf(CPMGenerateSlipDTO model);
}

/// <summary>
/// Section order (same as cpm-generate-slip.html):
///   1 Quotation Details · 2 Add-On Covers · 3 Annexure · 4 Premium Breakdown ·
///   5 Clauses · 6 Deductible/Excess · 7 Claim Experience · 8 Notes
/// Excel : 3 tabs — "RFQ-CPM", "Annexure A", "Claim Experience" (EPPlus).
/// Word  : Word-compatible HTML (.doc), same approach as Engineering.
/// PDF   : iTextSharp, landscape A4.
/// Read-only: formats the already-loaded slip DTO, never changes data.
/// </summary>
public sealed class CPMGenerateSlipExportService : ICPMGenerateSlipExportService
{
    private static readonly CultureInfo India = new("hi-IN");
    private const string Title = "REQUEST FOR QUOTE FOR RENEWAL OF CPM POLICY";
    private const string ExcessNote = "Contractors Plant & Machinery — for all machinery under Group I, II, III, IV, including cranes above 10 tonne capacity under Group III.";
    private const string MoneyFormat = "#,##,##0.00";

    private static readonly System.Drawing.Color XlTitleFill = System.Drawing.Color.FromArgb(201, 216, 240);
    private static readonly System.Drawing.Color XlHeadFill = System.Drawing.Color.FromArgb(7, 57, 184);
    private static readonly System.Drawing.Color XlTotalFill = System.Drawing.Color.FromArgb(234, 241, 255);
    private static readonly System.Drawing.Color XlBlueText = System.Drawing.Color.FromArgb(7, 57, 184);

    // ══════════════════════════════════════════════════════════════════════
    //  Shared content
    // ══════════════════════════════════════════════════════════════════════
    private static string HeadingTitle(CPMGenerateSlipDTO m) =>
        "CPM — Generate Slip" + (string.IsNullOrWhiteSpace(m.EntityName) ? "" : $" ({m.EntityName.Trim()})");

    /// <summary>Quotation details: Quote Number … Insurance Company, numbered 1..n.</summary>
    private static List<(string Sr, string Label, string Value)> RfqRows(CPMGenerateSlipDTO m)
    {
        var additional = m.AdditionalInsured.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        var rows = new (string Label, string Value)[]
        {
            ("Quote Number", m.QuoteNumber),
            ("Name of Insured", m.InsuredName),
            ("Address", m.Address),
            ("Additional Insured", string.Join("\n", additional)),
            ("Occupancy", m.Occupancy),
            ("Type of Policy", m.PolicyType),
            ("Policy Period", m.PolicyPeriod),
            ("Coverage", m.Coverage),
            ("Sum Insured particulars", m.SumInsuredParticulars),
            ("Insurance Company", m.InsuranceCompanyName)
        };
        // Only particulars that have a value are exported (same as the slip page).
        return rows.Where(r => !string.IsNullOrWhiteSpace(r.Value))
                   .Select((r, i) => ((i + 1).ToString(), r.Label, r.Value ?? "")).ToList();
    }

    // Optional sections are exported only when they have data; section numbers close up (1, 2, 3 …).
    private static List<string> ClauseNames(CPMGenerateSlipDTO m) =>
        m.Clauses.Select(c => c.Name).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();

    private sealed class SectionNo
    {
        private int _n;
        public string Next() => (++_n).ToString();
    }

    private static List<(string Label, string Hint, decimal Amount, bool Bold)> PremiumRows(CPMGenerateSlipDTO m)
    {
        var p = m.Premium;
        var rows = new List<(string, string, decimal, bool)>
        {
            ("Total Sum Insured", "", p.TotalSumInsured, false),
            ("Basic Premium", Rate(p.RiskRate, "‰"), p.RiskPremium, false)
        };
        if (p.AddonPremium != 0) rows.Add(("Add-on Premium", "", p.AddonPremium, false));
        if (p.DiscountAmount != 0 || p.DiscountPercent != 0)
        {
            rows.Add(("Less: Discount", Rate(p.DiscountPercent, "%"), p.DiscountAmount, false));
            rows.Add(("Premium after Discount", "", p.AfterDiscountPremium, true));
        }
        if (p.EarthquakeIncluded) rows.Add(("Add: Earthquake", Rate(p.EarthquakeRate, "‰"), p.EarthquakePremium, false));
        if (p.StfiIncluded) rows.Add(("Add: STFI", Rate(p.StfiRate, "‰"), p.StfiPremium, false));
        rows.Add(("Total Premium", "", p.TotalPremium, true));
        if (p.FloaterIncluded || p.FloaterPremium != 0) rows.Add(("Add: Floater", Rate(p.FloaterPercent, "%"), p.FloaterPremium, false));
        rows.Add(("Net Premium (before GST)", "", p.NetPremium, true));
        rows.Add(("Add: GST", Rate(p.GstRate, "%"), p.GstAmount, false));
        if (p.ShortPeriod && p.ShortPeriodPremium != 0) rows.Add(("Short Period Premium", "", p.ShortPeriodPremium, false));
        rows.Add(("Total Payable Premium", "", p.PayablePremium, true));
        return rows;
    }

    /// <summary>Company blocks plus "TOTAL (CONSOLIDATED)" when there is more than one company.</summary>
    private static List<CPMGenerateSlipClaimGroupDTO> ClaimBlocks(CPMGenerateSlipDTO m)
    {
        var list = new List<CPMGenerateSlipClaimGroupDTO>(m.ClaimGroups);
        if (list.Count > 0 && m.ClaimConsolidated is { } c) list.Add(c);
        return list;
    }

    private static string Rate(decimal value, string unit) => value == 0 ? "" : $"@ {value.ToString("0.####", CultureInfo.InvariantCulture)}{unit}";
    private static string Money(decimal value) => value.ToString("N2", India);
    private static string Num(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    private static string Pct(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture) + "%";
    private static string ExpiryName(CPMGenerateSlipDTO m) =>
        string.IsNullOrWhiteSpace(m.AnnexureFileName) ? "Download expiry policy" : m.AnnexureFileName.Trim();
    private static string ExcessText(string s) => string.IsNullOrWhiteSpace(s) ? "-" : s.Trim();

    // ══════════════════════════════════════════════════════════════════════
    //  EXCEL — 3 tabs
    // ══════════════════════════════════════════════════════════════════════
    public byte[] BuildExcel(CPMGenerateSlipDTO model)
    {
        ArgumentNullException.ThrowIfNull(model);
        // Same license call as the Engineering export (EPPlus 8 requires one per process).
        ExcelPackage.License.SetNonCommercialPersonal("Deepak Dubey");

        using var package = new ExcelPackage();
        BuildRfqSheet(package, model);
        // Extra tabs only when they have data.
        if (model.RiskRows.Count > 0) BuildAnnexureSheet(package, model);
        if (ClaimBlocks(model).Count > 0) BuildClaimSheet(package, model);
        return package.GetAsByteArray();
    }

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

    private static void XlFill(ExcelRange r, System.Drawing.Color color, bool bold = true)
    {
        r.Style.Font.Bold = bold;
        r.Style.Fill.PatternType = ExcelFillStyle.Solid;
        r.Style.Fill.BackgroundColor.SetColor(color);
        XlBorder(r);
    }

    // RFQ sheet uses 4 columns: Sr | Particulars | Description (C:D merged) — excess uses B, C, D.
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
        if (value is string s && s.Contains('\n')) ws.Row(row).Height = 14 * (s.Count(ch => ch == '\n') + 1);
    }

    private static void BuildRfqSheet(ExcelPackage p, CPMGenerateSlipDTO m)
    {
        var ws = NewSheet(p, "RFQ-CPM", 7, 42, 45, 45);
        int row = 1;
        XlTitle(ws, row, 4, Title + "\n" + HeadingTitle(m));
        row += 2;

        var sec = new SectionNo();
        int i;

        // Quotation details
        XlSection(ws, row++, sec.Next(), "Quotation Details");
        XlHeader(ws, row, 1, "Sr.", "Particulars", "Description", "");
        ws.Cells[row, 3, row, 4].Merge = true; row++;
        foreach (var (sr, label, value) in RfqRows(m)) XlRow(ws, row++, sr, label, value);
        if (!string.IsNullOrWhiteSpace(m.AnnexureUrl))
        {
            XlRow(ws, row, "", "Expiry Policy", ExpiryName(m));
            ws.Cells[row, 3].Hyperlink = new Uri(m.AnnexureUrl);
            ws.Cells[row, 3].Style.Font.UnderLine = true;
            ws.Cells[row, 3].Style.Font.Color.SetColor(System.Drawing.Color.FromArgb(29, 78, 216));
            row++;
        }
        row++;

        // Add-On Covers — only when selected
        if (m.Addons.Count > 0)
        {
            XlSection(ws, row++, sec.Next(), "Add-On Covers", "Value");
            i = 1;
            foreach (var a in m.Addons)
            {
                XlRow(ws, row, (i++).ToString(), a.Name, a.Value, false);
                ws.Cells[row, 3].Style.Numberformat.Format = MoneyFormat;
                ws.Cells[row, 3].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
                row++;
            }
            row++;
        }

        // Annexure (detail on its own tab) — only when there are machinery rows
        if (m.RiskRows.Count > 0)
        {
            XlSection(ws, row++, sec.Next(), "Annexure — Sum Insured Particulars");
            XlRow(ws, row++, "", "Total Sum Insured", m.AnnexureTotalSI);
            ws.Cells[row - 1, 3].Style.Numberformat.Format = MoneyFormat;
            ws.Cells[row - 1, 3].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
            XlRow(ws, row++, "", "Details", "Refer 'Annexure A' sheet");
            row++;
        }

        // Premium breakdown
        XlSection(ws, row++, sec.Next(), "Premium Breakdown", "Amount (Rs.)");
        foreach (var (label, hint, amount, bold) in PremiumRows(m))
        {
            XlRow(ws, row, "", label + (hint == "" ? "" : "  " + hint), amount, bold);
            ws.Cells[row, 3].Style.Numberformat.Format = MoneyFormat;
            ws.Cells[row, 3].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
            ws.Cells[row, 3].Style.Font.Bold = bold;
            if (label == "Total Payable Premium") XlFill(ws.Cells[row, 1, row, 4], XlTotalFill);
            row++;
        }

        // Clauses — only when selected
        var clauses = ClauseNames(m);
        if (clauses.Count > 0)
        {
            row++;
            XlSection(ws, row++, sec.Next(), "Clauses");
            i = 1;
            foreach (var name in clauses)
            {
                ws.Cells[row, 1].Value = i++;
                ws.Cells[row, 2, row, 4].Merge = true;
                ws.Cells[row, 2].Value = name;
                ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                var r = ws.Cells[row, 1, row, 4]; r.Style.WrapText = true; XlBorder(r);
                row++;
            }
        }

        // Deductible — Excess — only when added
        if (m.Excess.Count > 0)
        {
            row++;
            XlSection(ws, row++, sec.Next(), "Deductible — Excess");
            ws.Cells[row, 1, row, 4].Merge = true;
            ws.Cells[row, 1].Value = ExcessNote;
            ws.Cells[row, 1].Style.WrapText = true;
            ws.Row(row).Height = 28;
            row++;
            XlHeader(ws, row++, 1, "Sr.", "Value of equipments", "For claims arising out of AOG perils", "For claims arising out of perils other than AOG");
            i = 1;
            foreach (var e in m.Excess)
            {
                ws.Cells[row, 1].Value = i++;
                ws.Cells[row, 2].Value = e.ValueOfEquipments;
                ws.Cells[row, 3].Value = ExcessText(e.AogPerils);
                ws.Cells[row, 4].Value = ExcessText(e.OtherThanAog);
                ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                var r = ws.Cells[row, 1, row, 4]; r.Style.WrapText = true; r.Style.VerticalAlignment = ExcelVerticalAlignment.Top; XlBorder(r);
                row++;
            }
        }

        // Claim experience (detail on its own tab) — only when claims were added
        if (ClaimBlocks(m).Count > 0)
        {
            row++;
            XlSection(ws, row++, sec.Next(), "CPM Claim Experience");
            XlRow(ws, row++, "", "Details", "Refer 'Claim Experience' sheet");
        }

        // Notes
        if (!string.IsNullOrWhiteSpace(m.Notes))
        {
            row++;
            XlSection(ws, row++, sec.Next(), "Notes");
            XlRow(ws, row++, "", "", m.Notes, false);
        }
    }

    private static void BuildAnnexureSheet(ExcelPackage p, CPMGenerateSlipDTO m)
    {
        var ws = NewSheet(p, "Annexure A", 8, 18, 34, 12, 8, 50, 8, 8, 18, 10, 16);
        XlTitle(ws, 1, 11, "Insured: " + m.InsuredName);
        int row = 3;
        XlHeader(ws, row++, 1, "Sr. No.", "Location", "Description of Item Covered", "Risk Code", "Group",
            "Make, Model, Sr.", "Year", "Qty.", "Sum Insured (Rs.)", "Rate", "Premium (Rs.)");
        int first = row;
        foreach (var r in m.RiskRows)
        {
            ws.Cells[row, 1].Value = r.SrNo;
            ws.Cells[row, 2].Value = r.Location;
            ws.Cells[row, 3].Value = r.RiskDescription;
            ws.Cells[row, 4].Value = r.RiskCode;
            ws.Cells[row, 5].Value = r.RiskGroup;
            ws.Cells[row, 6].Value = r.MachineDescription;
            ws.Cells[row, 7].Value = r.Year;
            ws.Cells[row, 8].Value = r.Quantity;
            ws.Cells[row, 9].Value = r.SumInsured;
            ws.Cells[row, 10].Value = r.Rate;
            ws.Cells[row, 11].Value = r.Premium;
            var range = ws.Cells[row, 1, row, 11];
            range.Style.WrapText = true;
            range.Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            XlBorder(range);
            row++;
        }
        ws.Cells[row, 1].Value = "TOTAL";
        ws.Cells[row, 1, row, 7].Merge = true;
        if (row > first)
        {
            ws.Cells[row, 8].Formula = $"SUM(H{first}:H{row - 1})";
            ws.Cells[row, 9].Formula = $"SUM(I{first}:I{row - 1})";
            ws.Cells[row, 11].Formula = $"SUM(K{first}:K{row - 1})";
        }
        XlFill(ws.Cells[row, 1, row, 11], XlTotalFill);
        ws.Cells[first, 9, row, 9].Style.Numberformat.Format = MoneyFormat;
        ws.Cells[first, 11, row, 11].Style.Numberformat.Format = MoneyFormat;
        ws.View.FreezePanes(4, 1);
    }

    /// <summary>One block per company (title, header, years, TOTAL), stacked down the sheet.</summary>
    private static void BuildClaimSheet(ExcelPackage p, CPMGenerateSlipDTO m)
    {
        var ws = NewSheet(p, "Claim Experience", 16, 20, 20, 16);
        int row = 1;
        var blocks = ClaimBlocks(m);
        if (blocks.Count == 0) { ws.Cells[1, 1].Value = "No claim experience recorded."; return; }

        foreach (var g in blocks)
        {
            // Company title
            var title = ws.Cells[row, 1, row, 4];
            title.Merge = true;
            title.Value = g.CompanyName;
            title.Style.Font.Bold = true;
            title.Style.Font.Color.SetColor(XlBlueText);
            XlBorder(title);
            row++;

            // Header
            ws.Cells[row, 1].Value = "Year";
            ws.Cells[row, 2].Value = "Premium bef. GST";
            ws.Cells[row, 3].Value = "Incurred Claims";
            ws.Cells[row, 4].Value = "Claims Ratio";
            var head = ws.Cells[row, 1, row, 4];
            head.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            XlFill(head, XlTitleFill);
            row++;

            int first = row;
            foreach (var r in g.Rows)
            {
                ws.Cells[row, 1].Value = r.Year;
                ws.Cells[row, 2].Value = r.Premium;
                ws.Cells[row, 3].Value = r.IncurredClaims;
                ws.Cells[row, 4].Formula = $"IF(B{row}=0,0,C{row}/B{row})";
                ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                XlBorder(ws.Cells[row, 1, row, 4]);
                row++;
            }

            // TOTAL
            ws.Cells[row, 1].Value = "TOTAL";
            ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            if (row > first)
            {
                ws.Cells[row, 2].Formula = $"SUM(B{first}:B{row - 1})";
                ws.Cells[row, 3].Formula = $"SUM(C{first}:C{row - 1})";
            }
            ws.Cells[row, 4].Formula = $"IF(B{row}=0,0,C{row}/B{row})";
            XlFill(ws.Cells[row, 1, row, 4], XlTitleFill);

            ws.Cells[first, 2, row, 3].Style.Numberformat.Format = "#,##0.000";
            ws.Cells[first, 4, row, 4].Style.Numberformat.Format = "0.00%";
            ws.Cells[first, 2, row, 4].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
            row += 2; // blank row between companies
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  WORD (HTML saved as .doc)
    // ══════════════════════════════════════════════════════════════════════
    public byte[] BuildWord(CPMGenerateSlipDTO m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var sb = new StringBuilder(32 * 1024);
        sb.Append("<!DOCTYPE html><html xmlns:o='urn:schemas-microsoft-com:office:office' xmlns:w='urn:schemas-microsoft-com:office:word' xmlns='http://www.w3.org/TR/REC-html40'><head>");
        sb.Append("<meta http-equiv='Content-Type' content='text/html; charset=utf-8'/><meta name='ProgId' content='Word.Document'/><style>");
        sb.Append("@page Section1 { size:11.69in 8.27in; margin:0.45in; mso-page-orientation:landscape; } div.Section1 { page:Section1; }");
        sb.Append("body{font-family:Arial,Helvetica,sans-serif;color:#111827;font-size:10pt;}");
        sb.Append("h1{color:#0739b8;font-size:15pt;background:#C9D8F0;padding:8pt 12pt;border:1pt solid #A0B8D8;}");
        sb.Append("h2{color:#0739b8;font-size:12pt;border-bottom:2pt solid #0739b8;padding-bottom:3pt;margin-top:16pt;}");
        sb.Append("h3{color:#0739b8;font-size:10pt;margin:10pt 0 4pt;text-transform:uppercase;}");
        sb.Append("table{width:100%;border-collapse:collapse;font-size:9pt;margin-bottom:8pt;}");
        sb.Append("th{background:#0739b8;color:#fff;border:1pt solid #000;padding:4pt;text-align:left;}");
        sb.Append("td{border:1pt solid #000;padding:4pt;vertical-align:top;}");
        sb.Append("td.c{text-align:center;width:36pt;}td.r{text-align:right;white-space:nowrap;}td.l{font-weight:bold;width:200pt;}");
        sb.Append("tr.t td{font-weight:bold;background:#EAF1FF;} table.claim{width:60%;} table.claim th{background:#C9D8F0;color:#0739b8;text-align:center;}");
        sb.Append(".page-break{page-break-before:always;} .s{color:#6b7280;font-size:8.5pt;}");
        sb.Append("</style></head><body><div class='Section1'>");

        sb.Append("<h1>").Append(Title).Append("<br/><span style='font-size:10pt;font-weight:normal'>").Append(H(HeadingTitle(m))).Append("</span></h1>");

        var sec = new SectionNo();

        // Quotation details
        sb.Append("<h2>").Append(sec.Next()).Append(". Quotation Details</h2>");
        sb.Append("<table><thead><tr><th style='width:36pt'>Sr.</th><th>Particulars</th><th>Description</th></tr></thead><tbody>");
        foreach (var (sr, label, value) in RfqRows(m))
            sb.Append("<tr><td class='c'>").Append(H(sr)).Append("</td><td class='l'>").Append(H(label)).Append("</td><td>").Append(HM(value)).Append("</td></tr>");
        sb.Append("</tbody></table>");
        if (!string.IsNullOrWhiteSpace(m.AnnexureUrl))
            sb.Append("<p><b>Expiry Policy:</b> <a href='").Append(H(m.AnnexureUrl)).Append("'>").Append(H(ExpiryName(m))).Append("</a></p>");

        // Add-ons — only when selected
        if (m.Addons.Count > 0)
        {
            sb.Append("<h2>").Append(sec.Next()).Append(". Add-On Covers</h2>");
            sb.Append("<table><thead><tr><th style='width:36pt'>Sr.</th><th>Add-On Cover</th><th style='width:140pt'>Value</th></tr></thead><tbody>");
            int i = 1;
            foreach (var a in m.Addons)
                sb.Append("<tr><td class='c'>").Append(i++).Append("</td><td>").Append(H(a.Name)).Append("</td><td class='r'>").Append(Money(a.Value)).Append("</td></tr>");
            sb.Append("</tbody></table>");
        }

        // Annexure — only when machinery rows exist
        if (m.RiskRows.Count > 0)
        {
            sb.Append("<h2>").Append(sec.Next()).Append(". Annexure — Sum Insured Particulars</h2>");
            sb.Append("<table><thead><tr><th>Sr. No.</th><th>Location</th><th>Description of Item Covered</th><th>Risk Code</th><th>Group</th><th>Make, Model, Sr.</th><th>Year</th><th>Qty.</th><th>Sum Insured (Rs.)</th><th>Rate</th><th>Premium (Rs.)</th></tr></thead><tbody>");
            foreach (var r in m.RiskRows)
                sb.Append("<tr><td class='c'>").Append(r.SrNo).Append("</td><td>").Append(H(r.Location)).Append("</td><td>").Append(H(r.RiskDescription))
                  .Append("</td><td>").Append(H(r.RiskCode)).Append("</td><td>").Append(H(r.RiskGroup)).Append("</td><td>").Append(HM(r.MachineDescription))
                  .Append("</td><td>").Append(H(r.Year)).Append("</td><td class='r'>").Append(Num(r.Quantity)).Append("</td><td class='r'>").Append(Money(r.SumInsured))
                  .Append("</td><td class='r'>").Append(Num(r.Rate)).Append("</td><td class='r'>").Append(Money(r.Premium)).Append("</td></tr>");
            sb.Append("<tr class='t'><td colspan='7'>TOTAL</td><td class='r'>").Append(Num(m.AnnexureTotalQuantity)).Append("</td><td class='r'>").Append(Money(m.AnnexureTotalSI))
              .Append("</td><td></td><td class='r'>").Append(Money(m.AnnexureTotalPremium)).Append("</td></tr></tbody></table>");
        }

        // Premium
        sb.Append("<h2>").Append(sec.Next()).Append(". Premium Breakdown</h2><table><tbody>");
        foreach (var (label, hint, amount, bold) in PremiumRows(m))
            sb.Append(bold ? "<tr class='t'>" : "<tr>").Append("<td>").Append(H(label)).Append(hint == "" ? "" : " <span class='s'>" + H(hint) + "</span>")
              .Append("</td><td class='r' style='width:160pt'>Rs. ").Append(Money(amount)).Append("</td></tr>");
        sb.Append("</tbody></table>");

        // Clauses — only when selected
        var clauses = ClauseNames(m);
        if (clauses.Count > 0)
        {
            sb.Append("<h2>").Append(sec.Next()).Append(". Clauses</h2>");
            WordList(sb, clauses, "");
        }

        // Excess — only when added
        if (m.Excess.Count > 0)
        {
            sb.Append("<h2>").Append(sec.Next()).Append(". Deductible — Excess</h2><p>").Append(H(ExcessNote)).Append("</p>");
            sb.Append("<table><thead><tr><th style='width:36pt'>Sr.</th><th>Value of equipments</th><th>For claims arising out of AOG perils</th><th>For claims arising out of perils other than AOG</th></tr></thead><tbody>");
            int i = 1;
            foreach (var e in m.Excess)
                sb.Append("<tr><td class='c'>").Append(i++).Append("</td><td>").Append(H(e.ValueOfEquipments)).Append("</td><td>").Append(H(ExcessText(e.AogPerils)))
                  .Append("</td><td>").Append(H(ExcessText(e.OtherThanAog))).Append("</td></tr>");
            sb.Append("</tbody></table>");
        }

        // 7. Claim experience — one table per company
        var blocks = ClaimBlocks(m);
        if (blocks.Count > 0)
        {
            sb.Append("<h2>").Append(sec.Next()).Append(". CPM Claim Experience</h2>");
            foreach (var g in blocks)
            {
                sb.Append("<h3>").Append(H(g.CompanyName)).Append("</h3><table class='claim'><thead><tr><th>Year</th><th>Premium bef. GST</th><th>Incurred Claims</th><th>Claims Ratio</th></tr></thead><tbody>");
                foreach (var r in g.Rows)
                    sb.Append("<tr><td class='c' style='width:auto'>").Append(H(r.Year)).Append("</td><td class='r'>").Append(Money(r.Premium))
                      .Append("</td><td class='r'>").Append(Money(r.IncurredClaims)).Append("</td><td class='r'>").Append(Pct(r.ClaimRatio)).Append("</td></tr>");
                sb.Append("<tr class='t'><td class='c' style='width:auto'>TOTAL</td><td class='r'>").Append(Money(g.TotalPremium)).Append("</td><td class='r'>")
                  .Append(Money(g.TotalIncurred)).Append("</td><td class='r'>").Append(Pct(g.TotalRatio)).Append("</td></tr></tbody></table>");
            }
        }

        // 8. Notes
        if (!string.IsNullOrWhiteSpace(m.Notes))
            sb.Append("<h2>").Append(sec.Next()).Append(". Notes</h2><p>").Append(HM(m.Notes)).Append("</p>");

        sb.Append("</div></body></html>");
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    private static void WordList(StringBuilder sb, IEnumerable<string> items, string emptyText)
    {
        var list = items.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        if (list.Count == 0) { sb.Append("<p class='s'>").Append(H(emptyText)).Append("</p>"); return; }
        sb.Append("<table><tbody>");
        int i = 1;
        foreach (var s in list) sb.Append("<tr><td class='c'>").Append(i++).Append("</td><td>").Append(HM(s)).Append("</td></tr>");
        sb.Append("</tbody></table>");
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

    public byte[] BuildPdf(CPMGenerateSlipDTO m)
    {
        ArgumentNullException.ThrowIfNull(m);
        using var ms = new MemoryStream();
        using (var doc = new Document(PageSize.A4.Rotate(), 28f, 28f, 32f, 32f))
        {
            PdfWriter.GetInstance(doc, ms);
            doc.Open();

            var titleTable = new PdfPTable(1) { WidthPercentage = 100 };
            titleTable.AddCell(new PdfPCell(new Phrase(Title + "\n" + HeadingTitle(m).Replace("—", "-"), PdfFont(13, Font.BOLD, PdfBlue)))
            { BackgroundColor = PdfTitleFill, Padding = 8, HorizontalAlignment = Element.ALIGN_CENTER });
            doc.Add(titleTable);

            var sec = new SectionNo();

            // Quotation details
            Heading(doc, sec.Next() + ". Quotation Details");
            var rfq = Table(new[] { 6f, 30f, 64f }, "Sr.", "Particulars", "Description");
            foreach (var (sr, label, value) in RfqRows(m))
            {
                Cell(rfq, sr, align: Element.ALIGN_CENTER);
                Cell(rfq, label, bold: true);
                Cell(rfq, value);
            }
            doc.Add(rfq);
            if (!string.IsNullOrWhiteSpace(m.AnnexureUrl))
            {
                var link = new Anchor(ExpiryName(m), PdfFont(9, Font.UNDERLINE, new BaseColor(29, 78, 216))) { Reference = m.AnnexureUrl };
                var para = new Paragraph { SpacingAfter = 4 };
                para.Add(new Chunk("Expiry Policy: ", PdfFont(9, Font.BOLD)));
                para.Add(link);
                doc.Add(para);
            }

            // Add-ons — only when selected
            if (m.Addons.Count > 0)
            {
                Heading(doc, sec.Next() + ". Add-On Covers");
                var t = Table(new[] { 6f, 64f, 30f }, "Sr.", "Add-On Cover", "Value");
                int i = 1;
                foreach (var a in m.Addons) { Cell(t, (i++).ToString(), align: Element.ALIGN_CENTER); Cell(t, a.Name); Cell(t, Money(a.Value), align: Element.ALIGN_RIGHT); }
                doc.Add(t);
            }

            // Annexure — only when machinery rows exist
            if (m.RiskRows.Count > 0)
            {
                Heading(doc, sec.Next() + ". Annexure - Sum Insured Particulars");
                var an = Table(new[] { 5f, 9f, 14f, 6f, 5f, 22f, 5f, 5f, 11f, 6f, 10f },
                    "Sr.", "Location", "Description of Item Covered", "Risk Code", "Group", "Make, Model, Sr.", "Year", "Qty.", "Sum Insured (Rs.)", "Rate", "Premium (Rs.)");
                foreach (var r in m.RiskRows)
                {
                    Cell(an, r.SrNo.ToString(), align: Element.ALIGN_CENTER); Cell(an, r.Location); Cell(an, r.RiskDescription);
                    Cell(an, r.RiskCode); Cell(an, r.RiskGroup); Cell(an, r.MachineDescription); Cell(an, r.Year);
                    Cell(an, Num(r.Quantity), align: Element.ALIGN_RIGHT); Cell(an, Money(r.SumInsured), align: Element.ALIGN_RIGHT);
                    Cell(an, Num(r.Rate), align: Element.ALIGN_RIGHT); Cell(an, Money(r.Premium), align: Element.ALIGN_RIGHT);
                }
                an.AddCell(new PdfPCell(new Phrase("TOTAL", PdfFont(8, Font.BOLD))) { Colspan = 7, BackgroundColor = PdfLight, Padding = 4 });
                Cell(an, Num(m.AnnexureTotalQuantity), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                Cell(an, Money(m.AnnexureTotalSI), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                Cell(an, "", fill: PdfLight);
                Cell(an, Money(m.AnnexureTotalPremium), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                doc.Add(an);
            }

            // Premium
            Heading(doc, sec.Next() + ". Premium Breakdown");
            var pt = new PdfPTable(new[] { 70f, 30f }) { WidthPercentage = 60, HorizontalAlignment = Element.ALIGN_LEFT };
            foreach (var (label, hint, amount, bold) in PremiumRows(m))
            {
                var fill = label == "Total Payable Premium" ? PdfTitleFill : (bold ? PdfLight : null);
                Cell(pt, label + (hint == "" ? "" : "  " + hint), bold: bold, fill: fill);
                Cell(pt, "Rs. " + Money(amount), bold: bold, align: Element.ALIGN_RIGHT, fill: fill);
            }
            doc.Add(pt);

            // Clauses — only when selected
            var clauses = ClauseNames(m);
            if (clauses.Count > 0)
            {
                Heading(doc, sec.Next() + ". Clauses");
                NumberedList(doc, clauses, "");
            }

            // Excess — only when added
            if (m.Excess.Count > 0)
            {
                Heading(doc, sec.Next() + ". Deductible - Excess");
                Note(doc, ExcessNote.Replace("—", "-"));
                var t = Table(new[] { 6f, 32f, 31f, 31f }, "Sr.", "Value of equipments", "For claims arising out of AOG perils", "For claims arising out of perils other than AOG");
                int i = 1;
                foreach (var e in m.Excess)
                {
                    Cell(t, (i++).ToString(), align: Element.ALIGN_CENTER);
                    Cell(t, e.ValueOfEquipments); Cell(t, ExcessText(e.AogPerils)); Cell(t, ExcessText(e.OtherThanAog));
                }
                doc.Add(t);
            }

            // 7. Claim experience — company tables, 3 per row
            var blocks = ClaimBlocks(m);
            if (blocks.Count > 0)
            {
                Heading(doc, sec.Next() + ". CPM Claim Experience");
                var grid = new PdfPTable(3) { WidthPercentage = 100 };
                grid.DefaultCell.Border = Rectangle.NO_BORDER;
                grid.DefaultCell.Padding = 3;
                foreach (var g in blocks)
                {
                    var t = new PdfPTable(new[] { 22f, 28f, 28f, 22f }) { WidthPercentage = 100 };
                    t.AddCell(new PdfPCell(new Phrase(g.CompanyName.ToUpperInvariant(), PdfFont(8, Font.BOLD, PdfBlue))) { Colspan = 4, Padding = 4 });
                    foreach (var h in new[] { "Year", "Premium bef. GST", "Incurred Claims", "Claims Ratio" })
                        t.AddCell(new PdfPCell(new Phrase(h, PdfFont(7.5f, Font.BOLD, PdfBlue))) { BackgroundColor = PdfTitleFill, Padding = 3, HorizontalAlignment = Element.ALIGN_CENTER });
                    foreach (var r in g.Rows)
                    {
                        Cell(t, r.Year, align: Element.ALIGN_CENTER); Cell(t, Money(r.Premium), align: Element.ALIGN_RIGHT);
                        Cell(t, Money(r.IncurredClaims), align: Element.ALIGN_RIGHT); Cell(t, Pct(r.ClaimRatio), align: Element.ALIGN_RIGHT);
                    }
                    Cell(t, "TOTAL", bold: true, align: Element.ALIGN_CENTER, fill: PdfLight);
                    Cell(t, Money(g.TotalPremium), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                    Cell(t, Money(g.TotalIncurred), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                    Cell(t, Pct(g.TotalRatio), bold: true, align: Element.ALIGN_RIGHT, fill: PdfLight);
                    grid.AddCell(t);
                }
                grid.CompleteRow();
                doc.Add(grid);
            }

            // 8. Notes
            if (!string.IsNullOrWhiteSpace(m.Notes))
            {
                Heading(doc, sec.Next() + ". Notes");
                Note(doc, m.Notes);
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

    private static void NumberedList(Document doc, IEnumerable<string> items, string emptyText)
    {
        var list = items.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        if (list.Count == 0) { Note(doc, emptyText); return; }
        var t = new PdfPTable(new[] { 5f, 95f }) { WidthPercentage = 100, SpacingAfter = 4 };
        int i = 1;
        foreach (var s in list) { Cell(t, (i++).ToString(), bold: true, align: Element.ALIGN_CENTER, fill: PdfLight); Cell(t, s); }
        doc.Add(t);
    }
}
