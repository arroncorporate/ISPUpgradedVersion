using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ArronInsurance.Api.DTOs;
using ClosedXML.Excel;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

// Explicit aliases — guards this file against the exact bug we hit before:
// ClosedXML pulls in DocumentFormat.OpenXml transitively, which also exposes a
// type named "Table", and System.Drawing/PdfSharp both expose a type named
// "Color". Aliasing means a future stray "using" can no longer silently change
// what these names resolve to.
using MigraTable = MigraDoc.DocumentObjectModel.Tables.Table;
using MigraColor = MigraDoc.DocumentObjectModel.Color;

namespace ArronInsurance.Api.Services;

/// <summary>
/// Builds the SAT "Generate Slip" Excel, Word and PDF documents.
/// Field layout verified against legacy SAT_GenerateSlip.aspx.cs: a single RFQ
/// table (Quote Number — when present — then the 16 legacy fields; Clauses
/// Required is an inline row, not a separate section like CGL), plus one
/// Annexure table with MD/BI/Total columns.
///
/// PDF font rendering depends on AppFontResolver being registered via
/// PdfSharp.Fonts.GlobalFontSettings.FontResolver in Program.cs — see that file.
/// </summary>
public sealed class SatDocumentService
{
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("hi-IN");

    public SatGeneratedDocument CreateExcel(SatSlipResponse slip)
    {
        using var workbook = new XLWorkbook();
        AddRfqWorksheet(workbook, slip);
        AddAnnexureWorksheet(workbook, slip.Quote.AnnexureRows);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new SatGeneratedDocument(
            stream.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"SAT_GenerateSlip_{BuildSafeFileName(slip.Quote)}.xlsx");
    }

    public SatGeneratedDocument CreateWord(SatSlipResponse slip)
    {
        var quote = slip.Quote;
        var builder = new StringBuilder(
            """
            <html xmlns:o="urn:schemas-microsoft-com:office:office"
                  xmlns:w="urn:schemas-microsoft-com:office:word"
                  xmlns="http://www.w3.org/TR/REC-html40">
            <head><meta charset="utf-8"/><style>
            body{font-family:Arial,Helvetica,sans-serif;color:#10184f;font-size:12px}
            h2{color:#0739b8;font-size:16px;border-bottom:2px solid #0739b8;padding-bottom:4px;margin-top:20px}
            table{width:100%;border-collapse:collapse;table-layout:fixed;font-size:11px;margin-bottom:14px}
            th{background:#f3f7fd;color:#0a278d;border:1px solid #dce4f0;padding:8px 6px;text-align:center;font-weight:bold;word-wrap:break-word}
            td{border:1px solid #dce4f0;padding:8px 6px;text-align:center;vertical-align:middle;word-wrap:break-word}
            td.left{text-align:left}
            tfoot td{background:#f5f8fc;font-weight:bold}
            .rfq-table td.label{font-weight:bold;width:220px}
            .rfq-table td.num{width:40px;text-align:center;font-weight:bold}
            </style></head><body>
            """);

        builder.Append("<h2>").Append(WebUtility.HtmlEncode(BuildTitle(quote))).Append("</h2>");
        builder.Append("<table class=\"rfq-table\"><tbody>");
        foreach (var row in BuildRfqRows(slip))
            AddWordRfqRow(builder, row.Number, row.Label, row.Value);
        builder.Append("</tbody></table>");

        AddWordAnnexure(builder, quote.AnnexureRows);
        builder.Append("</body></html>");

        return new SatGeneratedDocument(
            Encoding.UTF8.GetBytes(builder.ToString()),
            "application/msword",
            $"SAT_GenerateSlip_{BuildSafeFileName(quote)}.doc");
    }

    public SatGeneratedDocument CreatePdf(SatSlipResponse slip)
    {
        var quote = slip.Quote;
        var document = new Document();
        document.Info.Title = $"SAT Quotation {quote.QuoteNumber}";

        var normalStyle = document.Styles[StyleNames.Normal]
            ?? throw new InvalidOperationException("The PDF document's normal text style is unavailable.");
        normalStyle.Font.Name = "Arial";
        normalStyle.Font.Size = 9;
        normalStyle.ParagraphFormat.SpaceAfter = Unit.FromPoint(4);

        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.Orientation = Orientation.Landscape;
        section.PageSetup.LeftMargin = Unit.FromPoint(28);
        section.PageSetup.RightMargin = Unit.FromPoint(28);
        section.PageSetup.TopMargin = Unit.FromPoint(36);
        section.PageSetup.BottomMargin = Unit.FromPoint(36);

        // Colors mirrored from legacy SAT_GenerateSlip.aspx.cs's iTextSharp constants
        // (PdfHeaderBlue/PdfBandBlue/PdfTotalBand/PdfAltRow/PdfBorderGray).
        MigraColor headingColor = MigraColor.FromRgb(6, 57, 184);
        MigraColor tableHeaderBackground = MigraColor.FromRgb(6, 57, 184);
        MigraColor tableHeaderText = Colors.White;
        MigraColor tableBorderColor = MigraColor.FromRgb(217, 225, 238);
        MigraColor alternateRowBackground = MigraColor.FromRgb(247, 249, 253);
        MigraColor totalRowBackground = MigraColor.FromRgb(240, 244, 251);

        var title = section.AddParagraph(BuildTitle(quote));
        title.Format.Font.Size = 15;
        title.Format.Font.Bold = true;
        title.Format.Font.Color = headingColor;
        title.Format.SpaceAfter = Unit.FromPoint(8);

        MigraTable rfqTable = section.AddTable();
        SetPdfTableStyle(rfqTable);
        rfqTable.Borders.Color = tableBorderColor;
        rfqTable.AddColumn(Unit.FromCentimeter(7.5));
        rfqTable.AddColumn(Unit.FromCentimeter(20.2));
        foreach (var row in BuildRfqRows(slip))
            AddPdfRfqRow(rfqTable, row.Label, row.Value);

        AddPdfSectionHeading(section, "ANNEXURE A - Location Wise Sum Insured Bifurcation", headingColor);
        MigraTable annexureTable = section.AddTable();
        SetPdfTableStyle(annexureTable);
        annexureTable.Borders.Color = tableBorderColor;
        var columnWidths = new[] { 6, 20, 26, 14, 10, 12, 12 };
        foreach (var width in columnWidths)
            annexureTable.AddColumn(Unit.FromCentimeter(27.7 * width / 100));

        var headerRow = annexureTable.AddRow();
        headerRow.HeadingFormat = true;
        headerRow.Format.Font.Bold = true;
        headerRow.Format.Font.Size = 8.5;
        headerRow.Format.Font.Color = tableHeaderText;
        headerRow.Shading.Color = tableHeaderBackground;
        headerRow.Format.Alignment = ParagraphAlignment.Center;
        headerRow.TopPadding = Unit.FromPoint(8);
        headerRow.BottomPadding = Unit.FromPoint(8);
        var headers = new[] { "Sr. No.", "Insured", "Location", "Village/City", "State", "MD (Rs.)", "BI (Rs.)" };
        for (var column = 0; column < headers.Length; column++)
        {
            headerRow.Cells[column].AddParagraph(headers[column]);
            headerRow.Cells[column].Format.Alignment = ParagraphAlignment.Center;
            headerRow.Cells[column].VerticalAlignment = VerticalAlignment.Center;
        }

        decimal totalMd = 0;
        decimal totalBi = 0;
        var rowIndex = 0;
        foreach (var location in quote.AnnexureRows.OrderBy(location => location.SerialNo))
        {
            totalMd += location.MaterialDamage;
            totalBi += location.BusinessInterruption;

            var row = annexureTable.AddRow();
            row.TopPadding = Unit.FromPoint(6);
            row.BottomPadding = Unit.FromPoint(6);
            if (rowIndex++ % 2 == 1)
                row.Shading.Color = alternateRowBackground;
            var values = new[]
            {
                location.SerialNo.ToString(CultureInfo.InvariantCulture),
                location.InsuredName,
                location.LocationAddress,
                location.VillageCity,
                location.State,
                location.MaterialDamage.ToString("N0", India),
                location.BusinessInterruption.ToString("N0", India)
            };
            for (var column = 0; column < values.Length; column++)
            {
                row.Cells[column].AddParagraph(values[column] ?? "");
                row.Cells[column].Format.Font.Size = 8.5;
                row.Cells[column].Format.Alignment =
                    column is 1 or 2 ? ParagraphAlignment.Left : ParagraphAlignment.Center;
                row.Cells[column].VerticalAlignment = VerticalAlignment.Center;
            }
        }

        if (quote.AnnexureRows.Count > 0)
        {
            var totalRow = annexureTable.AddRow();
            totalRow.TopPadding = Unit.FromPoint(6);
            totalRow.BottomPadding = Unit.FromPoint(6);
            totalRow.Format.Font.Bold = true;
            totalRow.Format.Font.Color = MigraColor.FromRgb(10, 39, 141);
            totalRow.Shading.Color = totalRowBackground;
            totalRow.Cells[0].MergeRight = 4;
            totalRow.Cells[0].AddParagraph("TOTAL");
            totalRow.Cells[0].Format.Alignment = ParagraphAlignment.Center;
            totalRow.Cells[5].AddParagraph(totalMd.ToString("N0", India));
            totalRow.Cells[6].AddParagraph(totalBi.ToString("N0", India));
            totalRow.Cells[5].Format.Alignment = ParagraphAlignment.Center;
            totalRow.Cells[6].Format.Alignment = ParagraphAlignment.Center;
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);

        return new SatGeneratedDocument(
            stream.ToArray(),
            "application/pdf",
            $"SAT_GenerateSlip_{BuildSafeFileName(quote)}.pdf");
    }

    // ── Shared RFQ row builder (used by Excel / Word / PDF so they never drift) ──

    private readonly record struct RfqRow(string Number, string Label, string Value);

    private static IReadOnlyList<RfqRow> BuildRfqRows(SatSlipResponse slip)
    {
        var quote = slip.Quote;
        var rows = new List<(string Label, string Value)>();

        // Quote Number is ALWAYS row 1 — shown even when blank, matching the
        // on-screen behavior exactly. If this is consistently empty, the root
        // cause is upstream: sp_get_SAT_Quotation_master needs to SELECT
        // QuoteNumber (see the comment on SatService.GetQuotationAsync).
        rows.Add(("Quote Number", string.IsNullOrWhiteSpace(quote.QuoteNumber) ? "" : quote.QuoteNumber.Trim()));

        rows.Add(("Name of Insured", quote.InsuredName));
        rows.Add(("Address of Insured", quote.InsuredAddress));
        rows.Add(("Insurance Company", quote.InsuranceCompanyName));
        rows.Add(("Period of Insurance", FormatDateRange(quote)));
        rows.Add(("Risk Location", Fallback(quote.RiskLocation, "Various as per Annexure")));
        rows.Add(("Occupancy", Fallback(quote.Occupancy, "Various as per Annexure")));
        rows.Add(("Interest", quote.Interest));
        rows.Add(("Sum Insured (Rs.)", quote.SumInsured.ToString("N0", India)));
        rows.Add(("Loss Limit", quote.LossLimit));
        rows.Add(("Deductible(s)", quote.Deductibles));
        rows.Add(("Claim History", Fallback(quote.ClaimHistory, "NIL")));
        rows.Add(("Clauses Required", string.Join(", ", slip.Clauses)));
        rows.Add(("Notes", quote.Notes));
        rows.Add(("Premium (bef. GST) (Rs.)", quote.PremiumBeforeGst.ToString("N0", India)));
        rows.Add(("GST (Rs.)", quote.GstAmount.ToString("N0", India)));
        rows.Add(("Premium (incl. GST) (Rs.)", quote.PremiumWithGst.ToString("N0", India)));

        return rows
            .Select((row, index) => new RfqRow((index + 1).ToString(CultureInfo.InvariantCulture), row.Label, row.Value))
            .ToArray();
    }

    private static string BuildTitle(SatQuotationDetailDto quote)
        => "RFQ FOR RENEWAL OF " + Fallback(quote.EntityName, "STAND-ALONE TERRORISM POLICY").ToUpperInvariant();

    private static string Fallback(string? value, string fallback)
        => string.IsNullOrWhiteSpace(value) ? fallback : value;

    private static string FormatDateRange(SatQuotationDetailDto quote)
        => quote.PeriodFrom is null || quote.PeriodTo is null
            ? ""
            : $"{quote.PeriodFrom:dd-MMM-yyyy} to {quote.PeriodTo:dd-MMM-yyyy}";

    // ── PDF helpers ──────────────────────────────────────────────────────

    private static void AddPdfSectionHeading(Section section, string title, MigraColor headingColor)
    {
        var heading = section.AddParagraph(title);
        heading.Format.Font.Size = 13;
        heading.Format.Font.Bold = true;
        heading.Format.Font.Color = headingColor;
        heading.Format.SpaceBefore = Unit.FromPoint(10);
        heading.Format.SpaceAfter = Unit.FromPoint(6);
    }

    private static void SetPdfTableStyle(MigraTable table)
    {
        table.Borders.Width = Unit.FromPoint(0.5);
        table.LeftPadding = Unit.FromPoint(4);
        table.RightPadding = Unit.FromPoint(4);
        table.TopPadding = Unit.FromPoint(5);
        table.BottomPadding = Unit.FromPoint(5);
        table.Format.SpaceAfter = Unit.FromPoint(4);
    }

    private static void AddPdfRfqRow(MigraTable table, string label, string value)
    {
        var row = table.AddRow();
        row.TopPadding = Unit.FromPoint(6);
        row.BottomPadding = Unit.FromPoint(6);
        row.Cells[0].Shading.Color = MigraColor.FromRgb(243, 247, 253);
        row.Cells[0].Format.Font.Color = MigraColor.FromRgb(10, 39, 141);
        row.Cells[0].Format.Font.Bold = true;
        row.Cells[0].AddParagraph(label);
        row.Cells[1].AddParagraph(value ?? "");
    }

    // ── Word helpers ─────────────────────────────────────────────────────

    private static void AddWordRfqRow(StringBuilder builder, string number, string label, string value)
    {
        builder.Append("<tr><td class=\"num\">").Append(number).Append("</td><td class=\"label\">")
            .Append(WebUtility.HtmlEncode(label)).Append("</td><td>")
            .Append(FormatMultiline(value)).Append("</td></tr>");
    }

    private static void AddWordAnnexure(StringBuilder builder, IReadOnlyList<SatAnnexureRowDto> locations)
    {
        builder.Append("<h2>ANNEXURE A - Location Wise Sum Insured Bifurcation</h2><table><thead><tr>");
        foreach (var header in new[] { "S.No", "Insured", "Location", "Village/City", "State", "MD (Rs.)", "BI (Rs.)", "Total (Rs.)" })
            builder.Append("<th>").Append(WebUtility.HtmlEncode(header)).Append("</th>");
        builder.Append("</tr></thead><tbody>");

        decimal totalMd = 0;
        decimal totalBi = 0;
        foreach (var location in locations.OrderBy(location => location.SerialNo))
        {
            var total = location.MaterialDamage + location.BusinessInterruption;
            totalMd += location.MaterialDamage;
            totalBi += location.BusinessInterruption;
            builder.Append("<tr><td>").Append(location.SerialNo).Append("</td>");
            AppendWordCell(builder, location.InsuredName, "left");
            AppendWordCell(builder, location.LocationAddress, "left");
            AppendWordCell(builder, location.VillageCity);
            AppendWordCell(builder, location.State);
            AppendWordCell(builder, location.MaterialDamage.ToString("N0", India));
            AppendWordCell(builder, location.BusinessInterruption.ToString("N0", India));
            AppendWordCell(builder, total.ToString("N0", India));
            builder.Append("</tr>");
        }

        if (locations.Count > 0)
        {
            builder.Append("</tbody><tfoot><tr><td colspan=\"5\"><strong>TOTAL</strong></td>")
                .Append("<td><strong>").Append(totalMd.ToString("N0", India)).Append("</strong></td>")
                .Append("<td><strong>").Append(totalBi.ToString("N0", India)).Append("</strong></td>")
                .Append("<td><strong>").Append((totalMd + totalBi).ToString("N0", India)).Append("</strong></td>")
                .Append("</tr></tfoot>");
        }
        else
        {
            builder.Append("</tbody>");
        }
        builder.Append("</table>");
    }

    private static void AppendWordCell(StringBuilder builder, string? value, string cssClass = "")
    {
        builder.Append("<td");
        if (!string.IsNullOrEmpty(cssClass))
            builder.Append(" class=\"").Append(cssClass).Append('"');
        builder.Append('>').Append(WebUtility.HtmlEncode(value ?? "")).Append("</td>");
    }

    private static string FormatMultiline(string? value)
        => WebUtility.HtmlEncode(value ?? "").Replace("\r\n", "<br/>").Replace("\n", "<br/>");

    // ── Excel helpers ────────────────────────────────────────────────────

    private static void AddRfqWorksheet(XLWorkbook workbook, SatSlipResponse slip)
    {
        var sheet = workbook.Worksheets.Add("RFQ-SAT");
        sheet.ShowGridLines = false;
        sheet.Style.Font.FontName = "Arial";
        sheet.Style.Font.FontSize = 10;
        sheet.Column(1).Width = 8;
        sheet.Column(2).Width = 32;
        sheet.Column(3).Width = 60;

        sheet.Range(1, 1, 1, 3).Merge();
        sheet.Cell(1, 1).Value = BuildTitle(slip.Quote);
        StyleTitle(sheet.Range(1, 1, 1, 3));
        sheet.Cell(1, 1).Style.Font.FontSize = 11;
        sheet.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        sheet.Cell(2, 1).Value = "S.No.";
        sheet.Cell(2, 2).Value = "Particulars";
        sheet.Cell(2, 3).Value = "Description";
        StyleCell(sheet.Range(2, 1, 2, 3), bold: true);

        var row = 3;
        foreach (var item in BuildRfqRows(slip))
        {
            sheet.Cell(row, 1).Value = item.Number;
            sheet.Cell(row, 2).Value = item.Label;
            sheet.Cell(row, 3).Value = item.Value;
            StyleCell(sheet.Range(row, 1, row, 3));
            sheet.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            sheet.Cell(row, 2).Style.Font.Bold = true;
            sheet.Cell(row, 3).Style.Alignment.WrapText = true;
            row++;
        }

        sheet.SheetView.FreezeRows(2);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Portrait;
        sheet.PageSetup.FitToPages(1, 0);
    }

    private static void AddAnnexureWorksheet(XLWorkbook workbook, IReadOnlyList<SatAnnexureRowDto> locations)
    {
        var sheet = workbook.Worksheets.Add("SAT Annexure");
        sheet.ShowGridLines = false;
        sheet.Style.Font.FontName = "Arial";
        sheet.Style.Font.FontSize = 10;

        var headers = new[] { "S.No", "Insured", "Location", "Village/City", "State", "MD (Rs.)", "BI (Rs.)", "Total (Rs.)" };
        var widths = new[] { 8, 25, 40, 18, 14, 16, 16, 16 };
        for (var column = 1; column <= headers.Length; column++)
        {
            sheet.Cell(1, column).Value = headers[column - 1];
            sheet.Column(column).Width = widths[column - 1];
            StyleTitle(sheet.Range(1, column, 1, column));
            sheet.Cell(1, column).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            sheet.Cell(1, column).Style.Alignment.WrapText = true;
        }
        sheet.Row(1).Height = 28;

        var row = 2;
        foreach (var location in locations.OrderBy(location => location.SerialNo))
        {
            var total = location.MaterialDamage + location.BusinessInterruption;
            sheet.Cell(row, 1).Value = location.SerialNo;
            sheet.Cell(row, 2).Value = location.InsuredName;
            sheet.Cell(row, 3).Value = location.LocationAddress;
            sheet.Cell(row, 4).Value = location.VillageCity;
            sheet.Cell(row, 5).Value = location.State;
            sheet.Cell(row, 6).Value = location.MaterialDamage;
            sheet.Cell(row, 7).Value = location.BusinessInterruption;
            sheet.Cell(row, 8).Value = total;
            sheet.Range(row, 6, row, 8).Style.NumberFormat.Format = "#,##0";

            StyleCell(sheet.Range(row, 1, row, headers.Length));
            sheet.Range(row, 1, row, headers.Length).Style.Alignment.WrapText = true;
            row++;
        }

        if (locations.Count > 0)
        {
            sheet.Cell(row, 1).Value = "TOTAL";
            sheet.Range(row, 1, row, 5).Merge();
            var letterMd = XLHelper.GetColumnLetterFromNumber(6);
            var letterBi = XLHelper.GetColumnLetterFromNumber(7);
            var letterTotal = XLHelper.GetColumnLetterFromNumber(8);
            sheet.Cell(row, 6).FormulaA1 = $"SUM({letterMd}2:{letterMd}{row - 1})";
            sheet.Cell(row, 7).FormulaA1 = $"SUM({letterBi}2:{letterBi}{row - 1})";
            sheet.Cell(row, 8).FormulaA1 = $"SUM({letterTotal}2:{letterTotal}{row - 1})";
            sheet.Range(row, 6, row, 8).Style.NumberFormat.Format = "#,##0";
            StyleCell(sheet.Range(row, 1, row, headers.Length), bold: true);
        }

        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
    }

    private static void StyleTitle(IXLRange range)
    {
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#C9D8F0");
        range.Style.Font.Bold = true;
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
    }

    private static void StyleCell(IXLRange range, bool bold = false)
    {
        range.Style.Font.Bold = bold;
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
    }

    private static string BuildSafeFileName(SatQuotationDetailDto quote)
    {
        var fileName = string.IsNullOrWhiteSpace(quote.QuoteNumber)
            ? quote.QuotationId.ToString(CultureInfo.InvariantCulture)
            : quote.QuoteNumber.Trim();
        return Regex.Replace(fileName, "[<>:\"/\\\\|?*\\x00-\\x1F]", "_");
    }
}

/// <summary>A generated document's bytes + metadata.</summary>
public sealed record SatGeneratedDocument(byte[] Content, string ContentType, string FileName);