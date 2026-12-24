using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ArronInsurance.Api.DTOs.Cyber;
using ClosedXML.Excel;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace ArronInsurance.Api.Services.Cyber;

public sealed class CyberDocumentService
{
    private const string ExcelContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public CyberGeneratedFile Create(
        CyberQuotationDetails quote,
        string insuranceCompanyName,
        IReadOnlyList<CyberOptionDto> catalog,
        string format)
        => format.Trim().ToLowerInvariant() switch
        {
            "xlsx" => CreateExcel(quote, insuranceCompanyName, catalog),
            "doc" => CreateWord(quote, insuranceCompanyName, catalog),
            "pdf" => CreatePdf(quote, insuranceCompanyName, catalog),
            _ => throw new ArgumentException("Format must be xlsx, doc, or pdf.")
        };

    private CyberGeneratedFile CreateExcel(
        CyberQuotationDetails quote,
        string insuranceCompanyName,
        IReadOnlyList<CyberOptionDto> catalog)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Cyber RFQ");
        worksheet.Column(1).Width = 34;
        worksheet.Column(2).Width = 72;
        worksheet.Cell(1, 1).Value = "REQUEST FOR QUOTE FOR CYBER PROTECTOR POLICY";
        worksheet.Range(1, 1, 1, 2).Merge();
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        worksheet.Cell(1, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");

        worksheet.Cell(3, 1).Value = "Particulars";
        worksheet.Cell(3, 2).Value = "Description";
        var columnHeader = worksheet.Range(3, 1, 3, 2);
        columnHeader.Style.Font.Bold = true;
        columnHeader.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        columnHeader.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");

        var sections = GetSections(quote, insuranceCompanyName, catalog);
        var row = 4;
        foreach (var section in sections)
            row = WriteExcelSection(worksheet, row, section);

        var lastRow = row - 1;
        var content = worksheet.Range(1, 1, lastRow, 2);
        content.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        content.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        content.Style.Border.OutsideBorderColor = XLColor.Black;
        content.Style.Border.InsideBorderColor = XLColor.Black;
        content.Style.Font.FontName = "Arial";
        content.Style.Font.FontSize = 10;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Row(1).Height = 21;
        worksheet.Rows(1, lastRow).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        worksheet.Range(4, 1, lastRow, 2).Style.Alignment.WrapText = true;
        for (var dataRow = 4; dataRow <= lastRow; dataRow++)
        {
            if (!worksheet.Cell(dataRow, 1).IsEmpty() && !worksheet.Cell(dataRow, 2).IsEmpty())
                worksheet.Row(dataRow).Height = Math.Max(
                    15,
                    Math.Max(
                        CountExcelLines(worksheet.Cell(dataRow, 1).GetString(), 38),
                        CountExcelLines(worksheet.Cell(dataRow, 2).GetString(), 88)) * 15);
        }
        worksheet.SheetView.ZoomScale = 90;
        worksheet.PageSetup.PagesWide = 1;
        worksheet.PageSetup.PrintAreas.Add(1, 1, lastRow, 2);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new CyberGeneratedFile(
            stream.ToArray(),
            ExcelContentType,
            BuildFileName(quote, "xlsx"));
    }

    private static int WriteExcelSection(
        IXLWorksheet worksheet,
        int startRow,
        SlipSection section)
    {
        startRow++;
        WriteExcelBand(worksheet, startRow++, section.Heading);

        foreach (var (label, value) in section.Rows)
        {
            worksheet.Cell(startRow, 1).Value = label;
            worksheet.Cell(startRow, 1).Style.Font.Bold = true;
            worksheet.Cell(startRow, 2).Value = value ?? string.Empty;
            worksheet.Range(startRow, 1, startRow, 2).Style.Alignment.WrapText = true;
            startRow++;
        }

        return startRow;
    }

    private static int CountExcelLines(string? text, int charactersPerLine)
    {
        if (string.IsNullOrEmpty(text))
            return 1;

        return text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Sum(line => Math.Max(1, (int)Math.Ceiling(line.Length / (double)charactersPerLine)));
    }

    private static void WriteExcelBand(IXLWorksheet worksheet, int row, string heading)
    {
        worksheet.Range(row, 1, row, 2).Merge();
        worksheet.Cell(row, 1).Value = heading;
        worksheet.Cell(row, 1).Style.Font.Bold = true;
        worksheet.Cell(row, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");
    }

    private static CyberGeneratedFile CreateWord(
        CyberQuotationDetails quote,
        string insuranceCompanyName,
        IReadOnlyList<CyberOptionDto> catalog)
    {
        var builder = new StringBuilder(
            """
            <html xmlns:o="urn:schemas-microsoft-com:office:office"
                  xmlns:w="urn:schemas-microsoft-com:office:word"
                  xmlns="http://www.w3.org/TR/REC-html40">
            <head><meta charset="utf-8"/><style>
            body{font-family:Arial,Helvetica,sans-serif;color:#10184f;font-size:10pt}
            h1{color:#0637b8;font-size:18pt;margin:0 0 14pt}
            table{width:100%;border-collapse:collapse;table-layout:fixed}
            .section-heading{margin:16pt 0 0}
            .section-gap{height:12pt;font-size:1pt;line-height:12pt}
            .section-heading td{height:30pt;border:1px solid #dce4f3;padding:6pt}
            .section-number{width:30pt;background:#073bc2!important;color:#fff;text-align:center;font-weight:bold}
            .section-title{color:#0738b7;font-weight:bold;font-size:11pt}
            .data-row td{border:1px solid #e1e6ef;padding:8pt;vertical-align:top}
            .row-number{width:34pt;text-align:center}
            .row-label{width:190pt;font-weight:bold}
            .row-value{white-space:pre-wrap;overflow-wrap:anywhere}
            .requirements-list{margin:0;padding:0 0 0 22pt;color:#26344f;font-size:10pt;line-height:1.55}
            .requirements-list li{padding:9pt 5pt;border:1px solid #e1e6ef;border-top:0}
            .requirements-list li:last-child{border-bottom:0}
            .requirements-list li::marker{color:#073bc2}
            .requirements-list strong{display:block;margin-bottom:2pt;color:#10184f}
            .requirements-list span{display:block}
            </style></head><body>
            <h1>CYBER PROTECTOR POLICY RFQ</h1>
            """);

        var sections = GetSections(quote, insuranceCompanyName, catalog);
        for (var index = 0; index < sections.Count; index++)
        {
            var section = sections[index];
            if (index > 0)
                builder.Append("<p class=\"section-gap\">&nbsp;</p>");
            builder.Append("<table class=\"section-heading\"><tr><td class=\"section-number\">")
                .Append(index + 1)
                .Append("</td><td class=\"section-title\">")
                .Append(WebUtility.HtmlEncode(section.Heading))
                .Append("</td></tr></table>");
            if (section.Heading == "CYBER COVERAGE REQUIREMENTS")
            {
                builder.Append("<ul class=\"requirements-list\">");
                foreach (var (label, value) in section.Rows)
                {
                    builder.Append("<li><strong>")
                        .Append(WebUtility.HtmlEncode(label))
                        .Append("</strong>");
                    if (!string.IsNullOrWhiteSpace(value))
                        builder.Append("<span>").Append(EncodeLines(value)).Append("</span>");
                    builder.Append("</li>");
                }
                builder.Append("</ul>");
            }
            else
            {
                builder.Append("<table>");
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
        }

        builder.Append("</body></html>");
        return new CyberGeneratedFile(
            Encoding.UTF8.GetBytes(builder.ToString()),
            "application/msword",
            BuildFileName(quote, "doc"));
    }

    private static CyberGeneratedFile CreatePdf(
        CyberQuotationDetails quote,
        string insuranceCompanyName,
        IReadOnlyList<CyberOptionDto> catalog)
    {
        var document = new Document();
        document.Info.Title = $"Cyber Protector RFQ {quote.QuoteNumber}";
        var normalStyle = document.Styles[StyleNames.Normal]
            ?? throw new InvalidOperationException("The PDF document's normal text style is unavailable.");
        normalStyle.Font.Name = "Arial";
        normalStyle.Font.Size = 9;
        normalStyle.ParagraphFormat.SpaceAfter = Unit.FromPoint(4);

        var page = document.AddSection();
        page.PageSetup.PageFormat = PageFormat.A4;
        page.PageSetup.LeftMargin = Unit.FromPoint(42);
        page.PageSetup.RightMargin = Unit.FromPoint(42);
        var title = page.AddParagraph("CYBER PROTECTOR POLICY RFQ");
        title.Format.Font.Size = 17;
        title.Format.Font.Bold = true;
        title.Format.Font.Color = Color.FromRgb(6, 55, 184);
        title.Format.SpaceAfter = Unit.FromPoint(12);

        var sections = GetSections(quote, insuranceCompanyName, catalog);
        for (var index = 0; index < sections.Count; index++)
        {
            if (index > 0)
                AddPdfSectionSpacer(page);
            AddPdfSection(page, index + 1, sections[index]);
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, closeStream: false);
        return new CyberGeneratedFile(
            stream.ToArray(),
            "application/pdf",
            BuildFileName(quote, "pdf"));
    }

    private static void AddPdfSection(Section page, int number, SlipSection section)
    {
        var headingTable = page.AddTable();
        headingTable.Borders.Color = Color.FromRgb(220, 228, 243);
        headingTable.Borders.Width = 0.5;
        headingTable.Format.SpaceBefore = Unit.FromPoint(8);
        headingTable.Format.SpaceAfter = Unit.FromPoint(0);
        headingTable.TopPadding = Unit.FromPoint(5);
        headingTable.BottomPadding = Unit.FromPoint(5);
        headingTable.AddColumn(Unit.FromCentimeter(0.9));
        headingTable.AddColumn(Unit.FromCentimeter(17.1));
        var headingRow = headingTable.AddRow();
        headingRow.TopPadding = Unit.FromPoint(5);
        headingRow.BottomPadding = Unit.FromPoint(5);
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
        table.Format.SpaceBefore = Unit.FromPoint(0);
        table.Format.SpaceAfter = Unit.FromPoint(0);
        table.TopPadding = Unit.FromPoint(6);
        table.BottomPadding = Unit.FromPoint(6);
        table.AddColumn(Unit.FromCentimeter(0.9));
        table.AddColumn(Unit.FromCentimeter(5.1));
        table.AddColumn(Unit.FromCentimeter(12.0));
        for (var index = 0; index < section.Rows.Count; index++)
        {
            var (label, value) = section.Rows[index];
            var row = table.AddRow();
            row.Cells[0].VerticalAlignment = VerticalAlignment.Center;
            row.Cells[1].VerticalAlignment = VerticalAlignment.Center;
            row.Cells[2].VerticalAlignment = VerticalAlignment.Center;
            if (section.Heading == "CYBER COVERAGE REQUIREMENTS")
            {
                row.Cells[0].Format.Alignment = ParagraphAlignment.Center;
                row.Cells[0].Format.Font.Color = Color.FromRgb(7, 59, 194);
                row.Cells[0].AddParagraph("•");
                row.Cells[1].MergeRight = 1;
                var requirementTitle = row.Cells[1].AddParagraph(label);
                requirementTitle.Format.Font.Bold = true;
                requirementTitle.Format.Font.Color = Color.FromRgb(16, 24, 79);
                requirementTitle.Format.SpaceBefore = Unit.FromPoint(2);
                requirementTitle.Format.SpaceAfter = Unit.FromPoint(1);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    var description = row.Cells[1].AddParagraph(value);
                    description.Format.Font.Color = Color.FromRgb(38, 52, 79);
                    description.Format.SpaceBefore = Unit.FromPoint(0);
                }
                continue;
            }

            row.Cells[0].Format.Alignment = ParagraphAlignment.Center;
            row.Cells[0].AddParagraph((index + 1).ToString(CultureInfo.InvariantCulture));
            row.Cells[1].Format.Font.Bold = true;
            row.Cells[1].AddParagraph(label);
            row.Cells[2].AddParagraph(value ?? string.Empty);
        }
    }

    private static void AddPdfSectionSpacer(Section page)
    {
        var spacer = page.AddParagraph(" ");
        spacer.Format.Font.Size = 1;
        spacer.Format.SpaceBefore = Unit.FromPoint(0);
        spacer.Format.SpaceAfter = Unit.FromPoint(4);
    }

    private static IReadOnlyList<SlipSection> GetSections(
        CyberQuotationDetails quote,
        string insuranceCompanyName,
        IReadOnlyList<CyberOptionDto> catalog)
    {
        var insuredDetails = new List<(string Label, string? Value)>
        {
            ("Business Activity of Insured", quote.BusinessActivity),
            ("Territory", quote.Territory),
            ("Jurisdiction", quote.Jurisdiction),
            ("Turnover", quote.Turnover),
            ("Trigger", quote.Trigger),
            ("Defence", quote.Defence),
            ("Limit of Liability (Sum Insured) AoA:Aoy::1:1", quote.LimitOfLiability),
            ("Claims", quote.Claims)
        };
        if (quote.GrossPremiumPayable is not null)
        {
            insuredDetails.Add(("Gross Premium Payable", FormatPremium(quote.GrossPremiumPayable)));
        }

        var sections = new List<SlipSection>
        {
            new("CLIENT AND POLICY DETAILS",
            [
                ("Quote Number", quote.QuoteNumber),
                ("Insured Name", quote.InsuredName),
                ("Address of Insured", quote.InsuredAddress),
                ("Email Address", quote.EmailAddress),
                ("Mobile Number", quote.MobileNumber),
                ("Insurance Company", insuranceCompanyName),
                ("Policy Period", $"{FormatDate(quote.InceptionDate)} to {FormatDate(quote.ExpiryDate)}"),
                ("Retroactive Date", FormatDate(quote.RetroactiveDate))
            ]),
            new("INSURED & PREMIUM DETAILS", insuredDetails)
        };

        foreach (var section in new[]
                 {
                     BuildOptionSection("DEDUCTIBLES", "Deductible", quote, catalog),
                     BuildOptionSection("MAIN SECTIONS", "MainSection", quote, catalog),
                     BuildOptionSection("COVERAGES", "Coverage", quote, catalog),
                     BuildOptionSection("CYBER COVERAGE REQUIREMENTS", "CyberRequirement", quote, catalog)
                 })
        {
            if (section.Rows.Count > 0)
                sections.Add(section);
        }

        if (!string.IsNullOrWhiteSpace(quote.RevenueFileName))
        {
            sections.Add(new SlipSection(
                "SUPPORTING DOCUMENTS",
                [("Revenue / Turnover Schedule", quote.RevenueFileName)]));
        }
        if (!string.IsNullOrWhiteSpace(quote.Notes))
            sections.Add(new SlipSection("NOTES", [("Notes", quote.Notes)]));
        return sections;
    }

    private static SlipSection BuildOptionSection(
        string heading,
        string category,
        CyberQuotationDetails quote,
        IReadOnlyList<CyberOptionDto> catalog)
    {
        var selectedById = quote.Options.ToDictionary(option => option.OptionId);
        var rows = catalog
            .Where(option => string.Equals(option.Category, category, StringComparison.OrdinalIgnoreCase))
            .OrderBy(option => option.DisplayOrder)
            .Where(option =>
                selectedById.TryGetValue(option.OptionId, out var selection) && selection.Selected)
            .Select(option =>
            {
                var selection = selectedById[option.OptionId];
                if (string.Equals(category, "CyberRequirement", StringComparison.OrdinalIgnoreCase))
                {
                    var (title, description) = HumanizeRequirement(option.Name);
                    return (title, (string?)description);
                }

                var response = string.IsNullOrWhiteSpace(selection.Response)
                    ? "Selected"
                    : selection.Response.Trim();
                return (option.Name, (string?)response);
            })
            .ToArray();
        return new SlipSection(heading, rows);
    }

    private static (string Title, string Description) HumanizeRequirement(string name)
    {
        var separator = name.IndexOf(" - ", StringComparison.Ordinal);
        var title = separator < 0 ? name : name[..separator];
        var description = separator < 0 ? string.Empty : name[(separator + 3)..];
        return (ToReadableSentence(title), ToReadableSentence(description));
    }

    private static string ToReadableSentence(string value)
    {
        var sentence = value.Trim().ToLowerInvariant();
        if (sentence.Length == 0)
            return sentence;

        sentence = char.ToUpperInvariant(sentence[0]) + sentence[1..];
        return Regex.Replace(sentence, @"\b(aog|gdpr|it)\b", match => match.Value.ToUpperInvariant(),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static string FormatDate(DateTime? value)
        => value?.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture) ?? "—";

    private static string? FormatPremium(decimal? value)
        => value?.ToString("0.00", CultureInfo.InvariantCulture);

    private static string FormatDate(DateTime value)
        => value.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture);

    private static string EncodeLines(string value)
        => WebUtility.HtmlEncode(value).Replace("\r\n", "<br/>").Replace("\n", "<br/>");

    private static string BuildFileName(CyberQuotationDetails quote, string extension)
    {
        var safeNumber = string.Concat(quote.QuoteNumber.Select(character =>
            Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
        return $"Cyber_{safeNumber}.{extension}";
    }

    private sealed record SlipSection(
        string Heading,
        IReadOnlyList<(string Label, string? Value)> Rows);
}
