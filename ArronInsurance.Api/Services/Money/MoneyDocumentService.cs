using System.Globalization;
using System.Net;
using System.Text;
using ArronInsurance.Api.DTOs.Money;
using ClosedXML.Excel;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace ArronInsurance.Api.Services.Money;

public sealed class MoneyDocumentService
{
    private const string ExcelContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public MoneyGeneratedFile Create(
        MoneyQuotationDetails quote,
        string insuranceCompanyName,
        string format)
        => format.Trim().ToLowerInvariant() switch
        {
            "xlsx" => CreateExcel(quote, insuranceCompanyName),
            "doc" => CreateWord(quote, insuranceCompanyName),
            "pdf" => CreatePdf(quote, insuranceCompanyName),
            _ => throw new ArgumentException("Format must be xlsx, doc, or pdf.")
        };

    private static MoneyGeneratedFile CreateExcel(
        MoneyQuotationDetails quote,
        string insuranceCompanyName)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Money Quote Slip");
        worksheet.Column(1).Width = 36;
        worksheet.Column(2).Width = 70;
        worksheet.Column(3).Width = 20;

        worksheet.Cell(1, 1).Value = "ARRON INSURANCE BROKERS PVT LTD";
        worksheet.Range(1, 1, 1, 3).Merge();
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        worksheet.Range(1, 1, 1, 3).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");

        worksheet.Cell(2, 1).Value = "Money Insurance - Quotation Slip";
        worksheet.Range(2, 1, 2, 3).Merge();
        worksheet.Cell(2, 1).Style.Font.Bold = true;
        worksheet.Cell(2, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        worksheet.Range(2, 1, 2, 3).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");

        worksheet.Cell(3, 1).Value = "Particulars";
        worksheet.Cell(3, 2).Value = "Description / Rate";
        worksheet.Cell(3, 3).Value = "Sum Insured / Amount";
        var tableHeader = worksheet.Range(3, 1, 3, 3);
        tableHeader.Style.Font.Bold = true;
        tableHeader.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        tableHeader.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");

        var row = 4;
        WriteDescriptionRow(worksheet, row++, "Insurance Company", insuranceCompanyName);
        WriteDescriptionRow(worksheet, row++, "Quotation Number", quote.QuoteNumber);
        WriteDescriptionRow(worksheet, row++, "Name of the Insured", quote.InsuredName);
        WriteDescriptionRow(worksheet, row++, "Co-Insured", Display(quote.CoInsured));
        WriteDescriptionRow(worksheet, row++, "Address of the Insured", quote.InsuredAddress);
        WriteDescriptionRow(worksheet, row++, "Policy Period", FormatPolicyPeriod(quote.InceptionDate, quote.ExpiryDate));
        WriteDescriptionRow(worksheet, row++, "Nature of Work", quote.NatureOfWork);
        WriteDescriptionRow(worksheet, row++, "Tolls Covered", Display(quote.TollsCovered));
        WriteDescriptionRow(worksheet, row++, "Risk Location", Display(quote.RiskLocation));

        worksheet.Range(row, 1, row, 3).Merge();
        worksheet.Cell(row, 1).Value = "Coverage Details";
        StyleSectionHeading(worksheet.Range(row, 1, row, 3));
        row++;
        WriteExcelCoverageRow(worksheet, row++, "Single Day Cash Carrying Limit", quote.SingleDayAddress, quote.SingleDayLimit);
        var transitRow = row;
        WriteExcelCoverageRow(worksheet, row++, "Cash in Transit (Annual Limit)", quote.TransitAddress, quote.AnnualTransitLimit);
        var safeRow = row;
        WriteExcelCoverageRow(worksheet, row++, "Cash in Safe", quote.SafeAddress, quote.SafeLimit);
        var tillRow = row;
        WriteExcelCoverageRow(worksheet, row++, "Money in Till", quote.TillAddress, quote.TillLimit);
        WriteDescriptionRow(worksheet, row++, "Add on covers", Display(quote.AddOnCovers));

        worksheet.Range(row, 1, row, 3).Merge();
        worksheet.Cell(row, 1).Value = "Premium Calculation";
        StyleSectionHeading(worksheet.Range(row, 1, row, 3));
        row++;
        worksheet.Cell(row, 1).Value = "Particulars";
        worksheet.Cell(row, 2).Value = "Rate";
        worksheet.Cell(row, 3).Value = "Amount";
        var premiumHeader = worksheet.Range(row, 1, row, 3);
        premiumHeader.Style.Font.Bold = true;
        premiumHeader.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        premiumHeader.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");
        row++;
        var transitPremiumRow = row;
        WriteExcelPremiumRow(worksheet, row++, "Cash in Transit", quote.TransitRatePerThousand,
            quote.TransitPremium, $"=ROUND(C{transitRow}*B{transitPremiumRow}/1000,2)");
        var srccPremiumRow = row;
        WriteExcelPremiumRow(worksheet, row++, "SRCC", quote.SrccRatePerThousand,
            quote.SrccPremium, $"=ROUND(C{transitRow}*B{srccPremiumRow}/1000,2)");
        var terrorismPremiumRow = row;
        WriteExcelPremiumRow(worksheet, row++, "Terrorism", quote.TerrorismRatePerThousand,
            quote.TerrorismPremium, $"=ROUND(C{transitRow}*B{terrorismPremiumRow}/1000,2)");
        var safePremiumRow = row;
        WriteExcelPremiumRow(worksheet, row++, "Cash in Safe", quote.SafeRatePercent,
            quote.SafePremium, $"=ROUND(C{safeRow}*B{safePremiumRow}/100,2)");
        var tillPremiumRow = row;
        WriteExcelPremiumRow(worksheet, row++, "Money in Till", quote.TillRatePercent,
            quote.TillPremium, $"=ROUND(C{tillRow}*B{tillPremiumRow}/100,2)");
        var totalRow = row;
        WriteExcelAmountRow(worksheet, row++, "Total Premium", quote.TotalPremium,
            $"=SUM(C{transitPremiumRow}:C{tillPremiumRow})", bold: true);
        var gstRow = row;
        WriteExcelAmountRow(worksheet, row++, "Add GST @ 18%", quote.GstAmount,
            $"=ROUND(C{totalRow}*18%,2)");
        WriteExcelAmountRow(worksheet, row++, "Net Premium", quote.NetPremium,
            $"=C{totalRow}+C{gstRow}", bold: true);
        WriteDescriptionRow(worksheet, row++, "Excess", Display(quote.Excess));
        WriteDescriptionRow(worksheet, row++, "Notes", Display(quote.Notes));

        var lastRow = row - 1;
        var content = worksheet.Range(1, 1, lastRow, 3);
        content.Style.Font.FontName = "Arial";
        content.Style.Font.FontSize = 10;
        content.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        content.Style.Alignment.WrapText = true;
        content.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        content.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        content.Style.Border.OutsideBorderColor = XLColor.Black;
        content.Style.Border.InsideBorderColor = XLColor.Black;
        worksheet.Range(4, 3, lastRow, 3).Style.NumberFormat.Format = "#,##,##0.00";
        worksheet.Range(4, 3, lastRow, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Rows(1, lastRow).AdjustToContents();
        worksheet.Row(1).Height = 22;
        worksheet.Row(2).Height = 21;
        worksheet.Row(3).Height = 25;
        worksheet.SheetView.ZoomScale = 90;
        worksheet.PageSetup.PagesWide = 1;
        worksheet.PageSetup.PrintAreas.Add(1, 1, lastRow, 3);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new MoneyGeneratedFile(
            stream.ToArray(), ExcelContentType, BuildFileName(quote, "xlsx"));
    }

    private static void WriteExcelCoverageRow(
        IXLWorksheet worksheet,
        int row,
        string title,
        string? address,
        decimal limit)
    {
        worksheet.Cell(row, 1).Value = title;
        worksheet.Cell(row, 2).Value = Display(address);
        worksheet.Cell(row, 3).Value = limit;
    }

    private static void WriteExcelPremiumRow(
        IXLWorksheet worksheet,
        int row,
        string label,
        decimal rate,
        decimal amount,
        string formula)
    {
        worksheet.Cell(row, 1).Value = label;
        worksheet.Cell(row, 2).Value = rate;
        worksheet.Cell(row, 2).Style.NumberFormat.Format = "0.####";
        worksheet.Cell(row, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        worksheet.Cell(row, 3).Value = amount;
        worksheet.Cell(row, 3).FormulaA1 = formula;
    }

    private static void WriteExcelAmountRow(
        IXLWorksheet worksheet,
        int row,
        string label,
        decimal amount,
        string formula,
        bool bold = false)
    {
        worksheet.Cell(row, 1).Value = label;
        worksheet.Cell(row, 3).Value = amount;
        worksheet.Cell(row, 3).FormulaA1 = formula;
        worksheet.Range(row, 1, row, 3).Style.Font.Bold = bold;
    }

    private static void WriteDescriptionRow(
        IXLWorksheet worksheet,
        int row,
        string label,
        string value)
    {
        worksheet.Cell(row, 1).Value = label;
        worksheet.Cell(row, 2).Value = value;
    }

    private static void StyleSectionHeading(IXLRange range)
    {
        range.Style.Font.Bold = true;
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");
    }

    private static MoneyGeneratedFile CreateWord(
        MoneyQuotationDetails quote,
        string insuranceCompanyName)
    {
        var sections = BuildSections(quote, insuranceCompanyName);
        var builder = new StringBuilder("""
            <html xmlns:o="urn:schemas-microsoft-com:office:office"
                  xmlns:w="urn:schemas-microsoft-com:office:word"
                  xmlns="http://www.w3.org/TR/REC-html40">
            <head><meta charset="utf-8"/><style>
            body{font-family:Arial,Helvetica,sans-serif;color:#10184f;font-size:10pt}
            .slip-heading{width:100%;margin:0 0 14pt;border-collapse:collapse;table-layout:fixed}
            .slip-heading td{background:#2a6ab1;color:#fff;padding:10pt 12pt}
            .slip-title{width:150pt;font-size:14pt;font-weight:bold;white-space:nowrap}
            .slip-subtitle{font-size:10pt;font-weight:bold}
            table{width:100%;border-collapse:collapse;table-layout:fixed}
            .section-spacer{height:18pt;line-height:18pt;font-size:18pt;margin:0;padding:0;mso-line-height-rule:exactly}
            .section-heading{margin:0}
            .section-heading td{height:30pt;border:1px solid #dce4f3;padding:6pt;background:#f3f7fd}
            .section-heading td.section-number{background:#073bc2;color:#fff}
            .section-number{width:30pt;background:#073bc2!important;color:#fff;text-align:center;font-weight:bold}
            .section-title{color:#0738b7;font-weight:bold;font-size:11pt}
            .data-row td{border:1px solid #e1e6ef;padding:8pt;vertical-align:top}
            .row-number{width:34pt;text-align:center}
            .row-label{width:190pt;font-weight:bold}
            .row-value{white-space:pre-wrap;overflow-wrap:anywhere}
            </style></head><body>
            """);
        builder.Append("<table class=\"slip-heading\"><tr><td class=\"slip-title\">GENERATE SLIP</td><td class=\"slip-subtitle\">")
            .Append(WebUtility.HtmlEncode(
                $"Review quotation {quote.QuoteNumber} and prepare the insurance slip."))
            .Append("</td></tr></table>");

        for (var sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
        {
            var section = sections[sectionIndex];
            builder.Append("<p class=\"section-spacer\">&nbsp;</p>");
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
        return new MoneyGeneratedFile(
            Encoding.UTF8.GetBytes(builder.ToString()),
            "application/msword",
            BuildFileName(quote, "doc"));
    }

    private static MoneyGeneratedFile CreatePdf(
        MoneyQuotationDetails quote,
        string insuranceCompanyName)
    {
        var document = new Document();
        document.Info.Title = $"Money Insurance RFQ {quote.QuoteNumber}";
        var normalStyle = document.Styles[StyleNames.Normal]
            ?? throw new InvalidOperationException("The PDF document's normal text style is unavailable.");
        normalStyle.Font.Name = "Arial";
        normalStyle.Font.Size = 9;
        normalStyle.ParagraphFormat.SpaceAfter = Unit.FromPoint(4);

        var page = document.AddSection();
        page.PageSetup.PageFormat = PageFormat.A4;
        page.PageSetup.LeftMargin = Unit.FromPoint(42);
        page.PageSetup.RightMargin = Unit.FromPoint(42);
        AddPdfPageHeading(page, quote.QuoteNumber);

        var sections = BuildSections(quote, insuranceCompanyName);
        for (var sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
        {
            var spacer = page.AddParagraph("\u00A0");
            spacer.Format.Font.Size = 1;
            spacer.Format.LineSpacingRule = LineSpacingRule.Exactly;
            spacer.Format.LineSpacing = Unit.FromPoint(1);
            spacer.Format.SpaceAfter = Unit.FromPoint(12);
            AddPdfSection(page, sectionIndex + 1, sections[sectionIndex]);
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, closeStream: false);
        return new MoneyGeneratedFile(
            stream.ToArray(), "application/pdf", BuildFileName(quote, "pdf"));
    }

    private static void AddPdfPageHeading(Section page, string quoteNumber)
    {
        var heading = page.AddTable();
        heading.Borders.Width = 0;
        heading.Format.SpaceAfter = Unit.FromPoint(12);
        heading.AddColumn(Unit.FromCentimeter(5.2));
        heading.AddColumn(Unit.FromCentimeter(12.8));
        var row = heading.AddRow();
        row.TopPadding = Unit.FromPoint(10);
        row.BottomPadding = Unit.FromPoint(10);
        row.Cells[0].Shading.Color = Color.FromRgb(42, 106, 177);
        row.Cells[1].Shading.Color = Color.FromRgb(42, 106, 177);
        row.Cells[0].Format.Font.Color = Colors.White;
        row.Cells[0].Format.Font.Bold = true;
        row.Cells[0].Format.Font.Size = 16;
        row.Cells[0].VerticalAlignment = VerticalAlignment.Center;
        row.Cells[0].AddParagraph("GENERATE SLIP");
        row.Cells[1].Format.Font.Color = Colors.White;
        row.Cells[1].Format.Font.Bold = true;
        row.Cells[1].VerticalAlignment = VerticalAlignment.Center;
        row.Cells[1].AddParagraph(
            $"Review quotation {quoteNumber} and prepare the insurance slip.");
    }

    private static void AddPdfSection(Section page, int number, SlipSection section)
    {
        var headingTable = page.AddTable();
        headingTable.Borders.Color = Color.FromRgb(220, 228, 243);
        headingTable.Borders.Width = 0.5;
        headingTable.Format.SpaceBefore = Unit.FromPoint(16);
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
            row.Cells[0].Format.Alignment = ParagraphAlignment.Center;
            row.Cells[0].AddParagraph((rowIndex + 1).ToString(CultureInfo.InvariantCulture));
            row.Cells[1].VerticalAlignment = VerticalAlignment.Center;
            row.Cells[1].Format.Font.Bold = true;
            row.Cells[1].AddParagraph(label);
            row.Cells[2].VerticalAlignment = VerticalAlignment.Top;
            row.Cells[2].AddParagraph(value);
        }
    }

    private static IReadOnlyList<SlipSection> BuildSections(
        MoneyQuotationDetails quote,
        string insuranceCompanyName)
    {
        var totalSumInsured = quote.SingleDayLimit + quote.AnnualTransitLimit +
            quote.SafeLimit + quote.TillLimit;
        var clientInformation = new List<(string, string)>
        {
            ("Quotation Number", quote.QuoteNumber),
            ("Name of the Insured", quote.InsuredName),
            ("Co-Insured", Display(quote.CoInsured)),
            ("Insured Address", quote.InsuredAddress),
            ("Insurance Company", insuranceCompanyName),
            ("Policy Period", FormatPolicyPeriod(quote.InceptionDate, quote.ExpiryDate)),
            ("Nature of Work", quote.NatureOfWork),
            ("Tolls Covered", Display(quote.TollsCovered)),
            ("Risk Location", Display(quote.RiskLocation)),
            ("Total Sum Insured", FormatAmount(totalSumInsured)),
            ("Net Premium", FormatAmount(quote.NetPremium))
        };
        var coverage = new List<(string, string)>
        {
            ("Single Day Cash Carrying Limit", CoverageValue(quote.SingleDayAddress, quote.SingleDayLimit)),
            ("Section I - Cash in Transit", CoverageValue(quote.TransitAddress, quote.AnnualTransitLimit)),
            ("Section II - Cash in Safe", CoverageValue(quote.SafeAddress, quote.SafeLimit)),
            ("Section II - Money in Till", CoverageValue(quote.TillAddress, quote.TillLimit)),
            ("Excess", Display(quote.Excess))
        };
        return
        [
            new SlipSection("CLIENT INFORMATION", clientInformation),
            new SlipSection("COVERAGE DETAILS", coverage),
            new SlipSection("NOTES", [("Notes", Display(quote.Notes))])
        ];
    }

    private static string CoverageValue(string? address, decimal limit)
        => $"Address: {Display(address)}{Environment.NewLine}Sum Insured: {FormatAmount(limit)}";

    private static string FormatPolicyPeriod(DateOnly inception, DateOnly expiry)
        => $"{inception:dd MMM yyyy} to {expiry:dd MMM yyyy}";

    private static string FormatAmount(decimal value)
        => value.ToString("#,##,##0.00", CultureInfo.GetCultureInfo("en-IN"));

    private static string Display(string? value)
        => string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();

    private static string EncodeLines(string value)
        => WebUtility.HtmlEncode(value).Replace("\r\n", "<br/>").Replace("\n", "<br/>");

    private static string BuildFileName(MoneyQuotationDetails quote, string extension)
    {
        var safeQuoteNumber = string.Concat(quote.QuoteNumber.Select(character =>
            char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '_'));
        return $"Money-Quote-{safeQuoteNumber}.{extension}";
    }

    private sealed record SlipSection(string Heading, IReadOnlyList<(string Label, string Value)> Rows);
}
