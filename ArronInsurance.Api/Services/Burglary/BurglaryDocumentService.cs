using System.Globalization;
using System.Net;
using System.Text;
using ArronInsurance.Api.DTOs.Burglary;
using ClosedXML.Excel;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace ArronInsurance.Api.Services.Burglary;

public sealed class BurglaryDocumentService
{
    private static readonly string[] ComponentKeys = ["pm", "stock", "contents", "other"];
    private static readonly XLColor HeaderColor = XLColor.FromHtml("#C9D8F0");
    private static readonly XLColor AlternateRowColor = XLColor.FromHtml("#F7F9FC");
    private static readonly XLColor BorderColor = XLColor.Black;

    public BurglaryGeneratedDocument CreateExcel(BurglaryQuotationResponse quote)
    {
        using var workbook = new XLWorkbook();
        var summary = workbook.Worksheets.Add("Quotation");
        InitializeExcelSheet(summary);
        summary.Column(1).Width = 6;
        summary.Column(2).Width = 32;
        summary.Column(3).Width = 62;
        summary.Range(1, 1, 1, 3).Merge();
        summary.Cell(1, 1).Value = "BURGLARY INSURANCE QUOTATION";
        StyleExcelTitle(summary.Range(1, 1, 1, 3));
        summary.Row(1).Height = 24;
        SetExcelRow(summary, 3, ["", "Particulars", "Description"], header: true);
        summary.Row(3).Height = 22;

        var summaryRow = 4;
        var detailNumber = 1;
        var detailRows = new (string Label, string Value)[]
        {
            ("Quote Number", quote.QuoteNumber),
            ("Listed Entity", quote.EntityName),
            ("Name of Insured", quote.InsuredName),
            ("Insurance Company", quote.InsuranceCompanyName),
            ("Policy Period", $"{quote.InceptionDate:dd-MM-yyyy} to {quote.ExpiryDate:dd-MM-yyyy}"),
            ("Occupancy", quote.Occupancy)
        };
        foreach (var (label, value) in detailRows)
            AddExcelDetailRow(summary, summaryRow++, detailNumber++, label, value);

        summaryRow++;
        AddExcelSectionTitle(summary, summaryRow++, "EXCESS / DEDUCTIBLE");
        var excessRows = new List<(string Label, string Value)>();
        if (quote.NormalExcessEnabled)
            excessRows.Add(("Normal Excess", quote.NormalExcess));
        if (quote.TheftExcessEnabled)
            excessRows.Add(("Theft Excess", quote.TheftExcess));
        summaryRow = AddExcelDetailRowsOrPlaceholder(
            summary, summaryRow, ref detailNumber, excessRows, "No excess or deductible is recorded.");

        summaryRow++;
        AddExcelSectionTitle(summary, summaryRow++, "CLAUSES");
        if (quote.Clauses.Count == 0)
        {
            AddExcelDetailRow(summary, summaryRow++, detailNumber++, "", "No clauses are selected for this quotation.");
        }
        else
        {
            foreach (var clause in quote.Clauses)
                AddExcelDetailRow(summary, summaryRow++, detailNumber++, clause.Name, clause.Value);
        }

        summaryRow++;
        AddExcelSectionTitle(summary, summaryRow++, "CONDITIONS");
        var conditionRows = quote.Conditions
            .Select(condition => ("", condition.Text))
            .ToList();
        summaryRow = AddExcelDetailRowsOrPlaceholder(
            summary, summaryRow, ref detailNumber, conditionRows, "No conditions are recorded.");

        summaryRow++;
        AddExcelSectionTitle(summary, summaryRow++, "HYPOTHECATION");
        var hypothecationRows = quote.Hypothecations
            .Select(item => ("", item.Text))
            .ToList();
        summaryRow = AddExcelDetailRowsOrPlaceholder(
            summary, summaryRow, ref detailNumber, hypothecationRows, "No hypothecation is recorded.");

        summaryRow++;
        AddExcelSectionTitle(summary, summaryRow++, "NOTES");
        AddExcelDetailRow(
            summary,
            summaryRow,
            detailNumber,
            "",
            string.IsNullOrWhiteSpace(quote.Notes) ? "No notes recorded." : quote.Notes);

        var locationsSheet = workbook.Worksheets.Add("Location Details");
        InitializeExcelSheet(locationsSheet);
        locationsSheet.Column(1).Width = 12;
        locationsSheet.Column(2).Width = 30;
        locationsSheet.Column(3).Width = 28;
        locationsSheet.Column(4).Width = 42;
        locationsSheet.Columns(5, 8).Width = 16;
        locationsSheet.Column(9).Width = 20;
        var headers = GetLocationHeaders();
        SetExcelRow(locationsSheet, 1, headers, header: true);
        locationsSheet.Range(1, 1, 1, headers.Length).Style.Fill.BackgroundColor =
            XLColor.FromHtml("#D7E6F4");
        locationsSheet.Range(1, 1, 1, headers.Length).Style.Font.FontColor = XLColor.Black;
        locationsSheet.Row(1).Height = 30;
        for (var rowIndex = 0; rowIndex < quote.Locations.Count; rowIndex++)
        {
            var location = quote.Locations[rowIndex];
            var row = rowIndex + 2;
            var values = GetLocationValues(location);
            for (var column = 0; column < values.Length; column++)
            {
                SetExcelCell(locationsSheet.Cell(row, column + 1), values[column]);
                var cell = locationsSheet.Cell(row, column + 1);
                cell.Style.Font.FontName = "Arial";
                cell.Style.Font.FontSize = 10;
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                cell.Style.Alignment.WrapText = true;
                cell.Style.Alignment.Horizontal = column >= 4
                    ? XLAlignmentHorizontalValues.Right
                    : XLAlignmentHorizontalValues.Left;
                cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.OutsideBorderColor = BorderColor;
                cell.Style.Border.InsideBorderColor = BorderColor;
            }
            foreach (var column in new[] { 5, 6, 7, 8, 9 })
                locationsSheet.Cell(row, column).Style.NumberFormat.Format = "₹ #,##0.00";
            locationsSheet.Row(row).Height = GetLocationRowHeight(values);
        }
        var totalRow = quote.Locations.Count + 2;
        locationsSheet.Cell(totalRow, 1).Value = "TOTAL";
        locationsSheet.Cell(totalRow, 1).Style.Font.Bold = true;
        foreach (var (column, key) in new[] { (5, "pm"), (6, "stock"), (7, "contents"), (8, "other") })
        {
            locationsSheet.Cell(totalRow, column).Value = quote.Locations
                .SelectMany(location => location.Components)
                .Where(component => component.Enabled &&
                    component.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                .Sum(component => component.Amount);
            locationsSheet.Cell(totalRow, column).Style.NumberFormat.Format = "₹ #,##0.00";
            locationsSheet.Cell(totalRow, column).Style.Alignment.Horizontal =
                XLAlignmentHorizontalValues.Right;
            locationsSheet.Cell(totalRow, column).Style.Font.Bold = true;
        }
        locationsSheet.Cell(totalRow, 9).Value = quote.Locations.Sum(location => location.SumInsured);
        locationsSheet.Cell(totalRow, 9).Style.NumberFormat.Format = "₹ #,##0.00";
        locationsSheet.Cell(totalRow, 9).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        locationsSheet.Cell(totalRow, 9).Style.Font.Bold = true;
        var tableRange = locationsSheet.Range(1, 1, totalRow, headers.Length);
        tableRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        tableRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        tableRange.Style.Border.OutsideBorderColor = BorderColor;
        tableRange.Style.Border.InsideBorderColor = BorderColor;
        locationsSheet.Range(totalRow, 1, totalRow, headers.Length).Style.Alignment.Vertical =
            XLAlignmentVerticalValues.Center;
        locationsSheet.Row(totalRow).Height = 20;
        locationsSheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        locationsSheet.PageSetup.PagesWide = 1;
        locationsSheet.PageSetup.PagesTall = 0;
        locationsSheet.PageSetup.SetRowsToRepeatAtTop(1, 1);
        locationsSheet.PageSetup.PrintAreas.Add(1, 1, totalRow, headers.Length);

        summary.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        summary.PageSetup.PagesWide = 1;
        summary.PageSetup.PagesTall = 0;
        summary.PageSetup.SetRowsToRepeatAtTop(1, 3);
        summary.PageSetup.PrintAreas.Add(1, 1, summaryRow, 3);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return CreateDocument(
            stream.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            quote,
            "xlsx");
    }

    public BurglaryGeneratedDocument CreateWord(BurglaryQuotationResponse quote)
    {
        var builder = new StringBuilder(
            """
            <html><head><meta charset="utf-8"/><style>
            @page{size:A4 landscape;margin:0.45in}
            body{font-family:Arial,sans-serif;color:#10184f;font-size:11px}
            h1{color:#0a278d;font-size:18px;text-align:center}
            h2{color:#2a6ab1;font-size:15px;margin:18px 0 8px}
            table{width:100%;border-collapse:collapse;table-layout:fixed;margin-bottom:16px}
            td,th{border:1px solid #aebbd0;padding:5px;text-align:left;vertical-align:top;word-wrap:break-word;overflow-wrap:anywhere}
            th{background:#d7e6f4;color:#10184f}
            table.clauses{table-layout:fixed}
            table.clauses th:first-child,table.clauses td:first-child{width:65%}
            table.clauses th:last-child,table.clauses td:last-child{width:35%}
            table.location-table{font-size:8px;line-height:1.15}
            table.location-table th,table.location-table td{padding:4px;vertical-align:middle}
            table.location-table th{font-weight:bold;text-align:center}
            table.location-table td.amount{text-align:right;white-space:nowrap}
            table.location-table tbody tr:nth-child(even){background:#f7f9fc}
            table.location-table tfoot th{background:#e6eef9;font-weight:bold}
            </style></head><body><h1>BURGLARY INSURANCE QUOTATION</h1>
            """);
        var textSections = GetTextSections(quote);
        for (var index = 0; index < textSections.Count; index++)
        {
            var (title, rows) = textSections[index];
            var sectionNumber = index == 0 ? 1 : index + 2;
            builder.Append("<h2>").Append(sectionNumber).Append(". ").Append(Encode(title))
                .Append("</h2>");
            if (title.Equals("CLAUSES", StringComparison.OrdinalIgnoreCase))
            {
                AppendWordClauses(builder, quote);
                continue;
            }

            builder.Append("<table><tbody>");
            foreach (var (label, value) in rows)
                builder.Append("<tr><th>").Append(Encode(label)).Append("</th><td>")
                    .Append(Encode(value)).Append("</td></tr>");
            builder.Append("</tbody></table>");
            if (index == 0)
                AppendWordLocations(builder, quote);
        }
        builder.Append("</body></html>");

        return CreateDocument(
            Encoding.UTF8.GetBytes(builder.ToString()),
            "application/msword",
            quote,
            "doc");
    }

    private static void AppendWordClauses(StringBuilder builder, BurglaryQuotationResponse quote)
    {
        builder.Append("<table class=\"clauses\"><thead><tr><th></th><th>Input</th></tr></thead><tbody>");
        if (quote.Clauses.Count == 0)
        {
            builder.Append("<tr><td colspan=\"2\">No clauses are selected for this quotation.</td></tr>");
        }
        else
        {
            foreach (var clause in quote.Clauses)
                builder.Append("<tr><td>").Append(Encode(clause.Name)).Append("</td><td>")
                    .Append(Encode(clause.Value)).Append("</td></tr>");
        }
        builder.Append("</tbody></table>");
    }

    private static void AppendWordLocations(StringBuilder builder, BurglaryQuotationResponse quote)
    {
        builder.Append("<h2>2. LOCATION-WISE SUM INSURED</h2><table class=\"location-table\"><colgroup>");
        foreach (var width in new[] { "6%", "13%", "12%", "17%", "9%", "9%", "9%", "9%", "16%" })
            builder.Append("<col style=\"width:").Append(width).Append("\"/>");
        builder.Append("</colgroup><thead><tr>");
        foreach (var header in GetLocationHeaders())
            builder.Append("<th scope=\"col\">").Append(Encode(header)).Append("</th>");
        builder.Append("</tr></thead><tbody>");
        foreach (var location in quote.Locations)
        {
            builder.Append("<tr>");
            var values = GetLocationValues(location);
            for (var index = 0; index < values.Length; index++)
            {
                var value = values[index] is decimal amount
                    ? FormatAmount(amount)
                    : Convert.ToString(values[index], CultureInfo.InvariantCulture) ?? "";
                builder.Append(index >= 4 ? "<td class=\"amount\">" : "<td>")
                    .Append(Encode(value)).Append("</td>");
            }
            builder.Append("</tr>");
        }
        builder.Append("</tbody><tfoot><tr><th colspan=\"4\">TOTAL</th>");
        foreach (var key in ComponentKeys)
        {
            var amount = quote.Locations.SelectMany(location => location.Components)
                .Where(component => component.Enabled &&
                    component.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                .Sum(component => component.Amount);
            builder.Append("<th class=\"amount\">").Append(FormatAmount(amount)).Append("</th>");
        }
        builder.Append("<th class=\"amount\">").Append(FormatAmount(quote.Locations.Sum(location => location.SumInsured)))
            .Append("</th></tr></tfoot></table>");
    }

    public BurglaryGeneratedDocument CreatePdf(BurglaryQuotationResponse quote)
    {
        var document = new Document();
        document.Info.Title = $"Burglary Quotation {quote.QuoteNumber}";
        var normal = document.Styles[StyleNames.Normal]
            ?? throw new InvalidOperationException("The PDF document's normal text style is unavailable.");
        normal.Font.Name = "Arial";
        normal.Font.Size = 9;
        normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(3);

        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.Orientation = Orientation.Landscape;
        section.PageSetup.LeftMargin = Unit.FromPoint(28);
        section.PageSetup.RightMargin = Unit.FromPoint(28);
        section.PageSetup.TopMargin = Unit.FromPoint(32);
        section.PageSetup.BottomMargin = Unit.FromPoint(32);
        var documentTitle = section.AddParagraph("BURGLARY INSURANCE QUOTATION");
        documentTitle.Format.Font.Size = 16;
        documentTitle.Format.Font.Bold = true;
        documentTitle.Format.Font.Color = Color.FromRgb(10, 39, 141);
        documentTitle.Format.Alignment = ParagraphAlignment.Center;
        documentTitle.Format.SpaceAfter = Unit.FromPoint(10);

        var textSections = GetTextSections(quote);
        for (var index = 0; index < textSections.Count; index++)
        {
            var (title, rows) = textSections[index];
            var sectionNumber = index == 0 ? 1 : index + 2;
            AddPdfHeading(section, $"{sectionNumber}. {title}");
            var detailTable = section.AddTable();
            StylePdfTable(detailTable);
            detailTable.AddColumn(Unit.FromCentimeter(7));
            detailTable.AddColumn(Unit.FromCentimeter(20));
            for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
            {
                var (label, value) = rows[rowIndex];
                var row = detailTable.AddRow();
                row.TopPadding = Unit.FromPoint(4);
                row.BottomPadding = Unit.FromPoint(4);
                if (rowIndex % 2 == 1)
                    row.Cells[1].Shading.Color = Color.FromRgb(248, 250, 253);
                row.Cells[0].Shading.Color = Color.FromRgb(243, 247, 253);
                row.Cells[0].Format.Font.Color = Color.FromRgb(10, 39, 141);
                row.Cells[0].Format.Font.Bold = true;
                row.Cells[0].AddParagraph(label);
                row.Cells[1].AddParagraph(value);
            }
            if (index == 0)
                AddPdfLocationTable(section, quote);
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream);
        return CreateDocument(stream.ToArray(), "application/pdf", quote, "pdf");
    }

    private static void AddPdfLocationTable(Section section, BurglaryQuotationResponse quote)
    {
        AddPdfHeading(section, "2. LOCATION-WISE SUM INSURED");
        var headers = GetLocationHeaders();
        var locationTable = section.AddTable();
        StylePdfTable(locationTable);
        locationTable.Borders.Color = Color.FromRgb(203, 213, 225);
        var widths = new[] { 1.1, 3.0, 3.0, 6.0, 2.2, 2.2, 2.2, 2.2, 4.3 };
        foreach (var width in widths)
            locationTable.AddColumn(Unit.FromCentimeter(width));
        var headerRow = locationTable.AddRow();
        headerRow.HeadingFormat = true;
        headerRow.Format.Font.Bold = true;
        headerRow.Format.Font.Color = Colors.White;
        headerRow.Format.Font.Size = 7.5;
        headerRow.Shading.Color = Color.FromRgb(6, 56, 189);
        headerRow.Format.Alignment = ParagraphAlignment.Center;
        headerRow.TopPadding = Unit.FromPoint(6);
        headerRow.BottomPadding = Unit.FromPoint(6);
        foreach (var (header, index) in headers.Select((value, index) => (value, index)))
        {
            var paragraph = headerRow.Cells[index].AddParagraph(header);
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            headerRow.Cells[index].VerticalAlignment = VerticalAlignment.Center;
        }
        for (var locationIndex = 0; locationIndex < quote.Locations.Count; locationIndex++)
        {
            var location = quote.Locations[locationIndex];
            var row = locationTable.AddRow();
            row.Format.Font.Size = 8;
            row.TopPadding = Unit.FromPoint(5);
            row.BottomPadding = Unit.FromPoint(5);
            if (locationIndex % 2 == 1)
                row.Shading.Color = Color.FromRgb(248, 250, 253);
            var values = GetLocationValues(location);
            for (var index = 0; index < values.Length; index++)
            {
                var text = values[index] is decimal amount
                    ? FormatAmount(amount)
                    : Convert.ToString(values[index], CultureInfo.InvariantCulture) ?? "";
                var paragraph = row.Cells[index].AddParagraph(text);
                paragraph.Format.Alignment = index == 0
                    ? ParagraphAlignment.Center
                    : index >= 4 ? ParagraphAlignment.Right : ParagraphAlignment.Left;
                row.Cells[index].VerticalAlignment = VerticalAlignment.Center;
            }
        }

        var totalRow = locationTable.AddRow();
        totalRow.TopPadding = Unit.FromPoint(6);
        totalRow.BottomPadding = Unit.FromPoint(6);
        totalRow.Format.Font.Bold = true;
        totalRow.Format.Font.Color = Color.FromRgb(10, 39, 141);
        totalRow.Shading.Color = Color.FromRgb(230, 238, 250);
        totalRow.Cells[0].MergeRight = 3;
        totalRow.Cells[0].AddParagraph("TOTAL");
        foreach (var (key, index) in ComponentKeys.Select((key, index) => (key, index)))
        {
            var amount = quote.Locations.SelectMany(location => location.Components)
                .Where(component => component.Enabled &&
                    component.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                .Sum(component => component.Amount);
            var amountCell = totalRow.Cells[4 + index];
            amountCell.AddParagraph(FormatAmount(amount)).Format.Alignment = ParagraphAlignment.Right;
        }
        totalRow.Cells[8].AddParagraph(FormatAmount(
            quote.Locations.Sum(location => location.SumInsured))).Format.Alignment = ParagraphAlignment.Right;
    }

    private static IReadOnlyList<(string Title, IReadOnlyList<(string Label, string Value)> Rows)>
        GetTextSections(BurglaryQuotationResponse quote)
    {
        var clauses = quote.Clauses.Select((clause, index) =>
            (Label: (index + 1).ToString(CultureInfo.InvariantCulture),
             Value: string.IsNullOrWhiteSpace(clause.Value)
                 ? clause.Name
                 : $"{clause.Name}: {clause.Value}")).ToArray();
        var conditions = quote.Conditions.Select((condition, index) =>
            (Label: (index + 1).ToString(CultureInfo.InvariantCulture), Value: condition.Text)).ToArray();
        var excesses = new List<(string Label, string Value)>();
        if (quote.NormalExcessEnabled)
            excesses.Add(("Normal Excess", quote.NormalExcess));
        if (quote.TheftExcessEnabled)
            excesses.Add(("Theft Excess", quote.TheftExcess));
        var hypothecations = quote.Hypothecations.Select((item, index) =>
            (Label: (index + 1).ToString(CultureInfo.InvariantCulture), Value: item.Text)).ToArray();

        IReadOnlyList<(string Label, string Value)> rfqRows =
        [
            ("Quote Number", quote.QuoteNumber),
            ("Listed Entity", quote.EntityName),
            ("Name of Insured", quote.InsuredName),
            ("Insurance Company", quote.InsuranceCompanyName),
            ("Policy Period", $"{quote.InceptionDate:dd-MM-yyyy} to {quote.ExpiryDate:dd-MM-yyyy}"),
            ("Occupancy", quote.Occupancy),
            ("Sum Insured (Rs.)", FormatAmount(quote.SumInsured)),
            ("Premium Payable", FormatAmount(quote.PremiumPayable))
        ];
        return
        [
            ("RFQ-BURGLARY", rfqRows),
            ("EXCESS / DEDUCTIBLE", ToRowsOrPlaceholder(excesses, "No excess or deductible is recorded for this quotation.")),
            ("CLAUSES", ToRowsOrPlaceholder(clauses, "No clauses are selected for this quotation.")),
            ("CONDITIONS", ToRowsOrPlaceholder(conditions, "No conditions are recorded for this quotation.")),
            ("HYPOTHECATION", ToRowsOrPlaceholder(hypothecations, "No hypothecation is recorded for this quotation.")),
            ("NOTES", [( "Notes", string.IsNullOrWhiteSpace(quote.Notes) ? "No notes recorded." : quote.Notes)])
        ];
    }

    private static IReadOnlyList<(string Label, string Value)> ToRowsOrPlaceholder(
        IReadOnlyList<(string Label, string Value)> rows,
        string placeholder)
        => rows.Count == 0 ? [("", placeholder)] : rows;

    private static string[] GetLocationHeaders() =>
    [
        "Location No.", "Company", "Premises", "Address",
        "P&M (Rs.)", "Stock (Rs.)", "Contents (Rs.)", "Other (Rs.)",
        "Total Sum Insured (Rs.)"
    ];

    private static object[] GetLocationValues(BurglaryLocationResponse location)
    {
        var values = new List<object>
        {
            location.LocationNumber,
            location.CompanyName,
            location.PremisesName,
            location.Address
        };
        foreach (var key in ComponentKeys)
        {
            var component = location.Components.FirstOrDefault(item =>
                item.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            values.Add(component?.Enabled == true ? component.Amount : 0m);
        }
        values.Add(location.SumInsured);
        return values.ToArray();
    }

    private static string FormatAmount(decimal value) =>
        value.ToString("#,##0.00", CultureInfo.InvariantCulture);

    private static double GetLocationRowHeight(IReadOnlyList<object> values)
    {
        var textColumnWidths = new[] { 12, 30, 28, 42 };
        var lineCount = 1;
        for (var index = 0; index < textColumnWidths.Length; index++)
        {
            var value = Convert.ToString(values[index], CultureInfo.InvariantCulture) ?? "";
            lineCount = Math.Max(lineCount, GetWrappedLineCount(value, textColumnWidths[index]));
        }

        return Math.Max(22, lineCount * 15 + 8);
    }

    private static int GetWrappedLineCount(string value, int charactersPerLine)
    {
        var lineCount = 0;
        foreach (var paragraph in value.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var currentLineLength = 0;
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (word.Length > charactersPerLine)
                {
                    if (currentLineLength > 0)
                    {
                        lineCount++;
                        currentLineLength = 0;
                    }

                    lineCount += word.Length / charactersPerLine;
                    currentLineLength = word.Length % charactersPerLine;
                    continue;
                }

                if (currentLineLength > 0 && currentLineLength + word.Length + 1 > charactersPerLine)
                {
                    lineCount++;
                    currentLineLength = word.Length;
                }
                else
                {
                    currentLineLength += word.Length + (currentLineLength > 0 ? 1 : 0);
                }
            }

            if (currentLineLength > 0 || paragraph.Length == 0)
                lineCount++;
        }

        return Math.Max(1, lineCount);
    }

    private static void SetExcelRow(IXLWorksheet sheet, int row, IReadOnlyList<string> values, bool header)
    {
        for (var index = 0; index < values.Count; index++)
            sheet.Cell(row, index + 1).Value = values[index];
        if (header)
        {
            var range = sheet.Range(row, 1, row, values.Count);
            StyleHeader(range);
            range.Style.Font.FontColor = XLColor.Black;
            foreach (var cell in range.Cells())
            {
                cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.OutsideBorderColor = BorderColor;
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            }
        }
    }

    private static void InitializeExcelSheet(IXLWorksheet sheet)
    {
        sheet.ShowGridLines = false;
        sheet.Style.Font.FontName = "Arial";
        sheet.Style.Font.FontSize = 10;
        sheet.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        sheet.Style.Alignment.WrapText = true;
    }

    private static void StyleExcelTitle(IXLRange range)
    {
        range.Style.Fill.BackgroundColor = HeaderColor;
        range.Style.Font.Bold = true;
        range.Style.Font.FontSize = 12;
        range.Style.Font.FontColor = XLColor.Black;
        range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Alignment.WrapText = true;
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
    }

    private static void AddExcelSectionTitle(IXLWorksheet sheet, int row, string title)
    {
        var heading = sheet.Range(row, 1, row, 3);
        heading.Merge();
        sheet.Cell(row, 1).Value = title;
        heading.Style.Fill.BackgroundColor = HeaderColor;
        heading.Style.Font.Bold = true;
        heading.Style.Font.FontSize = 10;
        heading.Style.Font.FontColor = XLColor.Black;
        heading.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        heading.Style.Alignment.Indent = 1;
        heading.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        heading.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        sheet.Row(row).Height = 22;
    }

    private static int AddExcelDetailRowsOrPlaceholder(
        IXLWorksheet sheet,
        int row,
        ref int detailNumber,
        IReadOnlyList<(string Label, string Value)> rows,
        string placeholder)
    {
        if (rows.Count == 0)
        {
            AddExcelDetailRow(sheet, row++, detailNumber++, "", placeholder);
            return row;
        }

        foreach (var (label, value) in rows)
            AddExcelDetailRow(sheet, row++, detailNumber++, label, value);
        return row;
    }

    private static void AddExcelDetailRow(
        IXLWorksheet sheet,
        int row,
        int? number,
        string label,
        string value)
    {
        sheet.Cell(row, 1).Value = number?.ToString(CultureInfo.InvariantCulture) ?? "";
        StyleExcelBodyCell(sheet.Cell(row, 1), row % 2 == 0);
        sheet.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        if (string.IsNullOrWhiteSpace(label))
        {
            var valueRange = sheet.Range(row, 2, row, 3);
            valueRange.Merge();
            sheet.Cell(row, 2).Value = value;
            valueRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            valueRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            valueRange.Style.Alignment.WrapText = true;
            valueRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            valueRange.Style.Border.OutsideBorderColor = BorderColor;
            if (row % 2 == 0)
                valueRange.Style.Fill.BackgroundColor = AlternateRowColor;
            sheet.Row(row).Height = GetWrappedRowHeight(value, 92);
            return;
        }

        sheet.Cell(row, 2).Value = label;
        sheet.Cell(row, 3).Value = value;
        StyleExcelBodyCell(sheet.Cell(row, 2), row % 2 == 0, bold: true);
        StyleExcelBodyCell(sheet.Cell(row, 3), row % 2 == 0);
        sheet.Cell(row, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        sheet.Cell(row, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        sheet.Row(row).AdjustToContents(1, 3);
    }

    private static double GetWrappedRowHeight(string value, int charactersPerLine)
    {
        var lineCount = value
            .Split('\n')
            .Sum(line => Math.Max(1, (int)Math.Ceiling(line.Length / (double)charactersPerLine)));
        return Math.Max(20, lineCount * 15 + 6);
    }

    private static void StyleExcelBodyCell(IXLCell cell, bool alternate, bool bold = false)
    {
        cell.Style.Font.Bold = bold;
        if (alternate)
            cell.Style.Fill.BackgroundColor = AlternateRowColor;
        cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        cell.Style.Alignment.WrapText = true;
        cell.Style.Border.OutsideBorderColor = BorderColor;
        cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        cell.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
    }

    private static void SetExcelCell(IXLCell cell, object value)
    {
        switch (value)
        {
            case int integer:
                cell.Value = integer;
                break;
            case decimal amount:
                cell.Value = amount;
                break;
            default:
                cell.Value = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
                break;
        }
    }

    private static void StyleHeader(IXLRange range)
    {
        range.Style.Font.Bold = true;
        range.Style.Fill.BackgroundColor = HeaderColor;
        range.Style.Alignment.WrapText = true;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.OutsideBorderColor = BorderColor;
    }

    private static void AddPdfHeading(Section section, string text)
    {
        var heading = section.AddParagraph(text);
        heading.Format.Font.Size = 11;
        heading.Format.Font.Bold = true;
        heading.Format.Font.Color = Color.FromRgb(6, 56, 189);
        heading.Format.SpaceBefore = Unit.FromPoint(10);
        heading.Format.SpaceAfter = Unit.FromPoint(5);
        heading.Format.KeepWithNext = true;
    }

    private static void StylePdfTable(Table table)
    {
        table.Borders.Color = Color.FromRgb(203, 213, 225);
        table.Borders.Width = Unit.FromPoint(0.5);
        table.LeftPadding = Unit.FromPoint(5);
        table.RightPadding = Unit.FromPoint(5);
        table.TopPadding = Unit.FromPoint(5);
        table.BottomPadding = Unit.FromPoint(5);
        table.Format.SpaceAfter = Unit.FromPoint(5);
        table.Rows.LeftIndent = Unit.Zero;
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private static BurglaryGeneratedDocument CreateDocument(
        byte[] content,
        string contentType,
        BurglaryQuotationResponse quote,
        string extension)
    {
        var safeQuoteNumber = new string(quote.QuoteNumber
            .Where(character => char.IsLetterOrDigit(character) || character is '-' or '_')
            .ToArray());
        var fileName = $"Burglary_Quotation_{(safeQuoteNumber.Length == 0 ? quote.QuoteId : safeQuoteNumber)}.{extension}";
        return new BurglaryGeneratedDocument(content, contentType, fileName);
    }
}
