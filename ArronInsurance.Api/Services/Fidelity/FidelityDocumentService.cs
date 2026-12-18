using System.Globalization;
using System.Net;
using System.Text;
using ArronInsurance.Api.DTOs.Fidelity;
using ClosedXML.Excel;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace ArronInsurance.Api.Services.Fidelity;

public sealed class FidelityDocumentService
{
    private const string ExcelContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public FidelityGeneratedFile Create(
        FidelityQuotationDetails quote,
        string insuranceCompanyName,
        string format)
        => format.Trim().ToLowerInvariant() switch
        {
            "xlsx" => CreateExcel(quote),
            "doc" => CreateWord(quote, insuranceCompanyName),
            "pdf" => CreatePdf(quote, insuranceCompanyName),
            _ => throw new ArgumentException("Format must be xlsx, doc, or pdf.")
        };

    private static FidelityGeneratedFile CreateExcel(
        FidelityQuotationDetails quote)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Fidelity RFQ");
        worksheet.Column(1).Width = 38;
        worksheet.Column(2).Width = 58;
        worksheet.Column(3).Width = 18;

        worksheet.Cell(1, 1).Value = "ARRON INSURANCE BROKERS PVT LTD";
        worksheet.Range(1, 1, 1, 3).Merge();
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        worksheet.Range(1, 1, 1, 3).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");

        worksheet.Cell(2, 1).Value = "Quote Slip - Fidelity Guarantee Insurance Policy";
        worksheet.Range(2, 1, 2, 3).Merge();
        worksheet.Cell(2, 1).Style.Font.Bold = true;
        worksheet.Cell(2, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        worksheet.Range(2, 1, 2, 3).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");

        worksheet.Cell(3, 1).Value = "Particulars";
        worksheet.Cell(3, 2).Value = "Description";
        worksheet.Cell(3, 3).Value = "Sum Insured";
        var columnHeader = worksheet.Range(3, 1, 3, 3);
        columnHeader.Style.Font.Bold = true;
        columnHeader.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        columnHeader.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");

        var currentRow = 4;
        WriteExcelDescriptionRow(worksheet, currentRow++, "Name of the Insured", DisplayValue(quote.InsuredName));
        WriteExcelDescriptionRow(worksheet, currentRow++, "Location To Be Covered", DisplayValue(quote.CoveredLocation));
        WriteExcelDescriptionRow(
            worksheet,
            currentRow++,
            "Previous Policy No.",
            DisplayValue(string.IsNullOrWhiteSpace(quote.PreviousPolicyNumber)
                ? "Fresh Policy"
                : quote.PreviousPolicyNumber));
        WriteExcelDescriptionRow(
            worksheet,
            currentRow++,
            "Policy Period",
            FormatPolicyPeriod(quote.InceptionDate, quote.ExpiryDate));
        WriteExcelDescriptionRow(worksheet, currentRow++, "Type of Policy", DisplayValue(quote.PolicyType));
        worksheet.Row(currentRow++).Height = 10;
        WriteExcelDescriptionRow(
            worksheet,
            currentRow++,
            "Category Of Employee to Be Covered",
            DisplayValue(quote.EmployeeCategory));
        worksheet.Row(currentRow++).Height = 10;
        worksheet.Range(4, 3, 11, 3).Merge();
        WriteExcelAmountRow(
            worksheet,
            currentRow++,
            "Number of Employees",
            quote.EmployeeCount,
            "#,##,##0");
        WriteExcelAmountRow(
            worksheet,
            currentRow++,
            "Per Person Sum Insured",
            quote.PerPersonSumInsured,
            "#,##,##0.##");
        WriteExcelAmountRow(
            worksheet,
            currentRow++,
            "Total Sum Insured",
            quote.TotalSumInsured,
            "#,##,##0",
            formula: "=C12*C13");
        worksheet.Row(currentRow++).Height = 10;

        worksheet.Range(currentRow, 1, currentRow, 3).Merge();
        worksheet.Cell(currentRow, 1).Value = "Premium Calculation";
        worksheet.Cell(currentRow, 1).Style.Font.Bold = true;
        worksheet.Range(currentRow, 1, currentRow, 3).Style.Fill.BackgroundColor =
            XLColor.FromHtml("#D9EAF7");
        currentRow++;
        WriteExcelPremiumRow(
            worksheet,
            currentRow++,
            "Basic Premium",
            quote.BasicPremiumRate,
            "0.0###",
            quote.BasicPremium,
            "#,##,##0.##",
            "=C14*B17/1000");
        WriteExcelPremiumRow(
            worksheet,
            currentRow++,
            "Less : Discount",
            quote.DiscountRate / 100,
            "0.##%",
            quote.DiscountAmount,
            "#,##,##0.##",
            "=C17*B18");
        WriteExcelPremiumRow(
            worksheet,
            currentRow++,
            "Gross Premium",
            quote.BasicPremiumRate * (100 - quote.DiscountRate) / 100,
            "0.000",
            quote.GrossPremium,
            "#,##,##0.##",
            "=C17-C18");
        WriteExcelPremiumRow(
            worksheet,
            currentRow++,
            "Add:GST",
            quote.GstRate / 100,
            "0.00%",
            quote.GstAmount,
            "#,##,##0.##",
            "=C19*B20");
        WriteExcelPremiumRow(
            worksheet,
            currentRow++,
            "Net Payable Premium",
            null,
            null,
            quote.NetPayablePremium,
            "#,##,##0.##",
            "=C19+C20",
            bold: true);
        WriteExcelDescriptionRow(worksheet, currentRow, "Excess", DisplayValue(quote.Excess));

        var lastRow = currentRow;
        var content = worksheet.Range(1, 1, lastRow, 3);
        content.Style.Font.FontName = "Arial";
        content.Style.Font.FontSize = 10;
        content.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        content.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        content.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        content.Style.Border.OutsideBorderColor = XLColor.Black;
        content.Style.Border.InsideBorderColor = XLColor.Black;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Range(4, 1, lastRow, 3).Style.Alignment.WrapText = true;
        worksheet.Rows(1, lastRow).AdjustToContents();
        worksheet.Row(1).Height = 21;
        worksheet.Row(2).Height = 20;
        worksheet.Row(3).Height = 24;
        worksheet.Row(16).Height = 23;
        worksheet.Range(4, 3, lastRow, 3).Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Right;
        worksheet.Cell(14, 1).Style.Font.Bold = true;
        worksheet.Cell(14, 3).Style.Font.Bold = true;
        worksheet.Cell(16, 1).Style.Font.Bold = true;
        worksheet.Cell(21, 1).Style.Font.Bold = true;
        worksheet.Cell(21, 3).Style.Font.Bold = true;
        worksheet.SheetView.ZoomScale = 90;
        worksheet.PageSetup.PagesWide = 1;
        worksheet.PageSetup.PrintAreas.Add(1, 1, lastRow, 3);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new FidelityGeneratedFile(
            stream.ToArray(), ExcelContentType, BuildFileName(quote, "xlsx"));
    }

    private static void WriteExcelDescriptionRow(
        IXLWorksheet worksheet,
        int row,
        string particulars,
        string description)
    {
        worksheet.Cell(row, 1).Value = particulars;
        worksheet.Cell(row, 2).Value = description;
    }

    private static void WriteExcelAmountRow(
        IXLWorksheet worksheet,
        int row,
        string particulars,
        decimal amount,
        string numberFormat,
        string? formula = null)
    {
        worksheet.Cell(row, 1).Value = particulars;
        worksheet.Cell(row, 3).Value = amount;
        worksheet.Cell(row, 3).Style.NumberFormat.Format = numberFormat;
        if (formula is not null)
            worksheet.Cell(row, 3).FormulaA1 = formula;
    }

    private static void WriteExcelPremiumRow(
        IXLWorksheet worksheet,
        int row,
        string particulars,
        decimal? rate,
        string? rateFormat,
        decimal amount,
        string amountFormat,
        string formula,
        bool bold = false)
    {
        worksheet.Cell(row, 1).Value = particulars;
        if (rate.HasValue)
        {
            worksheet.Cell(row, 2).Value = rate.Value;
            worksheet.Cell(row, 2).Style.NumberFormat.Format = rateFormat ?? "0.####";
        }
        worksheet.Cell(row, 3).Value = amount;
        worksheet.Cell(row, 3).Style.NumberFormat.Format = amountFormat;
        worksheet.Cell(row, 3).FormulaA1 = formula;
        worksheet.Range(row, 1, row, 3).Style.Font.Bold = bold;
    }

    private static FidelityGeneratedFile CreateWord(
        FidelityQuotationDetails quote,
        string insuranceCompanyName)
    {
        var sections = BuildSections(quote, insuranceCompanyName);
        var builder = new StringBuilder("""
            <html xmlns:o="urn:schemas-microsoft-com:office:office"
                  xmlns:w="urn:schemas-microsoft-com:office:word"
                  xmlns="http://www.w3.org/TR/REC-html40">
            <head><meta charset="utf-8"/><style>
            body{font-family:Arial,Helvetica,sans-serif;color:#10184f;font-size:10pt}
            h1{color:#0637b8;font-size:18pt;margin:0 0 14pt}
            table{width:100%;border-collapse:collapse;table-layout:fixed}
            .section-heading{margin:16pt 0 0}
            .section-heading td{height:30pt;border:1px solid #dce4f3;padding:6pt}
            .section-number{width:30pt;background:#073bc2!important;color:#fff;text-align:center;font-weight:bold}
            .section-title{color:#0738b7;font-weight:bold;font-size:11pt}
            .data-row td{border:1px solid #e1e6ef;padding:8pt;vertical-align:top}
            .row-number{width:34pt;text-align:center}
            .row-label{width:190pt;font-weight:bold}
            .row-value{white-space:pre-wrap;overflow-wrap:anywhere}
            </style></head><body>
            <h1>FIDELITY GUARANTEE INSURANCE POLICY RFQ</h1>
            """);

        for (var sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
        {
            var section = sections[sectionIndex];
            builder.Append("<table class=\"section-heading\"><tr><td class=\"section-number\">")
                .Append(sectionIndex + 1)
                .Append("</td><td class=\"section-title\">")
                .Append(WebUtility.HtmlEncode(section.Heading))
                .Append("</td></tr></table><table>");
            for (var itemIndex = 0; itemIndex < section.Rows.Count; itemIndex++)
            {
                var (label, value) = section.Rows[itemIndex];
                builder.Append("<tr class=\"data-row\"><td class=\"row-number\">")
                    .Append(itemIndex + 1)
                    .Append("</td><td class=\"row-label\">")
                    .Append(WebUtility.HtmlEncode(label))
                    .Append("</td><td class=\"row-value\">")
                    .Append(EncodeLines(value))
                    .Append("</td></tr>");
            }
            builder.Append("</table>");
        }

        builder.Append("</body></html>");
        return new FidelityGeneratedFile(
            Encoding.UTF8.GetBytes(builder.ToString()),
            "application/msword",
            BuildFileName(quote, "doc"));
    }

    private static FidelityGeneratedFile CreatePdf(
        FidelityQuotationDetails quote,
        string insuranceCompanyName)
    {
        var document = new Document();
        document.Info.Title = $"Fidelity Guarantee RFQ {quote.QuoteNumber}";
        var normalStyle = document.Styles[StyleNames.Normal]
            ?? throw new InvalidOperationException("The PDF document's normal text style is unavailable.");
        normalStyle.Font.Name = "Arial";
        normalStyle.Font.Size = 9;
        normalStyle.ParagraphFormat.SpaceAfter = Unit.FromPoint(4);

        var page = document.AddSection();
        page.PageSetup.PageFormat = PageFormat.A4;
        page.PageSetup.LeftMargin = Unit.FromPoint(42);
        page.PageSetup.RightMargin = Unit.FromPoint(42);
        var title = page.AddParagraph("FIDELITY GUARANTEE INSURANCE POLICY RFQ");
        title.Format.Font.Size = 17;
        title.Format.Font.Bold = true;
        title.Format.Font.Color = Color.FromRgb(6, 55, 184);
        title.Format.SpaceAfter = Unit.FromPoint(12);

        var sections = BuildSections(quote, insuranceCompanyName);
        for (var sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
        {
            if (sectionIndex > 0)
                AddPdfSectionSpacer(page);
            AddPdfSection(page, sectionIndex + 1, sections[sectionIndex]);
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, closeStream: false);
        return new FidelityGeneratedFile(
            stream.ToArray(), "application/pdf", BuildFileName(quote, "pdf"));
    }

    private static void AddPdfSection(Section page, int number, SlipSection section)
    {
        var headingTable = page.AddTable();
        headingTable.Borders.Color = Color.FromRgb(220, 228, 243);
        headingTable.Borders.Width = 0.5;
        headingTable.Format.SpaceBefore = Unit.FromPoint(8);
        headingTable.TopPadding = Unit.FromPoint(5);
        headingTable.BottomPadding = Unit.FromPoint(5);
        headingTable.AddColumn(Unit.FromCentimeter(0.9));
        headingTable.AddColumn(Unit.FromCentimeter(17.1));
        var headingRow = headingTable.AddRow();
        headingRow.Cells[0].Shading.Color = Color.FromRgb(7, 59, 194);
        headingRow.Cells[0].Borders.Color = Color.FromRgb(7, 59, 194);
        headingRow.Cells[0].Format.Font.Color = Colors.White;
        headingRow.Cells[0].Format.Font.Bold = true;
        headingRow.Cells[0].Format.Alignment = ParagraphAlignment.Center;
        headingRow.Cells[0].VerticalAlignment = VerticalAlignment.Center;
        var sectionNumber = headingRow.Cells[0].AddParagraph(number.ToString(CultureInfo.InvariantCulture));
        sectionNumber.Format.SpaceBefore = Unit.FromPoint(0);
        sectionNumber.Format.SpaceAfter = Unit.FromPoint(0);
        headingRow.Cells[1].Shading.Color = Color.FromRgb(243, 247, 253);
        var sectionTitle = headingRow.Cells[1].AddParagraph(section.Heading);
        sectionTitle.Format.Font.Bold = true;
        sectionTitle.Format.Font.Color = Color.FromRgb(7, 56, 183);
        sectionTitle.Format.SpaceBefore = Unit.FromPoint(0);
        sectionTitle.Format.SpaceAfter = Unit.FromPoint(0);
        headingRow.Cells[1].VerticalAlignment = VerticalAlignment.Center;

        var table = page.AddTable();
        table.Borders.Color = Color.FromRgb(225, 230, 239);
        table.Borders.Width = 0.5;
        table.TopPadding = Unit.FromPoint(6);
        table.BottomPadding = Unit.FromPoint(6);
        table.AddColumn(Unit.FromCentimeter(0.9));
        table.AddColumn(Unit.FromCentimeter(5.1));
        table.AddColumn(Unit.FromCentimeter(12.0));
        for (var rowIndex = 0; rowIndex < section.Rows.Count; rowIndex++)
        {
            var (label, value) = section.Rows[rowIndex];
            var row = table.AddRow();
            row.Cells[0].VerticalAlignment = VerticalAlignment.Center;
            row.Cells[1].VerticalAlignment = VerticalAlignment.Center;
            row.Cells[2].VerticalAlignment = VerticalAlignment.Center;
            row.Cells[0].Format.Alignment = ParagraphAlignment.Center;
            row.Cells[0].AddParagraph((rowIndex + 1).ToString(CultureInfo.InvariantCulture));
            row.Cells[1].Format.Font.Bold = true;
            row.Cells[1].AddParagraph(label);
            row.Cells[2].AddParagraph(value);
        }
    }

    private static void AddPdfSectionSpacer(Section page)
    {
        var spacer = page.AddParagraph(" ");
        spacer.Format.Font.Size = 1;
        spacer.Format.SpaceBefore = Unit.FromPoint(0);
        spacer.Format.SpaceAfter = Unit.FromPoint(4);
    }

    private static IReadOnlyList<SlipSection> BuildSections(
        FidelityQuotationDetails quote,
        string insuranceCompanyName)
    {
        var sections = new List<SlipSection>
        {
            new("CLIENT INFORMATION",
            [
                ("Quote Number", DisplayValue(quote.QuoteNumber)),
                ("Name of the Insured", DisplayValue(quote.InsuredName)),
                ("Insured Address", DisplayValue(quote.InsuredAddress)),
                ("Location to Be Covered", DisplayValue(quote.CoveredLocation)),
                ("Total Sum Insured", FormatCurrency(quote.TotalSumInsured)),
                ("Net Payable Premium", FormatCurrency(quote.NetPayablePremium))
            ]),
            new("POLICY DETAILS",
            [
                ("Insurance Company", DisplayValue(insuranceCompanyName)),
                ("Previous Policy Number", DisplayValue(quote.PreviousPolicyNumber)),
                ("Policy Period", $"{FormatDate(quote.InceptionDate)} to {FormatDate(quote.ExpiryDate)}"),
                ("Type of Policy", DisplayValue(quote.PolicyType)),
                ("Category of Employees to Be Covered", DisplayValue(quote.EmployeeCategory))
            ]),
            new("COVERAGE DETAILS",
            [
                ("Number of Employees", quote.EmployeeCount.ToString(CultureInfo.InvariantCulture)),
                ("Per Person Sum Insured", FormatCurrency(quote.PerPersonSumInsured)),
                ("Excess", DisplayValue(quote.Excess))
            ])
        };
        var notes = quote.Notes?.Trim();
        if (!string.IsNullOrEmpty(notes))
            sections.Add(new SlipSection("NOTES", [("Notes", notes)]));
        return sections;
    }

    private static string EncodeLines(string value)
        => WebUtility.HtmlEncode(value).Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\n", "<br/>", StringComparison.Ordinal);

    private static string DisplayValue(string? value)
        => string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();

    private static string FormatPolicyPeriod(DateOnly inceptionDate, DateOnly expiryDate)
    {
        var years = expiryDate.Year - inceptionDate.Year;
        if (years > 0 && inceptionDate.AddYears(years).AddDays(-1) == expiryDate)
            return $"{years} {(years == 1 ? "Year" : "Years")}";

        var months = (expiryDate.Year - inceptionDate.Year) * 12 +
            expiryDate.Month - inceptionDate.Month;
        if (months > 0 && inceptionDate.AddMonths(months).AddDays(-1) == expiryDate)
            return $"{months} {(months == 1 ? "Month" : "Months")}";

        return $"{FormatDate(inceptionDate)} to {FormatDate(expiryDate)}";
    }

    private static string FormatCurrency(decimal value)
        => value.ToString("#,##,##,##0.00", CultureInfo.GetCultureInfo("en-IN"));

    private static string FormatDate(DateOnly value)
        => value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string BuildFileName(FidelityQuotationDetails quote, string extension)
    {
        var safeNumber = string.Concat(quote.QuoteNumber.Select(character =>
            Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
        return $"Fidelity_{safeNumber}.{extension}";
    }

    private sealed record SlipSection(
        string Heading,
        IReadOnlyList<(string Label, string Value)> Rows);
}

public sealed record FidelityGeneratedFile(byte[] Content, string ContentType, string FileName);
