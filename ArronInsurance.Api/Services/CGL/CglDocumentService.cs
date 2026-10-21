using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ArronInsurance.Api.DTOs.CGL;
using ClosedXML.Excel;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace ArronInsurance.Api.Services;

public sealed class CglDocumentService
{
    private static readonly string[] AnnexureHeaders =
    [
        "Type of plant",
        "Ops / Project",
        "Entity",
        "SPV Name",
        "Location",
        "Site",
        "MW-AC",
        "Limit (Rs.)",
        "Annual Turnover (Rs.)"
    ];

    public CglGeneratedDocument CreateExcel(CglSlipResponse slip)
    {
        using var workbook = new XLWorkbook();
        AddRfqWorksheet(workbook, slip);
        AddAnnexureWorksheet(workbook, slip.Quote.Locations);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new CglGeneratedDocument(
            stream.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"CGL_GenerateSlip_{BuildSafeFileName(slip.Quote.QuoteNumber, slip.Quote.QuoteId)}.xlsx");
    }

    public CglGeneratedDocument CreateWord(CglSlipResponse slip)
    {
        var quote = slip.Quote;
        var builder = new StringBuilder(
            """
            <html xmlns:o="urn:schemas-microsoft-com:office:office"
                  xmlns:w="urn:schemas-microsoft-com:office:word"
                  xmlns="http://www.w3.org/TR/REC-html40">
            <head><meta charset="utf-8"/><style>
            body{font-family:Arial,Helvetica,sans-serif;color:#10184f;font-size:12px}
            h2{color:#0638bd;font-size:16px;border-bottom:2px solid #0638bd;padding-bottom:4px;margin-top:20px}
            table{width:100%;border-collapse:collapse;table-layout:fixed;font-size:11px;margin-bottom:14px}
            th{background:#f3f7fd;color:#0a278d;border:1px solid #dce4f0;padding:8px 6px;text-align:center;font-weight:bold;word-wrap:break-word}
            td{border:1px solid #dce4f0;padding:8px 6px;text-align:center;vertical-align:middle;word-wrap:break-word}
            td.left{text-align:left}
            tfoot td{background:#f5f8fc;font-weight:bold}
            .rfq-table td.label{font-weight:bold;width:220px}
            .rfq-table td.num{width:40px;text-align:center;font-weight:bold}
            .clause-list{padding-left:18px}
            .clause-list li{margin-bottom:4px}
            .special-box{border:1px solid #d8e2f0;background:#f8fbff;padding:12px;line-height:1.6}
            </style></head><body>
            """);

        builder.Append("<h2>1. RFQ-CGL</h2><table class=\"rfq-table\"><tbody>");
        AddWordRfqRow(
            builder,
            "1",
            "Quote Number",
            WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(quote.QuoteNumber) ? "" : quote.QuoteNumber.Trim()));
        AddWordRfqRow(builder, "2", "Name of Insured", FormatInsuredName(quote.InsuredName));
        AddWordRfqRow(builder, "3", "Address", FormatMultiline(quote.Address));
        AddWordRfqRow(builder, "4", "Type of Policy", "Commercial General Liability (CGL)");
        AddWordRfqRow(builder, "5", "Policy Period", FormatDateRange(quote));
        AddWordRfqRow(builder, "6", "Sum Insured (Rs.)", FormatAmount(quote.SumInsured));
        builder.Append("</tbody></table>");

        AddWordAnnexure(builder, quote.Locations);
        AddWordList(builder, "3. CLAUSES", slip.Clauses, showWhenEmpty: true);
        AddWordList(builder, "4. SPECIAL REQUIREMENT", slip.SpecialRequirements);
        if (!string.IsNullOrWhiteSpace(quote.Notes))
        {
            builder.Append("<h2>5. NOTES</h2><div class=\"special-box\">")
                .Append(FormatMultiline(quote.Notes))
                .Append("</div>");
        }
        builder.Append("</body></html>");

        return new CglGeneratedDocument(
            Encoding.UTF8.GetBytes(builder.ToString()),
            "application/msword",
            $"CGL_GenerateSlip_{BuildSafeFileName(quote.QuoteNumber, quote.QuoteId)}.doc");
    }

    public CglGeneratedDocument CreatePdf(CglSlipResponse slip)
    {
        var quote = slip.Quote;
        var document = new Document();
        document.Info.Title = $"CGL Quotation {quote.QuoteNumber}";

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

        var headingColor = Color.FromRgb(6, 56, 189);
        var tableHeaderBackground = Color.FromRgb(6, 56, 189);
        var tableHeaderText = Colors.White;
        var tableBorderColor = Color.FromRgb(203, 213, 225);
        var alternateRowBackground = Color.FromRgb(245, 248, 253);
        var totalRowBackground = Color.FromRgb(230, 238, 250);

        AddPdfSectionHeading(section, "1", "RFQ-CGL", headingColor);
        var rfqTable = section.AddTable();
        SetPdfTableStyle(rfqTable);
        rfqTable.Borders.Color = tableBorderColor;
        rfqTable.AddColumn(Unit.FromCentimeter(8.3));
        rfqTable.AddColumn(Unit.FromCentimeter(19.4));
        if (!string.IsNullOrWhiteSpace(quote.QuoteNumber))
            AddPdfRfqRow(rfqTable, "Quote Number", quote.QuoteNumber.Trim());
        AddPdfRfqRow(
            rfqTable,
            "Name of Insured",
            string.Join("\n", quote.InsuredName.Split(
                ',',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)));
        AddPdfRfqRow(rfqTable, "Address", quote.Address);
        AddPdfRfqRow(rfqTable, "Type of Policy", "Commercial General Liability (CGL)");
        AddPdfRfqRow(rfqTable, "Policy Period", FormatDateRange(quote));
        AddPdfRfqRow(rfqTable, "Sum Insured (Rs.)", FormatAmount(quote.SumInsured));

        AddPdfSectionHeading(section, "2", "ANNEXURE - Location Wise Details", headingColor);
        var annexureTable = section.AddTable();
        SetPdfTableStyle(annexureTable);
        annexureTable.Borders.Color = tableBorderColor;
        var columnWidths = new[] { 6, 9, 11, 18, 7, 9, 8, 8, 11, 13 };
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
        var headers = new[]
        {
            "Sr. No.", "Type of Plant", "Ops / Project", "Entity", "SPV Name",
            "Location", "Site", "MW-AC", "Limit (Rs.)", "Annual Turnover (Rs.)"
        };
        for (var column = 0; column < headers.Length; column++)
        {
            headerRow.Cells[column].AddParagraph(headers[column]);
            headerRow.Cells[column].Format.Alignment = ParagraphAlignment.Center;
            headerRow.Cells[column].VerticalAlignment = VerticalAlignment.Center;
        }

        var indiaCulture = CultureInfo.GetCultureInfo("hi-IN");
        decimal totalMwAc = 0;
        decimal totalLimit = 0;
        decimal totalTurnover = 0;
        var serialNumber = 1;
        var locationIndex = 0;
        foreach (var location in quote.Locations.OrderBy(location => location.LocationNo))
        {
            totalMwAc += location.MwAc ?? 0;
            totalLimit += location.LimitInCr ?? 0;
            totalTurnover += location.AnnualTurnoverInCr ?? 0;

            var row = annexureTable.AddRow();
            row.TopPadding = Unit.FromPoint(6);
            row.BottomPadding = Unit.FromPoint(6);
            if (locationIndex++ % 2 == 1)
                row.Shading.Color = alternateRowBackground;
            var values = new[]
            {
                serialNumber++.ToString(CultureInfo.InvariantCulture),
                location.TypeOfPlant,
                location.OpsProject,
                location.EntityName,
                BuildSpvShortName(location.EntityName),
                location.Location,
                location.Site,
                FormatNullableAmount(location.MwAc),
                FormatNullableAmount(location.LimitInCr),
                FormatNullableAmount(location.AnnualTurnoverInCr)
            };
            for (var column = 0; column < values.Length; column++)
            {
                row.Cells[column].AddParagraph(values[column] ?? "");
                row.Cells[column].Format.Font.Size = 8.5;
                row.Cells[column].Format.Alignment =
                    column == 3 ? ParagraphAlignment.Left : ParagraphAlignment.Center;
                row.Cells[column].VerticalAlignment = VerticalAlignment.Center;
            }
        }

        if (quote.Locations.Count > 0)
        {
            var totalRow = annexureTable.AddRow();
            totalRow.TopPadding = Unit.FromPoint(6);
            totalRow.BottomPadding = Unit.FromPoint(6);
            totalRow.Format.Font.Bold = true;
            totalRow.Format.Font.Color = Color.FromRgb(10, 39, 141);
            totalRow.Shading.Color = totalRowBackground;
            totalRow.Cells[0].MergeRight = 6;
            totalRow.Cells[0].AddParagraph("TOTAL");
            totalRow.Cells[0].Format.Alignment = ParagraphAlignment.Center;
            totalRow.Cells[7].AddParagraph(totalMwAc.ToString("N2", indiaCulture));
            totalRow.Cells[8].AddParagraph(totalLimit.ToString("N2", indiaCulture));
            totalRow.Cells[9].AddParagraph(totalTurnover.ToString("N2", indiaCulture));
            for (var column = 7; column < 10; column++)
                totalRow.Cells[column].Format.Alignment = ParagraphAlignment.Center;
        }

        AddPdfSectionHeading(section, "3", "CLAUSES", headingColor);
        AddPdfDashList(section, slip.Clauses);
        if (slip.SpecialRequirements.Count > 0)
        {
            AddPdfSectionHeading(section, "4", "SPECIAL REQUIREMENT", headingColor);
            AddPdfDashList(section, slip.SpecialRequirements);
        }

        if (!string.IsNullOrWhiteSpace(quote.Notes))
        {
            AddPdfSectionHeading(section, "5", "NOTES", headingColor, keepWithNext: true);
            var notes = section.AddParagraph(quote.Notes.Replace("\r\n", "\n"));
            notes.Format.KeepTogether = true;
            notes.Format.SpaceAfter = Unit.FromPoint(4);
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);

        return new CglGeneratedDocument(
            stream.ToArray(),
            "application/pdf",
            $"CGL_GenerateSlip_{BuildSafeFileName(quote.QuoteNumber, quote.QuoteId)}.pdf");
    }

    private static void AddPdfSectionHeading(
        Section section,
        string number,
        string title,
        Color headingColor,
        bool keepWithNext = false)
    {
        AddPdfHeaderSpacer(section);
        var heading = section.AddTable();
        heading.AddColumn(Unit.FromCentimeter(0.9));
        heading.AddColumn(Unit.FromCentimeter(26.8));
        heading.Borders.Visible = false;
        heading.Format.SpaceBefore = Unit.FromPoint(0);
        heading.Format.SpaceAfter = Unit.FromPoint(0);
        heading.KeepTogether = true;

        var row = heading.AddRow();
        row.TopPadding = Unit.FromPoint(4);
        row.BottomPadding = Unit.FromPoint(4);
        row.Cells[0].Shading.Color = headingColor;
        row.Cells[0].Format.Font.Color = Colors.White;
        row.Cells[0].Format.Font.Bold = true;
        row.Cells[0].Format.Font.Size = 10;
        row.Cells[0].Format.Alignment = ParagraphAlignment.Center;
        row.Cells[0].VerticalAlignment = VerticalAlignment.Center;
        var numberParagraph = row.Cells[0].AddParagraph(number);
        numberParagraph.Format.SpaceBefore = Unit.FromPoint(0);
        numberParagraph.Format.SpaceAfter = Unit.FromPoint(0);

        row.Cells[1].Shading.Color = Color.FromRgb(243, 247, 253);
        row.Cells[1].Format.Font.Size = 14;
        row.Cells[1].Format.Font.Bold = true;
        row.Cells[1].Format.Font.Color = headingColor;
        row.Cells[1].VerticalAlignment = VerticalAlignment.Center;
        var titleParagraph = row.Cells[1].AddParagraph(title);
        titleParagraph.Format.SpaceBefore = Unit.FromPoint(0);
        titleParagraph.Format.SpaceAfter = Unit.FromPoint(0);
        titleParagraph.Format.KeepWithNext = keepWithNext;
        AddPdfHeaderSpacer(section);
    }

    private static void AddPdfHeaderSpacer(Section section)
    {
        var spacer = section.AddParagraph(" ");
        spacer.Format.Font.Size = 1;
        spacer.Format.LineSpacingRule = LineSpacingRule.Exactly;
        spacer.Format.LineSpacing = Unit.FromPoint(8);
        spacer.Format.SpaceBefore = Unit.FromPoint(0);
        spacer.Format.SpaceAfter = Unit.FromPoint(0);
    }

    private static void SetPdfTableStyle(Table table)
    {
        table.Borders.Width = Unit.FromPoint(0.5);
        table.LeftPadding = Unit.FromPoint(4);
        table.RightPadding = Unit.FromPoint(4);
        table.TopPadding = Unit.FromPoint(5);
        table.BottomPadding = Unit.FromPoint(5);
        table.Format.SpaceAfter = Unit.FromPoint(4);
    }

    private static void AddPdfRfqRow(Table table, string label, string value)
    {
        var row = table.AddRow();
        row.TopPadding = Unit.FromPoint(6);
        row.BottomPadding = Unit.FromPoint(6);
        row.Cells[0].Shading.Color = Color.FromRgb(243, 247, 253);
        row.Cells[0].Format.Font.Color = Color.FromRgb(10, 39, 141);
        row.Cells[0].Format.Font.Bold = true;
        row.Cells[0].AddParagraph(label);
        row.Cells[1].AddParagraph(value ?? "");
    }

    private static void AddPdfDashList(Section section, IReadOnlyList<string> items)
    {
        foreach (var item in items)
        {
            var paragraph = section.AddParagraph("•  " + item);
            paragraph.Format.LeftIndent = Unit.FromPoint(18);
            paragraph.Format.SpaceBefore = Unit.FromPoint(1);
            paragraph.Format.SpaceAfter = Unit.FromPoint(7);
        }
    }

    private static void AddRfqWorksheet(XLWorkbook workbook, CglSlipResponse slip)
    {
        var quote = slip.Quote;
        var sheet = workbook.Worksheets.Add("RFQ");
        sheet.ShowGridLines = false;
        sheet.Style.Font.FontName = "Arial";
        sheet.Style.Font.FontSize = 10;
        sheet.Column(1).Width = 6;
        sheet.Column(2).Width = 45;
        sheet.Column(3).Width = 45;

        sheet.Range(1, 1, 1, 3).Merge();
        sheet.Cell(1, 1).Value = string.IsNullOrWhiteSpace(quote.QuoteNumber)
            ? "REQUEST FOR QUOTE FOR CGL POLICIES"
            : $"REQUEST FOR QUOTE FOR CGL POLICIES - {quote.QuoteNumber.Trim()}";
        StyleTitle(sheet.Range(1, 1, 1, 3));
        sheet.Cell(1, 1).Style.Font.FontSize = 12;
        sheet.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        sheet.Cell(2, 3).Value = "CGL";
        StyleCell(sheet.Range(2, 1, 2, 3));
        sheet.Cell(2, 3).Style.Font.Bold = true;
        sheet.Cell(2, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        var rows = new (int Number, string Label, string Value)[]
        {
            (1, "Insured", quote.InsuredName),
            (2, "Occupancy", quote.Occupancy),
            (3, "Limit", "Various, as per Annexure"),
            (4, "Turnover (Values in Rs.)", "Various, as per Annexure"),
            (5, "Paid-up capital (Values in Rs.)", "Various, as per Annexure"),
            (7, "Territory", "Worldwide incl. USA")
        };

        var row = 3;
        foreach (var item in rows)
        {
            sheet.Cell(row, 1).Value = item.Number;
            sheet.Cell(row, 2).Value = item.Label;
            sheet.Cell(row, 3).Value = item.Value;
            StyleCell(sheet.Range(row, 1, row, 3));
            sheet.Cell(row, 1).Style.Font.Bold = true;
            sheet.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            sheet.Cell(row, 2).Style.Font.Bold = true;
            sheet.Cell(row, 3).Style.Alignment.WrapText = true;
            row++;
        }

        row = AddExcelList(sheet, row, 8, "Clauses", slip.Clauses);
        row = AddExcelList(sheet, row, 9, "Special Requirement", slip.SpecialRequirements);
        if (!string.IsNullOrWhiteSpace(quote.Notes))
            AddExcelList(sheet, row, 10, "Notes", [quote.Notes]);

        sheet.SheetView.FreezeRows(2);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Portrait;
        sheet.PageSetup.FitToPages(1, 0);
    }

    private static void AddAnnexureWorksheet(
        XLWorkbook workbook,
        IReadOnlyList<CglLocationDto> locations)
    {
        var sheet = workbook.Worksheets.Add("Annexure");
        sheet.ShowGridLines = false;
        sheet.Style.Font.FontName = "Arial";
        sheet.Style.Font.FontSize = 10;

        var widths = new[] { 11, 14, 34, 12, 13, 13, 13, 14, 16 };
        for (var column = 1; column <= AnnexureHeaders.Length; column++)
        {
            sheet.Cell(1, column).Value = AnnexureHeaders[column - 1];
            sheet.Column(column).Width = widths[column - 1];
            StyleTitle(sheet.Range(1, column, 1, column));
            sheet.Cell(1, column).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            sheet.Cell(1, column).Style.Alignment.WrapText = true;
        }
        sheet.Row(1).Height = 30;

        var row = 2;
        foreach (var location in locations.OrderBy(location => location.LocationNo))
        {
            var values = new object?[]
            {
                location.TypeOfPlant,
                location.OpsProject,
                location.EntityName,
                BuildSpvShortName(location.EntityName),
                location.Location,
                location.Site,
                location.MwAc,
                location.LimitInCr,
                location.AnnualTurnoverInCr
            };
            for (var column = 1; column <= values.Length; column++)
                sheet.Cell(row, column).Value = XLCellValue.FromObject(values[column - 1]);

            StyleCell(sheet.Range(row, 1, row, AnnexureHeaders.Length));
            sheet.Range(row, 1, row, AnnexureHeaders.Length).Style.Alignment.WrapText = true;
            sheet.Range(row, 1, row, AnnexureHeaders.Length).Style.Alignment.Vertical =
                XLAlignmentVerticalValues.Top;
            for (var column = 7; column <= 9; column++)
                sheet.Cell(row, column).Style.NumberFormat.Format = "#,##0.00";
            row++;
        }

        if (locations.Count > 0)
        {
            sheet.Cell(row, 1).Value = "TOTAL";
            sheet.Range(row, 1, row, 6).Merge();
            for (var column = 7; column <= 9; column++)
            {
                var letter = XLHelper.GetColumnLetterFromNumber(column);
                sheet.Cell(row, column).FormulaA1 = $"SUM({letter}2:{letter}{row - 1})";
                sheet.Cell(row, column).Style.NumberFormat.Format = "#,##0.00";
            }
            StyleCell(sheet.Range(row, 1, row, AnnexureHeaders.Length), bold: true);
        }

        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
    }

    private static int AddExcelList(
        IXLWorksheet sheet,
        int row,
        int number,
        string title,
        IReadOnlyList<string> items)
    {
        sheet.Cell(row, 1).Value = number;
        sheet.Range(row, 2, row, 3).Merge();
        sheet.Cell(row, 2).Value = title;
        StyleTitle(sheet.Range(row, 1, row, 3));
        sheet.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        row++;

        foreach (var item in items)
        {
            sheet.Range(row, 2, row, 3).Merge();
            sheet.Cell(row, 2).Value = item;
            sheet.Cell(row, 2).Style.Alignment.WrapText = true;
            StyleCell(sheet.Range(row, 1, row, 3));
            row++;
        }

        return row;
    }

    private static void AddWordAnnexure(StringBuilder builder, IReadOnlyList<CglLocationDto> locations)
    {
        builder.Append("<h2>2. ANNEXURE - Location Wise Details</h2><table><colgroup>");
        foreach (var width in new[] { 4, 9, 9, 17, 9, 10, 10, 8, 11, 13 })
            builder.Append("<col style=\"width:").Append(width).Append("%\"/>");
        builder.Append("</colgroup><thead><tr><th>Sr. No.</th>");
        foreach (var header in AnnexureHeaders)
            builder.Append("<th>").Append(WebUtility.HtmlEncode(header)).Append("</th>");
        builder.Append("</tr></thead><tbody>");

        var totals = new decimal[3];
        var serial = 1;
        foreach (var location in locations.OrderBy(location => location.LocationNo))
        {
            totals[0] += location.MwAc ?? 0;
            totals[1] += location.LimitInCr ?? 0;
            totals[2] += location.AnnualTurnoverInCr ?? 0;
            builder.Append("<tr><td>").Append(serial++).Append("</td>");
            AppendWordCell(builder, location.TypeOfPlant);
            AppendWordCell(builder, location.OpsProject);
            AppendWordCell(builder, location.EntityName, "left");
            AppendWordCell(builder, BuildSpvShortName(location.EntityName));
            AppendWordCell(builder, location.Location);
            AppendWordCell(builder, location.Site);
            AppendWordCell(builder, FormatNullableAmount(location.MwAc));
            AppendWordCell(builder, FormatNullableAmount(location.LimitInCr));
            AppendWordCell(builder, FormatNullableAmount(location.AnnualTurnoverInCr));
            builder.Append("</tr>");
        }

        if (locations.Count > 0)
        {
            builder.Append("</tbody><tfoot><tr><td colspan=\"7\"><strong>TOTAL</strong></td>");
            foreach (var total in totals)
                builder.Append("<td><strong>").Append(total.ToString("N2", CultureInfo.GetCultureInfo("hi-IN")))
                    .Append("</strong></td>");
            builder.Append("</tr>");
            builder.Append("</tfoot>");
        }
        else
        {
            builder.Append("</tbody>");
        }
        builder.Append("</table>");
    }

    private static void AddWordRfqRow(StringBuilder builder, string number, string label, string value)
    {
        builder.Append("<tr><td class=\"num\">").Append(number).Append("</td><td class=\"label\">")
            .Append(WebUtility.HtmlEncode(label)).Append("</td><td>")
            .Append(value).Append("</td></tr>");
    }

    private static void AddWordList(
        StringBuilder builder,
        string heading,
        IReadOnlyList<string> items,
        bool showWhenEmpty = false)
    {
        if (items.Count == 0 && !showWhenEmpty)
            return;

        builder.Append("<h2>").Append(WebUtility.HtmlEncode(heading))
            .Append("</h2><ul class=\"clause-list\">");
        foreach (var item in items)
            builder.Append("<li>").Append(WebUtility.HtmlEncode(item)).Append("</li>");
        builder.Append("</ul>");
    }

    private static string BuildSafeFileName(string quoteNumber, int quoteId)
    {
        var fileName = string.IsNullOrWhiteSpace(quoteNumber) ? quoteId.ToString() : quoteNumber.Trim();
        return Regex.Replace(fileName, "[<>:\"/\\\\|?*\\x00-\\x1F]", "_");
    }

    private static void AppendWordCell(StringBuilder builder, string value, string cssClass = "")
    {
        builder.Append("<td");
        if (!string.IsNullOrEmpty(cssClass))
            builder.Append(" class=\"").Append(cssClass).Append('"');
        builder.Append('>').Append(WebUtility.HtmlEncode(value)).Append("</td>");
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

    private static string FormatDateRange(CglQuoteResponse quote)
    {
        if (quote.InceptionDate is null || quote.ExpiryDate is null)
            return "";

        return $"{quote.InceptionDate:dd-MMM-yyyy} to {quote.ExpiryDate:dd-MMM-yyyy} (Both Days Inclusive)";
    }

    private static string FormatAmount(decimal amount)
        => amount.ToString("N2", CultureInfo.GetCultureInfo("hi-IN"));

    private static string FormatNullableAmount(decimal? amount)
        => amount?.ToString("N2", CultureInfo.GetCultureInfo("hi-IN")) ?? "";

    private static string FormatInsuredName(string value)
        => string.Join("<br/>", value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(WebUtility.HtmlEncode));

    private static string FormatMultiline(string value)
        => WebUtility.HtmlEncode(value).Replace("\r\n", "<br/>").Replace("\n", "<br/>");

    private static string BuildSpvShortName(string entityName)
    {
        var withoutParentheses = Regex.Replace(entityName, @"\([^)]*\)", " ");
        var hasMixedCase = withoutParentheses.Any(char.IsLower);
        var numberWords = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["one"] = 1,
            ["two"] = 2,
            ["three"] = 3,
            ["four"] = 4,
            ["five"] = 5,
            ["six"] = 6,
            ["seven"] = 7,
            ["eight"] = 8,
            ["nine"] = 9,
            ["ten"] = 10,
            ["eleven"] = 11,
            ["twelve"] = 12,
            ["thirteen"] = 13,
            ["fourteen"] = 14,
            ["fifteen"] = 15,
            ["sixteen"] = 16,
            ["seventeen"] = 17,
            ["eighteen"] = 18,
            ["nineteen"] = 19,
            ["twenty"] = 20,
            ["thirty"] = 30,
            ["forty"] = 40,
            ["fifty"] = 50,
            ["sixty"] = 60,
            ["seventy"] = 70,
            ["eighty"] = 80,
            ["ninety"] = 90
        };
        var result = new StringBuilder();
        var pendingNumber = -1;

        foreach (var word in Regex.Split(withoutParentheses, @"[\s\-/.,]+").Where(word => word.Length > 0))
        {
            if (numberWords.TryGetValue(word, out var number))
            {
                if (pendingNumber >= 20 && pendingNumber % 10 == 0 && number < 10)
                    pendingNumber += number;
                else
                {
                    if (pendingNumber >= 0)
                        result.Append(pendingNumber);
                    pendingNumber = number;
                }
                continue;
            }

            if (pendingNumber >= 0)
            {
                result.Append(pendingNumber);
                pendingNumber = -1;
            }

            if (hasMixedCase && word.Length >= 2 && word == word.ToUpperInvariant() && word.Any(char.IsLetter))
                result.Append(word);
            else if (char.IsLetter(word[0]))
                result.Append(char.ToUpperInvariant(word[0]));
        }

        if (pendingNumber >= 0)
            result.Append(pendingNumber);
        return result.ToString();
    }
}

public sealed record CglGeneratedDocument(byte[] Content, string ContentType, string FileName);
