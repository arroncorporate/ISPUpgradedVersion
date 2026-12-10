using System.Globalization;
using System.Net;
using System.Text;
using ArronInsurance.Api.DTOs.DirectorsOfficers;
using ClosedXML.Excel;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace ArronInsurance.Api.Services.DirectorsOfficers;

public sealed class DirectorsOfficersDocumentService
{
    private const string ExcelContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public DirectorsOfficersGeneratedFile Create(
        DirectorsOfficersQuoteDetails quote,
        string insuranceCompanyName,
        IReadOnlyList<DirectorsOfficersOptionDto> catalog,
        string format)
        => format.Trim().ToLowerInvariant() switch
        {
            "xlsx" => CreateExcel(quote, catalog),
            "doc" => CreateWord(quote, insuranceCompanyName, catalog),
            "pdf" => CreatePdf(quote, insuranceCompanyName, catalog),
            _ => throw new ArgumentException("Format must be xlsx, doc, or pdf.")
        };

    private static DirectorsOfficersGeneratedFile CreateExcel(
        DirectorsOfficersQuoteDetails quote,
        IReadOnlyList<DirectorsOfficersOptionDto> catalog)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("D&O RFQ");
        worksheet.Cell(1, 1).Value = "REQUEST FOR QUOTE FOR DIRECTORS & OFFICERS POLICY";
        worksheet.Range(1, 1, 1, 3).Merge();
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        worksheet.Cell(1, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");

        worksheet.Cell(3, 1).Value = "No.";
        worksheet.Cell(3, 2).Value = "Particulars";
        worksheet.Cell(3, 3).Value = "Description";
        var header = worksheet.Range(3, 1, 3, 3);
        header.Style.Font.Bold = true;
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");

        var row = 4;
        var itemNumber = 1;
        AddExcelRow(worksheet, ref row, ref itemNumber, "Name of Insured", quote.InsuredName);
        AddExcelRow(worksheet, ref row, ref itemNumber, "Address", quote.Address);
        AddExcelRow(worksheet, ref row, ref itemNumber, "Additional Insured", quote.AdditionalInsured ?? "TBA");
        AddExcelRow(worksheet, ref row, ref itemNumber, "Occupation", quote.Occupation);
        AddExcelRow(worksheet, ref row, ref itemNumber, "Type of Policy", quote.PolicyType);
        AddExcelRow(
            worksheet,
            ref row,
            ref itemNumber,
            "Policy Period",
            $"{FormatDate(quote.InceptionDate)} to {FormatDate(quote.ExpiryDate)}");

        AddExcelSectionHeading(worksheet, ref row, "SUM INSURED / LIMIT");
        AddExcelRow(worksheet, ref row, ref itemNumber, "Primary", FormatAmount(quote.PrimaryLimit));
        AddExcelRow(worksheet, ref row, ref itemNumber, "Excess", quote.ExcessLimit);
        AddExcelColumnHeading(worksheet, ref row, "Side", "Limit");
        AddExcelRow(worksheet, ref row, ref itemNumber, "A - Personal asset protection where company can't indemnify", quote.SideALimit);
        AddExcelRow(worksheet, ref row, ref itemNumber, "B - Protection where company can indemnify", quote.SideBLimit);
        AddExcelRow(worksheet, ref row, ref itemNumber, "C - Securities claim", quote.SideCLimit);
        AddExcelRow(worksheet, ref row, ref itemNumber, "D - Legal representation expenses", quote.SideDLimit);

        AddExcelOptionRows(worksheet, ref row, ref itemNumber, quote, catalog, "Coverage");
        AddExcelOptionRows(worksheet, ref row, ref itemNumber, quote, catalog, "AddOn");

        AddExcelSectionHeading(worksheet, ref row, "POLICY DETAILS");
        AddExcelRow(
            worksheet,
            ref row,
            ref itemNumber,
            "PENDING / PRIOR DATE",
            string.IsNullOrWhiteSpace(quote.PendingPriorDate)
                ? "Various; Will be provided at the time of policy issuance"
                : FormatDateOrText(quote.PendingPriorDate));
        AddExcelRow(
            worksheet,
            ref row,
            ref itemNumber,
            "TERRITORY",
            string.IsNullOrWhiteSpace(quote.Territory)
                ? "Entity EPLI claims - India only and Other Claims Worldwide"
                : quote.Territory);
        AddExcelRow(
            worksheet,
            ref row,
            ref itemNumber,
            "JURISDICTION",
            string.IsNullOrWhiteSpace(quote.Jurisdiction)
                ? "Entity EPLI claims - India only and Other Claims Worldwide"
                : quote.Jurisdiction);
        AddExcelRow(
            worksheet,
            ref row,
            ref itemNumber,
            "Premium (Excl. GST)\n(Detailed calculation to be provided along with quote slip)",
            FormatAmount(quote.NetPremium));
        AddExcelRow(worksheet, ref row, ref itemNumber, "Deductibles", quote.Deductibles);

        AddExcelSectionHeading(worksheet, ref row, "Placement details");
        AddExcelRow(worksheet, ref row, ref itemNumber, "Quote Capacity", quote.QuoteCapacity);
        AddExcelRow(worksheet, ref row, ref itemNumber, "Type of Placement - Treaty or Facultative or Both", quote.PlacementType);
        AddExcelRow(worksheet, ref row, ref itemNumber, "Treaty Lead Reinsurer", quote.TreatyLeadReinsurer);
        AddExcelRow(worksheet, ref row, ref itemNumber, "Facultative Lead Reinsurer if any", quote.FacultativeLeadReinsurer);
        AddExcelRow(worksheet, ref row, ref itemNumber, "RI Slip in case of facultative to be submitted along with the quote", quote.RiSlip);
        AddExcelRow(
            worksheet,
            ref row,
            ref itemNumber,
            "Intermediary - The policy will be placed through an intermediary. Details will be provided subsequently",
            quote.IntermediaryDetails);

        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? row;
        var content = worksheet.Range(1, 1, lastRow, 3);
        content.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        content.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        content.Style.Font.FontName = "Arial";
        content.Style.Font.FontSize = 10;
        worksheet.Column(1).Width = 7;
        worksheet.Column(2).Width = 34;
        worksheet.Column(3).Width = 72;
        worksheet.Rows(1, lastRow).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        worksheet.Rows(1, lastRow).AdjustToContents();
        worksheet.SheetView.ZoomScale = 90;
        worksheet.PageSetup.PagesWide = 1;
        worksheet.PageSetup.PrintAreas.Add(1, 1, lastRow, 3);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new DirectorsOfficersGeneratedFile(
            stream.ToArray(),
            ExcelContentType,
            BuildFileName(quote, "xlsx"));
    }

    private static void AddExcelRow(
        IXLWorksheet worksheet,
        ref int row,
        ref int itemNumber,
        string label,
        string? value)
    {
        worksheet.Cell(row, 1).Value = itemNumber++;
        worksheet.Cell(row, 2).Value = label;
        worksheet.Cell(row, 2).Style.Font.Bold = true;
        worksheet.Cell(row, 3).Value = value ?? "";
        worksheet.Cell(row, 3).Style.Alignment.WrapText = true;
        row++;
    }

    private static void AddExcelSectionHeading(IXLWorksheet worksheet, ref int row, string heading)
    {
        row++;
        worksheet.Range(row, 1, row, 3).Merge();
        worksheet.Cell(row, 1).Value = heading;
        worksheet.Cell(row, 1).Style.Font.Bold = true;
        worksheet.Cell(row, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");
        row++;
    }

    private static void AddExcelColumnHeading(
        IXLWorksheet worksheet,
        ref int row,
        string firstHeading,
        string secondHeading)
    {
        worksheet.Cell(row, 2).Value = firstHeading;
        worksheet.Cell(row, 3).Value = secondHeading;
        worksheet.Range(row, 1, row, 3).Style.Font.Bold = true;
        worksheet.Range(row, 1, row, 3).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");
        row++;
    }

    private static void AddExcelOptionRows(
        IXLWorksheet worksheet,
        ref int row,
        ref int itemNumber,
        DirectorsOfficersQuoteDetails quote,
        IReadOnlyList<DirectorsOfficersOptionDto> catalog,
        string category)
    {
        var selected = quote.Options
            .Where(item => item.Selected)
            .ToDictionary(item => item.OptionId);
        var options = catalog
            .Where(option => option.Category == category)
            .Where(option => selected.ContainsKey(option.OptionId))
            .ToArray();
        if (options.Length == 0)
            return;

        AddExcelSectionHeading(
            worksheet,
            ref row,
            category == "Coverage" ? "COVERAGES" : "ADD-ONS");

        foreach (var option in options)
        {
            selected.TryGetValue(option.OptionId, out var selection);
            var value = selection is not null && !string.IsNullOrWhiteSpace(selection.Value)
                ? selection.Value
                : GetExcelOptionDefault(category, option.OptionName);
            AddExcelRow(
                worksheet,
                ref row,
                ref itemNumber,
                option.OptionName,
                value);
        }
    }

    private static string GetExcelOptionDefault(string category, string optionName)
    {
        if (category == "Coverage")
        {
            return optionName switch
            {
                "Entity Securities" or
                "Pollution Defence Cost" or
                "Legal representation cost" or
                "Entity EPLI" or
                "Prosecution and Reputation Protection Costs" => "Full Limits - Worldwide cover",
                "Dedicated Additional Limit of Liability for Directors & Officers" =>
                    "INR 50 Cr. for each in addition to the policy SI",
                "Crisis Expenses" => "INR 5 Cr.",
                _ => ""
            };
        }

        return optionName switch
        {
            "Majority Shareholder" => "25%",
            "Kidnap Response" => "INR 10 Cr.",
            "Bilateral extended reporting period" => "365 days required",
            "Defense cost within limit of indemnity" or
            "Retired Directors and Officers Lifetime ERP" or
            "Outside directorship liability cover" or
            "Corporate manslaughter" => "Full SI",
            "Absolute bodily injury / property damage exclusion (amended with carve backs)" or
            "Absolute Errors and Omission exclusion (amended with carve backs)" => "50% of SI",
            "Mitigation cost" or
            "Extradition costs" or
            "Compensation for Court Attendance" or
            "Pre investigation cost" or
            "Counselling (Psychological) Services" or
            "Third Party EPLI T&J India" => "INR 5 Cr.",
            "Auto acquisition of subsidiaries" => "25%",
            "ERISA (Employee Retirement Income Security Act)" or
            "BIPA (Biometric Information Privacy Act)" or
            "Financial Insolvency and Bankruptcy" or
            "Bribes and Commission" or
            "SEC" or
            "Cover for any joint venture and associate companies" => "Cover required",
            _ => ""
        };
    }

    private static DirectorsOfficersGeneratedFile CreateWord(
        DirectorsOfficersQuoteDetails quote,
        string insuranceCompanyName,
        IReadOnlyList<DirectorsOfficersOptionDto> catalog)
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
            .section-number{width:30pt;background:#073bc2;color:#fff;text-align:center;font-weight:bold}
            .section-title{color:#0738b7;font-weight:bold;font-size:11pt}
            .data-row td{border:1px solid #e1e6ef;padding:8pt;vertical-align:middle}
            .row-number{width:34pt;text-align:center}
            .row-label{width:190pt;font-weight:bold}
            .row-value{white-space:pre-wrap;overflow-wrap:anywhere}
            .notes{border:1px solid #e1e6ef;padding:10pt;line-height:1.5;white-space:pre-wrap}
            </style></head><body>
            <h1>DIRECTORS &amp; OFFICERS POLICY RFQ</h1>
            """);
        var slipSections = GetSlipSections(quote, insuranceCompanyName, catalog);
        for (var index = 0; index < slipSections.Count; index++)
        {
            if (index > 0)
                builder.Append("<p class=\"section-gap\">&nbsp;</p>");
            AppendWordSection(builder, slipSections[index]);
        }
        builder.Append("</body></html>");

        return new DirectorsOfficersGeneratedFile(
            Encoding.UTF8.GetBytes(builder.ToString()),
            "application/msword",
            BuildFileName(quote, "doc"));
    }

    private static DirectorsOfficersGeneratedFile CreatePdf(
        DirectorsOfficersQuoteDetails quote,
        string insuranceCompanyName,
        IReadOnlyList<DirectorsOfficersOptionDto> catalog)
    {
        var document = new Document();
        document.Info.Title = $"Directors & Officers RFQ {quote.QuoteNumber}";
        var normalStyle = document.Styles[StyleNames.Normal]
            ?? throw new InvalidOperationException("The PDF document's normal text style is unavailable.");
        normalStyle.Font.Name = "Arial";
        normalStyle.Font.Size = 9;
        normalStyle.ParagraphFormat.SpaceAfter = Unit.FromPoint(4);

        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.LeftMargin = Unit.FromPoint(42);
        section.PageSetup.RightMargin = Unit.FromPoint(42);
        var title = section.AddParagraph("DIRECTORS & OFFICERS RFQ");
        title.Format.Font.Size = 17;
        title.Format.Font.Bold = true;
        title.Format.Font.Color = Color.FromRgb(6, 55, 184);
        title.Format.SpaceAfter = Unit.FromPoint(12);

        var slipSections = GetSlipSections(quote, insuranceCompanyName, catalog);
        for (var index = 0; index < slipSections.Count; index++)
        {
            if (index > 0)
                AddPdfSectionSpacer(section);
            AddPdfSection(section, slipSections[index]);
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, closeStream: false);
        return new DirectorsOfficersGeneratedFile(
            stream.ToArray(),
            "application/pdf",
            BuildFileName(quote, "pdf"));
    }

    private static IReadOnlyList<SlipSection> GetSlipSections(
        DirectorsOfficersQuoteDetails quote,
        string insuranceCompanyName,
        IReadOnlyList<DirectorsOfficersOptionDto> catalog)
    {
        var sections = new List<SlipSection>
        {
            new(
                "1",
                "INSURED AND POLICY DETAILS",
                FilterSlipRows(new (string Label, string? Value)[]
                {
                    ("Quote Number", quote.QuoteNumber),
                    ("Name of Insured", quote.InsuredName),
                    ("Address", quote.Address),
                    ("Insurance Company", insuranceCompanyName),
                    ("Type of Policy", quote.PolicyType),
                    ("Pending / Prior Date", FormatDateOrText(quote.PendingPriorDate)),
                    ("Policy Period", $"{FormatDate(quote.InceptionDate)} to {FormatDate(quote.ExpiryDate)}"),
                    ("Occupation", quote.Occupation)
                })),
            new(
                "2",
                "TERRITORY, JURISDICTION AND DEDUCTIBLES",
                FilterSlipRows(new (string Label, string? Value)[]
                {
                    ("Territory", quote.Territory),
                    ("Jurisdiction", quote.Jurisdiction),
                    ("Deductibles", quote.Deductibles)
                })),
            new(
                "3",
                "LIMITS AND PREMIUM",
                FilterSlipRows(new (string Label, string? Value)[]
                {
                    ("Primary Limit", FormatAmount(quote.PrimaryLimit)),
                    ("Excess Limit", quote.ExcessLimit),
                    ("Side A - Personal Asset Protection", quote.SideALimit),
                    ("Side B - Company Indemnification", quote.SideBLimit),
                    ("Side C - Securities Claims", quote.SideCLimit),
                    ("Side D - Legal Representation Expenses", quote.SideDLimit),
                    ("Gross Premium Payable", FormatAmount(quote.GrossPremiumPayable))
                })),
            new(
                "4",
                "PLACEMENT DETAILS",
                FilterSlipRows(new (string Label, string? Value)[]
                {
                    ("Quote Capacity", quote.QuoteCapacity),
                    ("Placement Type", quote.PlacementType),
                    ("Treaty Lead Reinsurer", quote.TreatyLeadReinsurer),
                    ("Facultative Lead Reinsurer", quote.FacultativeLeadReinsurer),
                    ("RI Slip", quote.RiSlip),
                    ("Intermediary Details", quote.IntermediaryDetails)
                }))
        };

        AddOptionSection(sections, "5", "ADD-ON COVERS", "AddOn", quote, catalog);
        AddOptionSection(sections, "6", "COVERAGES AND EXTENSIONS", "Coverage", quote, catalog);
        if (!string.IsNullOrWhiteSpace(quote.Notes))
            sections.Add(new SlipSection("7", "NOTES", Array.Empty<(string Label, string? Value)>(), quote.Notes));

        return sections;
    }

    private static IReadOnlyList<(string Label, string? Value)> FilterSlipRows(
        IEnumerable<(string Label, string? Value)> rows)
        => rows.Where(row => !string.IsNullOrWhiteSpace(row.Value)).ToArray();

    private static void AddOptionSection(
        List<SlipSection> sections,
        string number,
        string heading,
        string category,
        DirectorsOfficersQuoteDetails quote,
        IReadOnlyList<DirectorsOfficersOptionDto> catalog)
    {
        var selected = quote.Options
            .Where(item => item.Selected)
            .ToDictionary(item => item.OptionId);
        var rows = catalog
            .Where(option => option.Category == category && selected.ContainsKey(option.OptionId))
            .Select(option =>
            {
                var selection = selected[option.OptionId];
                return (
                    Label: option.OptionName,
                    Value: (string?)(string.IsNullOrWhiteSpace(selection.Value) ? "Selected" : selection.Value));
            })
            .ToArray();
        if (rows.Length > 0)
            sections.Add(new SlipSection(number, heading, rows));
    }

    private static void AppendWordSection(StringBuilder builder, SlipSection section)
    {
        builder.Append("<table class=\"section-heading\"><tr><td class=\"section-number\">")
            .Append(WebUtility.HtmlEncode(section.Number))
            .Append("</td><td class=\"section-title\">")
            .Append(WebUtility.HtmlEncode(section.Heading))
            .Append("</td></tr></table>");

        if (section.NotesBody is not null)
        {
            builder.Append("<div class=\"notes\">")
                .Append(EncodeLines(section.NotesBody))
                .Append("</div>");
            return;
        }

        builder.Append("<table>");
        for (var index = 0; index < section.Rows.Count; index++)
        {
            var (label, value) = section.Rows[index];
            builder.Append("<tr class=\"data-row\"><td class=\"row-number\">")
                .Append(index + 1)
                .Append("</td><td class=\"row-label\">")
                .Append(WebUtility.HtmlEncode(label))
                .Append("</td><td class=\"row-value\">")
                .Append(EncodeLines(value))
                .Append("</td></tr>");
        }
        builder.Append("</table>");
    }

    private static void AddPdfSection(Section section, SlipSection slipSection)
    {
        var headingTable = section.AddTable();
        headingTable.Borders.Color = Color.FromRgb(220, 228, 243);
        headingTable.Borders.Width = 0.5;
        headingTable.Format.SpaceBefore = Unit.FromPoint(12);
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
        var number = headingRow.Cells[0].AddParagraph(slipSection.Number);
        number.Format.SpaceBefore = Unit.FromPoint(0);
        number.Format.SpaceAfter = Unit.FromPoint(0);
        headingRow.Cells[1].Shading.Color = Color.FromRgb(243, 247, 253);
        var heading = headingRow.Cells[1].AddParagraph(slipSection.Heading);
        heading.Format.Font.Bold = true;
        heading.Format.SpaceBefore = Unit.FromPoint(0);
        heading.Format.SpaceAfter = Unit.FromPoint(0);
        headingRow.Cells[1].Format.Font.Color = Color.FromRgb(7, 56, 183);
        headingRow.Cells[1].VerticalAlignment = VerticalAlignment.Center;

        if (slipSection.NotesBody is not null)
        {
            var notes = section.AddParagraph(slipSection.NotesBody);
            notes.Format.Borders.Color = Color.FromRgb(225, 230, 239);
            notes.Format.Borders.Width = 0.5;
            notes.Format.LeftIndent = Unit.FromPoint(10);
            notes.Format.RightIndent = Unit.FromPoint(10);
            notes.Format.Font.Size = 9;
            notes.Format.LineSpacingRule = LineSpacingRule.Multiple;
            notes.Format.LineSpacing = 1.1;
            notes.Format.KeepTogether = true;
            notes.Format.SpaceBefore = Unit.FromPoint(8);
            notes.Format.SpaceAfter = Unit.FromPoint(4);
            return;
        }

        var table = section.AddTable();
        table.Borders.Color = Color.FromRgb(225, 230, 239);
        table.Borders.Width = 0.5;
        table.Format.SpaceBefore = Unit.FromPoint(0);
        table.Format.SpaceAfter = Unit.FromPoint(0);
        table.TopPadding = Unit.FromPoint(6);
        table.BottomPadding = Unit.FromPoint(6);
        table.AddColumn(Unit.FromCentimeter(0.9));
        table.AddColumn(Unit.FromCentimeter(5.1));
        table.AddColumn(Unit.FromCentimeter(12.0));
        for (var index = 0; index < slipSection.Rows.Count; index++)
        {
            var (label, value) = slipSection.Rows[index];
            var row = table.AddRow();
            row.Cells[0].VerticalAlignment = VerticalAlignment.Center;
            row.Cells[1].VerticalAlignment = VerticalAlignment.Center;
            row.Cells[2].VerticalAlignment = VerticalAlignment.Center;
            row.Cells[0].AddParagraph((index + 1).ToString(CultureInfo.InvariantCulture))
                .Format.Alignment = ParagraphAlignment.Center;
            row.Cells[1].AddParagraph(label).Format.Font.Bold = true;
            row.Cells[2].AddParagraph(value ?? "");
        }
    }

    private static void AddPdfSectionSpacer(Section section)
    {
        var spacer = section.AddParagraph(" ");
        spacer.Format.Font.Size = 1;
        spacer.Format.LineSpacingRule = LineSpacingRule.Exactly;
        spacer.Format.LineSpacing = Unit.FromPoint(8);
        spacer.Format.SpaceBefore = Unit.FromPoint(0);
        spacer.Format.SpaceAfter = Unit.FromPoint(0);
    }

    private static void AppendWordOptions(
        StringBuilder builder,
        DirectorsOfficersQuoteDetails quote,
        IReadOnlyList<DirectorsOfficersOptionDto> catalog,
        string heading,
        string category)
    {
        var selected = quote.Options.Where(item => item.Selected).ToDictionary(item => item.OptionId);
        var selectedOptions = catalog
            .Where(item => item.Category == category && selected.ContainsKey(item.OptionId))
            .ToArray();
        if (selectedOptions.Length == 0)
            return;

        builder.Append("<h2>").Append(WebUtility.HtmlEncode(heading)).Append("</h2><table>");
        foreach (var option in selectedOptions)
        {
            var selection = selected[option.OptionId];
            builder.Append("<tr><th>")
                .Append(WebUtility.HtmlEncode(option.OptionName))
                .Append("</th><td>")
                .Append(string.IsNullOrWhiteSpace(selection.Value)
                    ? "Selected"
                    : EncodeLines(selection.Value))
                .Append("</td></tr>");
        }
        builder.Append("</table>");
    }

    private static void AddPdfRows(
        Section section,
        IReadOnlyList<(string Label, string? Value)> rows)
    {
        var table = CreatePdfTable(section);
        foreach (var (label, value) in rows)
        {
            var row = table.AddRow();
            row.Cells[0].Shading.Color = Color.FromRgb(238, 243, 248);
            row.Cells[0].AddParagraph(label).Format.Font.Bold = true;
            row.Cells[1].AddParagraph(value ?? "");
        }
    }

    private static void AddPdfOptions(
        Section section,
        DirectorsOfficersQuoteDetails quote,
        IReadOnlyList<DirectorsOfficersOptionDto> catalog,
        string heading,
        string category)
    {
        var selected = quote.Options.Where(item => item.Selected).ToDictionary(item => item.OptionId);
        var selectedOptions = catalog
            .Where(item => item.Category == category && selected.ContainsKey(item.OptionId))
            .ToArray();
        if (selectedOptions.Length == 0)
            return;

        var title = section.AddParagraph(heading);
        title.Format.Font.Bold = true;
        title.Format.Font.Size = 12;
        title.Format.SpaceBefore = Unit.FromPoint(12);
        var table = CreatePdfTable(section);
        foreach (var option in selectedOptions)
        {
            var selection = selected[option.OptionId];
            var row = table.AddRow();
            row.Cells[0].Shading.Color = Color.FromRgb(238, 243, 248);
            row.Cells[0].AddParagraph(option.OptionName).Format.Font.Bold = true;
            row.Cells[1].AddParagraph(string.IsNullOrWhiteSpace(selection.Value)
                ? "Selected"
                : selection.Value);
        }
    }

    private static Table CreatePdfTable(Section section)
    {
        var table = section.AddTable();
        table.Borders.Color = Color.FromRgb(213, 222, 234);
        table.Borders.Width = 0.5;
        table.AddColumn(Unit.FromCentimeter(5.2));
        table.AddColumn(Unit.FromCentimeter(11.0));
        return table;
    }

    private static string FormatAmount(decimal amount)
        => amount.ToString("N2", CultureInfo.InvariantCulture);

    private static string FormatDate(DateTime date)
        => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string FormatDateOrText(string? value)
    {
        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return FormatDate(date);
        return value ?? "";
    }

    private static string EncodeLines(string? value)
        => WebUtility.HtmlEncode(value ?? "").Replace("\r\n", "<br/>").Replace("\n", "<br/>");

    private static string BuildFileName(DirectorsOfficersQuoteDetails quote, string extension)
    {
        var safeNumber = string.Concat(quote.QuoteNumber.Select(character =>
            char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '_'));
        return $"DirectorsOfficers_{safeNumber}.{extension}";
    }

    private sealed record SlipSection(
        string Number,
        string Heading,
        IReadOnlyList<(string Label, string? Value)> Rows,
        string? NotesBody = null);
}

public sealed record DirectorsOfficersGeneratedFile(byte[] Content, string ContentType, string FileName);
