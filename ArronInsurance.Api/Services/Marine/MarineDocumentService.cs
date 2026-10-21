using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ArronInsurance.Api.DTOs;
using ClosedXML.Excel;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace ArronInsurance.Api.Services;

public sealed class MarineDocumentService
{
    public GeneratedDocument CreateExcel(MarineSlipResponse slip)
    {
        using var workbook = new XLWorkbook();
        AddRfqWorksheet(workbook, slip);
        AddAnnexureWorksheet(workbook, slip.Quotation.Locations);
        AddClaimsWorksheet(workbook, slip.Quotation.Claims);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new GeneratedDocument(
            stream.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            BuildFileName(slip, "xlsx"));
    }

    public GeneratedDocument CreateWord(MarineSlipResponse slip)
    {
        var builder = new StringBuilder(
            """
            <html xmlns:o="urn:schemas-microsoft-com:office:office"
                  xmlns:w="urn:schemas-microsoft-com:office:word"
                  xmlns="http://www.w3.org/TR/REC-html40">
            <head><meta charset="utf-8"/><style>
            body{font-family:Arial,Helvetica,sans-serif;color:#10184f;font-size:12px}
            h1{color:#0638bd;font-size:18px}
            h2{color:#0638bd;font-size:15px;border-bottom:2px solid #0638bd;padding-bottom:4px;margin-top:20px}
            h3{color:#123bb5;font-size:12px;margin:12px 0 5px}
            table{width:100%;border-collapse:collapse;table-layout:fixed;font-size:11px;margin-bottom:14px}
            th{background:#f3f7fd;color:#0a278d;border:1px solid #dce4f0;padding:7px;text-align:left}
            td{border:1px solid #dce4f0;padding:7px;vertical-align:top;word-wrap:break-word}
            .location-table,.claim-table{font-size:9px}
            .location-table th,.location-table td,.claim-table th,.claim-table td{padding:5px;text-align:center}
            .location-table tfoot td,.claim-table .claim-total td{background:#f5f8fc;font-weight:bold}
            </style></head><body>
            """);
        builder.Append("<h1>Marine Insurance Quotation Slip</h1>");

        foreach (var section in BuildSections(slip))
        {
            if (section.Title == "3. INSURED LOCATIONS - ANNEXURE")
                AppendWordLocations(builder, section.Title, slip.Quotation.Locations);
            else if (section.Title == "4. CLAIM EXPERIENCE")
                AppendWordClaims(builder, section.Title, slip.Quotation.Claims);
            else
                AppendWordSection(builder, section);
        }

        builder.Append("</body></html>");
        return new GeneratedDocument(
            Encoding.UTF8.GetBytes(builder.ToString()),
            "application/msword",
            BuildFileName(slip, "doc"));
    }

    public GeneratedDocument CreatePdf(MarineSlipResponse slip)
    {
        var document = new Document();
        document.Info.Title = $"Marine Quotation {slip.Quotation.QuoteId}/{slip.Quotation.QuotationId}";
        var normalStyle = document.Styles[StyleNames.Normal]
            ?? throw new InvalidOperationException("The PDF document's normal text style is unavailable.");
        normalStyle.Font.Name = "Arial";
        normalStyle.Font.Size = 9;
        normalStyle.ParagraphFormat.SpaceAfter = Unit.FromPoint(4);

        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.Orientation = Orientation.Landscape;
        section.PageSetup.LeftMargin = Unit.FromPoint(32);
        section.PageSetup.RightMargin = Unit.FromPoint(32);
        section.PageSetup.TopMargin = Unit.FromPoint(36);
        section.PageSetup.BottomMargin = Unit.FromPoint(36);
        var title = section.AddParagraph("MARINE INSURANCE QUOTATION SLIP");
        title.Format.Font.Size = 16;
        title.Format.Font.Bold = true;
        title.Format.Font.Color = Color.FromRgb(6, 56, 189);
        title.Format.SpaceAfter = Unit.FromPoint(12);

        foreach (var content in BuildSections(slip))
        {
            if (content.Title == "3. INSURED LOCATIONS - ANNEXURE")
                AddPdfLocations(section, content.Title, slip.Quotation.Locations);
            else if (content.Title == "4. CLAIM EXPERIENCE")
                AddPdfClaims(section, content.Title, slip.Quotation.Claims);
            else
                AddPdfSection(section, content);
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, closeStream: false);
        return new GeneratedDocument(stream.ToArray(), "application/pdf", BuildFileName(slip, "pdf"));
    }

    private static IReadOnlyList<DocumentSection> BuildSections(MarineSlipResponse slip)
    {
        var quote = slip.Quotation;
        var header = quote.Header;
        var details = quote.Details;
        var rfq = new List<DocumentRow>();
        Add(rfq, "Quote Number", Value(header, "Marine_QuoteNumber"));
        Add(rfq, "Insured Name", Value(header, "Marine_InsuredName"));
        Add(rfq, "Address", Value(header, "Marine_Address"));
        Add(rfq, "Additional Insured", Value(details, "Additional_Insured"));
        Add(rfq, "Email ID", Value(header, "Marine_EmailID"));
        Add(rfq, "Insurance Company", slip.InsuranceCompanyName);
        Add(rfq, "Policy Period", FormatPolicyPeriod(
            Value(details, "Marine_policy_period"),
            Value(details, "Marine_policy_period_too")));
        Add(rfq, "Type of Policy", Value(details, "Marine_Type_of_policy"));
        if (string.Equals(Value(details, "Marine_Type_of_policy"), "Sales Turn Over Policy", StringComparison.OrdinalIgnoreCase))
            Add(rfq, "STOP Applicability", Value(details, "Marine_STOPApply"));
        Add(rfq, "Sum Insured", FirstValue(details, "Marine_Total_Sum_Insured", "Marine_Amount"));
        Add(rfq, "Premium Payable", Value(details, "Marine_Premium_Payable"));

        var proposal = new List<DocumentRow>();
        Add(proposal, "Subject Matters", Value(details, "Marine_Description_of_Commodity"));
        Add(proposal, "Conveyance", Join(
            Value(details, "Marine_Conveyance"),
            Value(details, "Marine_Conveyance_Other")));
        if (IsTrue(details, "Chk_Purchase"))
            Add(proposal, "Inland (Purchase)", Value(details, "Domestic_Purchase"));
        Add(proposal, "Exports", Value(details, "Exports"));
        Add(proposal, "Imports", Value(details, "Imports"));
        if (IsTrue(details, "Chk_Cif"))
            Add(proposal, "CIF Import", Value(details, "CIF_Import"));
        Add(proposal, "Stock Transfer", Value(details, "Stock_Transfer"));
        Add(proposal, "Carrier", Value(details, "Carrier_Info"));
        Add(proposal, "Packing", Join(
            Value(details, "Marine_Details_of_Packing"),
            Value(details, "Marine_Details_of_Paking_Other")));

        var locations = quote.Locations.Select((location, index) => new DocumentRow(
            $"Location {index + 1}",
            JoinValues(
                ("Company", Value(location, "Marine_Company_Name")),
                ("Insured", Value(location, "Marine_Insured_Name")),
                ("Address", Value(location, "Address")),
                ("Import", Value(location, "Marine_Import")),
                ("Domestic", Value(location, "Marine_Domestic")),
                ("Export Sales", Value(location, "Marine_Exports_sales")),
                ("Domestic Sales", Value(location, "Marine_Domestic_sales")),
                ("Total Sum Insured", Value(location, "Marine_Total_Sum_Insured")))))
            .ToList();

        var claims = quote.Claims.Select((claim, index) => new DocumentRow(
            $"Claim {index + 1}",
            JoinValues(
                ("Company", Value(claim, "Company_Name")),
                ("Year", Value(claim, "Year")),
                ("Line of Business", Value(claim, "Line_of_Business")),
                ("Premium Paid", Value(claim, "Premium_paid_till")),
                ("Claim Paid", Value(claim, "Claim_Paid")),
                ("Outstanding", Value(claim, "Claim_Outstanding")),
                ("Incurred Claims", Value(claim, "Incurred_Claims")),
                ("Claim Experience", Value(claim, "Claim_experience")),
                ("Remarks", Value(claim, "Remarks")))))
            .ToList();

        var requirements = slip.SpecialRequirements
            .Select(item => new DocumentRow(item.Requirement, item.Condition))
            .ToList();
        var savedConditions = quote.SpecialConditions
            .Select(item => new DocumentRow(
                Value(item, "Condition"),
                Value(item, "Special_Requirements")))
            .Where(item => !string.IsNullOrWhiteSpace(item.Label))
            .ToList();
        var freeformConditions = quote.FreeformSpecialConditions
            .Select(item => new DocumentRow(item.Condition, item.Value))
            .ToList();

        var deductibleRows = new List<DocumentRow>();
        Add(
            deductibleRows,
            "Deductibles",
            FirstValue(details, "Excess", "Marine_Duty1", "Marine_Duty")
                ?? FirstValue(header, "Marine_Duty")
                ?? "No deductible recorded for this quotation.");
        var notes = new List<DocumentRow>();
        Add(notes, "Notes", Value(header, "Marine_Notes"));

        return
        [
            new("1. RFQ - MARINE", rfq),
            new("2. PROPOSAL DETAILS", proposal),
            new("3. INSURED LOCATIONS - ANNEXURE", locations),
            new("4. CLAIM EXPERIENCE", claims),
            new("5. CLAUSES", slip.Clauses.Select((item, index) => new DocumentRow((index + 1).ToString(CultureInfo.InvariantCulture), item)).ToList()),
            new("6. SPECIAL REQUIREMENTS", requirements),
            new("7. SPECIAL CONDITIONS", savedConditions.Concat(freeformConditions).ToList()),
            new("8. DEDUCTIBLES", deductibleRows),
            new("9. NOTES", notes)
        ];
    }

    private static void AddRfqWorksheet(XLWorkbook workbook, MarineSlipResponse slip)
    {
        var quote = slip.Quotation;
        var sheet = workbook.Worksheets.Add("RFQ-Marine");
        InitializeExcelSheet(sheet);
        sheet.Column(1).Width = 6;
        sheet.Column(2).Width = 32;
        sheet.Column(3).Width = 62;

        var companyNames = quote.Locations
            .Select(location => Value(location, "Marine_Company_Name").Trim())
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var titleName = companyNames.Length > 0
            ? string.Join(", ", companyNames)
            : Value(quote.Header, "Marine_InsuredName");

        var row = AddExcelSectionTitle(
            sheet,
            1,
            "REQUEST FOR QUOTE FOR MARINE INSURANCE PROGRAMME" +
            (string.IsNullOrWhiteSpace(titleName) ? "" : $" OF {CleanExcelText(titleName).ToUpperInvariant()}"),
            3);
        var number = 1;
        var details = quote.Details;
        var black = XLColor.Black;
        var border = XLColor.Black;
        var sectionBackground = XLColor.FromHtml("#C9D8F0");

        AddExcelNumberedRow(
            sheet,
            row++,
            ref number,
            "Insured",
            CleanExcelText(Value(quote.Header, "Marine_InsuredName")),
            black,
            border);
        AddExcelNumberedRow(
            sheet,
            row++,
            ref number,
            "Subject matter insured",
            CleanExcelText(Value(details, "Marine_Description_of_Commodity")),
            black,
            border);
        AddExcelNumberedRow(
            sheet,
            row++,
            ref number,
            "Conveyance",
            CleanExcelText(Join(
                Value(details, "Marine_Conveyance"),
                Value(details, "Marine_Conveyance_Other"))),
            black,
            border);

        var transitVoyage = JoinNonBlankLines(
        [
            ("Imports", Value(details, "Imports")),
            ("Exports", Value(details, "Exports")),
            ("Inland", Value(details, "Domestic_Purchase"))
        ]);
        AddExcelNumberedRow(
            sheet,
            row++,
            ref number,
            "Transit / Voyage Details",
            CleanExcelText(transitVoyage),
            black,
            border);

        var basisOfValuation = JoinNonBlankLines(
        [
            ("Import", Value(details, "Basic_Import_Valuation")),
            ("Export", Value(details, "Basic_Export_Valuation")),
            ("Inland", Value(details, "Basic_Domestic_Valuation")),
            ("IGM/IDM", Value(details, "Basic_IGM_Valuation"))
        ]);
        AddExcelNumberedRow(
            sheet,
            row++,
            ref number,
            "Basis of valuation",
            CleanExcelText(basisOfValuation),
            black,
            border);

        if (slip.Clauses.Count > 0)
        {
            row = AddExcelNumberedSectionHeader(
                sheet, row, ref number, "Clauses", "", sectionBackground, black, border);
            foreach (var clause in slip.Clauses)
            {
                AddExcelSubRow(sheet, row++, "", CleanExcelText(clause), black, border);
            }
        }

        row = AddExcelNumberedSectionHeader(
            sheet,
            row,
            ref number,
            "Sum Insured particulars (Break-up in Annexure)",
            "",
            sectionBackground,
            black,
            border);
        AddExcelSubRow(
            sheet,
            row++,
            "Annual Sum Insured",
            FormatAmount(ParseAmount(FirstValue(details, "Marine_Total_Sum_Insured", "Marine_Amount"))),
            black,
            border);
        AddExcelSubRow(
            sheet,
            row++,
            "Per Sending Limit",
            FormatLimitText(Value(details, "Marine_Per_Sending_Limit")),
            black,
            border);
        AddExcelSubRow(
            sheet,
            row++,
            "Per Location Limit",
            FormatLimitText(Value(details, "Marine_Limit_Per_Location")),
            black,
            border);

        var requirements = slip.SpecialRequirements;
        if (requirements.Count > 0)
        {
            row = AddExcelNumberedSectionHeader(
                sheet, row, ref number, "Special Requirements", "", sectionBackground, black, border);
            foreach (var requirement in requirements)
            {
                AddExcelSubRow(
                    sheet,
                    row++,
                    CleanExcelText(requirement.Condition),
                    CleanExcelText(requirement.Requirement),
                    black,
                    border,
                    centerLabel: true);
            }
        }

        var deductible = FirstValue(details, "Excess", "Marine_Duty1", "Marine_Duty");
        if (string.IsNullOrWhiteSpace(deductible))
            deductible = Value(quote.Header, "Marine_Duty");
        if (!string.IsNullOrWhiteSpace(deductible))
        {
            row = AddExcelNumberedSectionHeader(
                sheet, row, ref number, "Deductible", "", sectionBackground, black, border);
            AddExcelSubRow(sheet, row, "", CleanExcelText(deductible), black, border);
        }
    }

    private static void AddAnnexureWorksheet(
        XLWorkbook workbook,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> locations)
    {
        var sheet = workbook.Worksheets.Add("Marine Annexure");
        InitializeExcelSheet(sheet);
        sheet.Column(1).Width = 24;
        for (var column = 2; column <= 5; column++)
            sheet.Column(column).Width = 14;
        sheet.Column(6).Width = 16;

        var headings = new[] { "Company", "Import", "Domestic", "Exports Sales", "Domestic Sales", "TOTAL" };
        for (var column = 1; column <= headings.Length; column++)
        {
            var cell = sheet.Cell(1, column);
            cell.Value = headings[column - 1];
            StyleExcelHeader(cell);
        }
        sheet.Row(1).Height = 30;

        var dataStart = 2;
        var row = dataStart;
        foreach (var location in locations)
        {
            var amounts = GetLocationAmounts(location);
            sheet.Cell(row, 1).Value = CleanExcelText(Value(location, "Marine_Company_Name"));
            StyleExcelCell(sheet.Cell(row, 1), horizontal: XLAlignmentHorizontalValues.Left);
            for (var amountIndex = 0; amountIndex < 4; amountIndex++)
            {
                sheet.Cell(row, amountIndex + 2).Value = amounts[amountIndex];
                sheet.Cell(row, amountIndex + 2).Style.NumberFormat.Format = "₹ #,##0";
                StyleExcelCell(sheet.Cell(row, amountIndex + 2), horizontal: XLAlignmentHorizontalValues.Right);
            }
            sheet.Cell(row, 6).FormulaA1 = $"SUM(B{row}:E{row})";
            sheet.Cell(row, 6).Style.NumberFormat.Format = "₹ #,##0";
            StyleExcelCell(
                sheet.Cell(row, 6),
                bold: true,
                horizontal: XLAlignmentHorizontalValues.Right);
            sheet.Row(row).Height = 16;
            row++;
        }

        var dataEnd = row - 1;
        sheet.Cell(row, 1).Value = "TOTAL";
        StyleExcelCell(sheet.Cell(row, 1), bold: true, horizontal: XLAlignmentHorizontalValues.Left);
        if (dataEnd >= dataStart)
        {
            for (var column = 2; column <= 6; column++)
            {
                var letter = XLHelper.GetColumnLetterFromNumber(column);
                sheet.Cell(row, column).FormulaA1 = $"SUM({letter}{dataStart}:{letter}{dataEnd})";
                sheet.Cell(row, column).Style.NumberFormat.Format = "₹ #,##0";
                StyleExcelCell(
                    sheet.Cell(row, column),
                    bold: true,
                    horizontal: XLAlignmentHorizontalValues.Right);
            }
        }
        else
        {
            for (var column = 2; column <= 6; column++)
                StyleExcelCell(sheet.Cell(row, column), bold: true, horizontal: XLAlignmentHorizontalValues.Right);
        }
        sheet.Row(row).Height = 18;
    }

    private static void AddClaimsWorksheet(
        XLWorkbook workbook,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> claims)
    {
        var sheet = workbook.Worksheets.Add("Marine Claims");
        InitializeExcelSheet(sheet);
        sheet.Column(1).Width = 24;
        sheet.Column(2).Width = 20;
        sheet.Column(3).Width = 20;
        sheet.Column(4).Width = 16;

        sheet.Range(1, 1, 1, 4).Merge();
        sheet.Cell(1, 1).Value = "CLAIM EXPERIENCE IN THE EXPIRING POLICY";
        StyleExcelTitle(sheet.Range(1, 1, 1, 4));
        sheet.Row(1).Height = 20;
        if (claims.Count == 0)
            return;

        var headings = new[]
        {
            "Entity",
            "Premium Paid Till Date (₹)",
            "Incurred Claims (₹)",
            "Claim Experience"
        };
        for (var column = 1; column <= headings.Length; column++)
        {
            var cell = sheet.Cell(2, column);
            cell.Value = headings[column - 1];
            StyleExcelHeader(cell);
        }
        sheet.Row(2).Height = 28;

        var dataStart = 3;
        var row = dataStart;
        var groups = claims
            .GroupBy(
                claim => Value(claim, "Company_Name"),
                StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            var premium = group.Sum(claim => ParseAmount(Value(claim, "Premium_paid_till")));
            var incurred = group.Sum(claim => ParseAmount(Value(claim, "Incurred_Claims")));
            sheet.Cell(row, 1).Value = CleanExcelText(group.Key);
            StyleExcelCell(sheet.Cell(row, 1), horizontal: XLAlignmentHorizontalValues.Left);
            sheet.Cell(row, 2).Value = premium;
            sheet.Cell(row, 3).Value = incurred;
            sheet.Cell(row, 4).FormulaA1 = $"IFERROR(C{row}/B{row},0)";
            StyleExcelClaimValues(sheet, row, bold: false);
            sheet.Row(row).Height = 16;
            row++;
        }

        var dataEnd = row - 1;
        sheet.Cell(row, 1).Value = "TOTAL";
        StyleExcelCell(sheet.Cell(row, 1), bold: true, horizontal: XLAlignmentHorizontalValues.Left);
        sheet.Cell(row, 2).FormulaA1 = $"SUM(B{dataStart}:B{dataEnd})";
        sheet.Cell(row, 3).FormulaA1 = $"SUM(C{dataStart}:C{dataEnd})";
        sheet.Cell(row, 4).FormulaA1 = $"IFERROR(C{row}/B{row},0)";
        StyleExcelClaimValues(sheet, row, bold: true);
        sheet.Row(row).Height = 18;
    }

    private static void InitializeExcelSheet(IXLWorksheet sheet)
    {
        sheet.ShowGridLines = false;
        sheet.Style.Font.FontName = "Arial";
        sheet.Style.Font.FontSize = 10;
    }

    private static int AddExcelSectionTitle(
        IXLWorksheet sheet,
        int row,
        string text,
        int columnCount)
    {
        var titleRange = sheet.Range(row, 1, row, columnCount);
        titleRange.Merge();
        sheet.Cell(row, 1).Value = text;
        StyleExcelTitle(titleRange);
        sheet.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        sheet.Cell(row, 1).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        sheet.Cell(row, 1).Style.Alignment.WrapText = true;
        var lines = Math.Max(1, (int)Math.Ceiling(text.Length / 62d));
        sheet.Row(row).Height = 18 * lines + 6;
        return row + 1;
    }

    private static void AddExcelNumberedRow(
        IXLWorksheet sheet,
        int row,
        ref int number,
        string label,
        string value,
        XLColor fontColor,
        XLColor borderColor)
    {
        sheet.Cell(row, 1).Value = number++;
        StyleExcelCell(
            sheet.Cell(row, 1),
            fontColor,
            bold: true,
            borderColor: borderColor,
            horizontal: XLAlignmentHorizontalValues.Center);
        StyleExcelCell(sheet.Cell(row, 2), fontColor, bold: true, borderColor: borderColor);
        sheet.Cell(row, 2).Value = CleanExcelText(label);
        StyleExcelCell(sheet.Cell(row, 3), fontColor, borderColor: borderColor);
        sheet.Cell(row, 3).Value = CleanExcelText(value);
    }

    private static int AddExcelNumberedSectionHeader(
        IXLWorksheet sheet,
        int row,
        ref int number,
        string label,
        string rightNote,
        XLColor background,
        XLColor fontColor,
        XLColor borderColor)
    {
        sheet.Cell(row, 1).Value = number++;
        sheet.Cell(row, 2).Value = CleanExcelText(label);
        sheet.Cell(row, 3).Value = CleanExcelText(rightNote);
        for (var column = 1; column <= 3; column++)
        {
            var cell = sheet.Cell(row, column);
            cell.Style.Fill.BackgroundColor = background;
            StyleExcelCell(cell, fontColor, bold: true, borderColor: borderColor);
        }
        sheet.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        sheet.Cell(row, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        return row + 1;
    }

    private static void AddExcelSubRow(
        IXLWorksheet sheet,
        int row,
        string label,
        string value,
        XLColor fontColor,
        XLColor borderColor,
        bool centerLabel = false)
    {
        sheet.Cell(row, 1).Value = "";
        StyleExcelCell(sheet.Cell(row, 1), fontColor, borderColor: borderColor);
        sheet.Cell(row, 2).Value = CleanExcelText(label);
        StyleExcelCell(sheet.Cell(row, 2), fontColor, bold: true, borderColor);
        sheet.Cell(row, 3).Value = CleanExcelText(value);
        StyleExcelCell(sheet.Cell(row, 3), fontColor, borderColor: borderColor);
        if (centerLabel)
        {
            sheet.Cell(row, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            sheet.Cell(row, 2).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        }
    }

    private static void StyleExcelTitle(IXLRange range)
    {
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#C9D8F0");
        range.Style.Font.FontColor = XLColor.Black;
        range.Style.Font.Bold = true;
        range.Style.Font.FontSize = 12;
        ApplyExcelBorders(range, XLColor.Black);
    }

    private static void StyleExcelHeader(IXLCell cell)
    {
        cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#C9D8F0");
        StyleExcelCell(cell, XLColor.Black, bold: true, borderColor: XLColor.Black,
            horizontal: XLAlignmentHorizontalValues.Center);
        cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        cell.Style.Alignment.WrapText = true;
    }

    private static void StyleExcelCell(
        IXLCell cell,
        XLColor? fontColor = null,
        bool bold = false,
        XLColor? borderColor = null,
        XLAlignmentHorizontalValues? horizontal = null)
    {
        if (fontColor is not null)
            cell.Style.Font.FontColor = fontColor;
        cell.Style.Font.Bold = bold;
        cell.Style.Alignment.WrapText = true;
        cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        if (horizontal.HasValue)
            cell.Style.Alignment.Horizontal = horizontal.Value;
        ApplyExcelBorders(cell, borderColor ?? XLColor.Black);
    }

    private static void ApplyExcelBorders(IXLRange range, XLColor color)
    {
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.OutsideBorderColor = color;
    }

    private static void ApplyExcelBorders(IXLCell cell, XLColor color)
    {
        cell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
        cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        cell.Style.Border.LeftBorder = XLBorderStyleValues.Thin;
        cell.Style.Border.RightBorder = XLBorderStyleValues.Thin;
        cell.Style.Border.TopBorderColor = color;
        cell.Style.Border.BottomBorderColor = color;
        cell.Style.Border.LeftBorderColor = color;
        cell.Style.Border.RightBorderColor = color;
    }

    private static void StyleExcelClaimValues(IXLWorksheet sheet, int row, bool bold)
    {
        for (var column = 2; column <= 3; column++)
        {
            var cell = sheet.Cell(row, column);
            cell.Style.NumberFormat.Format = "₹ #,##0";
            StyleExcelCell(
                cell,
                XLColor.Black,
                bold: bold,
                borderColor: XLColor.Black,
                horizontal: XLAlignmentHorizontalValues.Right);
        }
        sheet.Cell(row, 4).Style.NumberFormat.Format = "0%";
        StyleExcelCell(
            sheet.Cell(row, 4),
            XLColor.Black,
            bold: bold,
            borderColor: XLColor.Black,
            horizontal: XLAlignmentHorizontalValues.Right);
    }

    private static string JoinNonBlankLines(IEnumerable<(string Label, string Value)> parts)
        => string.Join("\n\n", parts
            .Where(part => !string.IsNullOrWhiteSpace(part.Value))
            .Select(part => $"{part.Label} - {part.Value.Trim()}"));

    private static string FormatLimitText(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "0";
        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? value.ToString("N0", CultureInfo.InvariantCulture)
            : raw;
    }

    private static string CleanExcelText(string value)
    {
        if (string.IsNullOrEmpty(value))
            return "";
        var text = value
            .Replace("<br />", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br/>", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br>", "\n", StringComparison.OrdinalIgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(text, "<.*?>", "");
        return WebUtility.HtmlDecode(text);
    }

    private static void AppendWordSection(StringBuilder builder, DocumentSection section)
    {
        builder.Append("<h2>").Append(WebUtility.HtmlEncode(section.Title)).Append("</h2><table><tbody>");
        if (section.Rows.Count == 0)
        {
            builder.Append("<tr><td>No information recorded.</td></tr>");
        }
        else
        {
            foreach (var item in section.Rows)
            {
                builder.Append("<tr><th>")
                    .Append(WebUtility.HtmlEncode(item.Label))
                    .Append("</th><td>")
                    .Append(WebUtility.HtmlEncode(item.Value).Replace("\r\n", "<br/>").Replace("\n", "<br/>"))
                    .Append("</td></tr>");
            }
        }
        builder.Append("</tbody></table>");
    }

    private static void AppendWordLocations(
        StringBuilder builder,
        string title,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> locations)
    {
        builder.Append("<h2>").Append(WebUtility.HtmlEncode(title))
            .Append("</h2><table class=\"location-table\"><thead><tr>");
        foreach (var heading in LocationHeadings)
            builder.Append("<th>").Append(WebUtility.HtmlEncode(heading)).Append("</th>");
        builder.Append("</tr></thead><tbody>");

        var totals = new decimal[5];
        foreach (var (location, index) in locations.Select((value, index) => (value, index)))
        {
            var amounts = GetLocationAmounts(location);
            for (var amountIndex = 0; amountIndex < amounts.Length; amountIndex++)
                totals[amountIndex] += amounts[amountIndex];

            builder.Append("<tr><td>").Append(index + 1)
                .Append("</td><td>").Append(EncodeOrDash(Value(location, "Marine_Company_Name")))
                .Append("</td><td>").Append(EncodeOrDash(Value(location, "Marine_Insured_Name")))
                .Append("</td><td>").Append(EncodeOrDash(Value(location, "Address")));
            foreach (var amount in amounts)
                builder.Append("</td><td>").Append(FormatAmount(amount));
            builder.Append("</td></tr>");
        }

        if (locations.Count == 0)
            builder.Append("<tr><td colspan=\"9\">No insured locations are recorded for this quotation.</td></tr>");

        builder.Append("</tbody><tfoot><tr><td colspan=\"4\">TOTAL</td>");
        foreach (var total in totals)
            builder.Append("<td>").Append(FormatAmount(total)).Append("</td>");
        builder.Append("</tr></tfoot></table>");
    }

    private static void AppendWordClaims(
        StringBuilder builder,
        string title,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> claims)
    {
        builder.Append("<h2>").Append(WebUtility.HtmlEncode(title)).Append("</h2>");
        var cards = BuildClaimCards(claims);
        if (cards.Count == 0)
        {
            builder.Append("<p>No claim experience is recorded for this quotation.</p>");
            return;
        }

        builder.Append("<p>We have included below details of Claims Experience as per provided data.</p>");
        foreach (var card in cards)
        {
            builder.Append("<h3>").Append(WebUtility.HtmlEncode(card.Title))
                .Append("</h3><table class=\"claim-table\"><thead><tr>");
            foreach (var heading in ClaimHeadings)
                builder.Append("<th>").Append(WebUtility.HtmlEncode(heading)).Append("</th>");
            builder.Append("</tr></thead><tbody>");
            foreach (var row in card.Rows)
            {
                builder.Append(row.IsTotal ? "<tr class=\"claim-total\">" : "<tr>")
                    .Append("<td>").Append(WebUtility.HtmlEncode(row.Year))
                    .Append("</td><td>").Append(FormatAmount(row.Premium))
                    .Append("</td><td>").Append(FormatAmount(row.Incurred))
                    .Append("</td><td>").Append(FormatClaimExperience(row.Premium, row.Incurred, row.IsTotal))
                    .Append("</td></tr>");
            }
            builder.Append("</tbody></table>");
        }
    }

    private static void AddPdfSection(Section section, DocumentSection content)
    {
        var heading = section.AddParagraph(content.Title);
        heading.Format.Font.Bold = true;
        heading.Format.Font.Size = 12;
        heading.Format.Font.Color = Color.FromRgb(6, 56, 189);
        heading.Format.SpaceBefore = Unit.FromPoint(8);
        heading.Format.SpaceAfter = Unit.FromPoint(5);

        var table = section.AddTable();
        table.Borders.Color = Color.FromRgb(203, 213, 225);
        table.Borders.Width = Unit.FromPoint(0.5);
        table.AddColumn(Unit.FromCentimeter(7));
        table.AddColumn(Unit.FromCentimeter(20));
        if (content.Rows.Count == 0)
        {
            var emptyRow = table.AddRow();
            emptyRow.Cells[0].MergeRight = 1;
            emptyRow.Cells[0].AddParagraph("No information recorded.");
            emptyRow.TopPadding = Unit.FromPoint(4);
            emptyRow.BottomPadding = Unit.FromPoint(4);
            return;
        }

        foreach (var item in content.Rows)
        {
            var row = table.AddRow();
            row.Cells[0].AddParagraph(item.Label);
            row.Cells[1].AddParagraph(item.Value);
            row.Cells[0].Format.Font.Bold = true;
            row.TopPadding = Unit.FromPoint(4);
            row.BottomPadding = Unit.FromPoint(4);
        }
    }

    private static void AddPdfLocations(
        Section section,
        string title,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> locations)
    {
        AddPdfHeading(section, title);
        var table = CreatePdfTable(section, [0.9, 3.3, 3.2, 5.0, 2.5, 2.5, 2.5, 2.5, 2.9]);
        AddPdfTableHeader(table, LocationHeadings);

        var totals = new decimal[5];
        foreach (var (location, index) in locations.Select((value, index) => (value, index)))
        {
            var amounts = GetLocationAmounts(location);
            for (var amountIndex = 0; amountIndex < amounts.Length; amountIndex++)
                totals[amountIndex] += amounts[amountIndex];

            var row = table.AddRow();
            row.Cells[0].AddParagraph((index + 1).ToString(CultureInfo.InvariantCulture));
            row.Cells[1].AddParagraph(EncodeOrDash(Value(location, "Marine_Company_Name")));
            row.Cells[2].AddParagraph(EncodeOrDash(Value(location, "Marine_Insured_Name")));
            row.Cells[3].AddParagraph(EncodeOrDash(Value(location, "Address")));
            for (var amountIndex = 0; amountIndex < amounts.Length; amountIndex++)
                row.Cells[amountIndex + 4].AddParagraph(FormatAmount(amounts[amountIndex]));
            StylePdfDataRow(row);
        }

        if (locations.Count == 0)
        {
            var emptyRow = table.AddRow();
            emptyRow.Cells[0].MergeRight = 8;
            emptyRow.Cells[0].AddParagraph("No insured locations are recorded for this quotation.");
            StylePdfDataRow(emptyRow);
        }

        var totalRow = table.AddRow();
        totalRow.Cells[0].MergeRight = 3;
        totalRow.Cells[0].AddParagraph("TOTAL");
        for (var totalIndex = 0; totalIndex < totals.Length; totalIndex++)
            totalRow.Cells[totalIndex + 4].AddParagraph(FormatAmount(totals[totalIndex]));
        StylePdfDataRow(totalRow, isTotal: true);
    }

    private static void AddPdfClaims(
        Section section,
        string title,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> claims)
    {
        AddPdfHeading(section, title);
        var cards = BuildClaimCards(claims);
        if (cards.Count == 0)
        {
            section.AddParagraph("No claim experience is recorded for this quotation.");
            return;
        }

        section.AddParagraph("We have included below details of Claims Experience as per provided data.");
        foreach (var card in cards)
        {
            var cardHeading = section.AddParagraph(card.Title);
            cardHeading.Format.Font.Bold = true;
            cardHeading.Format.Font.Size = 10;
            cardHeading.Format.Font.Color = Color.FromRgb(18, 59, 181);
            cardHeading.Format.SpaceBefore = Unit.FromPoint(5);
            cardHeading.Format.SpaceAfter = Unit.FromPoint(3);

            var table = CreatePdfTable(section, [5.0, 7.4, 7.4, 5.0]);
            AddPdfTableHeader(table, ClaimHeadings);
            foreach (var claim in card.Rows)
            {
                var row = table.AddRow();
                row.Cells[0].AddParagraph(claim.Year);
                row.Cells[1].AddParagraph(FormatAmount(claim.Premium));
                row.Cells[2].AddParagraph(FormatAmount(claim.Incurred));
                row.Cells[3].AddParagraph(FormatClaimExperience(
                    claim.Premium,
                    claim.Incurred,
                    claim.IsTotal));
                StylePdfDataRow(row, isTotal: claim.IsTotal);
            }
        }
    }

    private static IReadOnlyList<ClaimCard> BuildClaimCards(
        IReadOnlyList<IReadOnlyDictionary<string, object?>> claims)
    {
        if (claims.Count == 0)
            return [];

        var cards = claims
            .GroupBy(
                claim => FirstValue(claim, "Company_Name") is { Length: > 0 } company
                    ? company
                    : "Unknown company",
                StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var rows = group
                    .OrderBy(claim => Value(claim, "Year"), StringComparer.OrdinalIgnoreCase)
                    .Select(claim => new ClaimTableRow(
                        FirstValue(claim, "Year") is { Length: > 0 } year ? year : "-",
                        ParseAmount(Value(claim, "Premium_paid_till")),
                        ParseAmount(Value(claim, "Incurred_Claims")),
                        false))
                    .ToList();
                rows.Add(new ClaimTableRow(
                    "TOTAL",
                    rows.Sum(row => row.Premium),
                    rows.Sum(row => row.Incurred),
                    true));
                return new ClaimCard(group.Key, rows);
            })
            .ToList();

        var consolidatedRows = claims
            .GroupBy(claim => Value(claim, "Year"), StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => new ClaimTableRow(
                string.IsNullOrWhiteSpace(group.Key) ? "-" : group.Key,
                group.Sum(claim => ParseAmount(Value(claim, "Premium_paid_till"))),
                group.Sum(claim => ParseAmount(Value(claim, "Incurred_Claims"))),
                false))
            .ToList();
        consolidatedRows.Add(new ClaimTableRow(
            "TOTAL",
            consolidatedRows.Sum(row => row.Premium),
            consolidatedRows.Sum(row => row.Incurred),
            true));
        cards.Add(new ClaimCard("TOTAL (Consolidated)", consolidatedRows));
        return cards;
    }

    private static void AddPdfHeading(Section section, string title)
    {
        var heading = section.AddParagraph(title);
        heading.Format.Font.Bold = true;
        heading.Format.Font.Size = 12;
        heading.Format.Font.Color = Color.FromRgb(6, 56, 189);
        heading.Format.SpaceBefore = Unit.FromPoint(8);
        heading.Format.SpaceAfter = Unit.FromPoint(5);
    }

    private static Table CreatePdfTable(Section section, IReadOnlyList<double> columnWidthsCm)
    {
        var table = section.AddTable();
        table.Borders.Color = Color.FromRgb(203, 213, 225);
        table.Borders.Width = Unit.FromPoint(0.5);
        foreach (var width in columnWidthsCm)
            table.AddColumn(Unit.FromCentimeter(width));
        return table;
    }

    private static void AddPdfTableHeader(Table table, IReadOnlyList<string> headings)
    {
        var row = table.AddRow();
        row.HeadingFormat = true;
        for (var index = 0; index < headings.Count; index++)
        {
            row.Cells[index].AddParagraph(headings[index]);
            row.Cells[index].Shading.Color = Color.FromRgb(243, 247, 253);
            row.Cells[index].Format.Font.Bold = true;
            row.Cells[index].Format.Font.Color = Color.FromRgb(10, 39, 141);
        }
        StylePdfDataRow(row);
    }

    private static void StylePdfDataRow(Row row, bool isTotal = false)
    {
        foreach (Cell? cell in row.Cells)
        {
            if (cell is null)
                continue;

            cell.VerticalAlignment = VerticalAlignment.Center;
            if (isTotal)
            {
                cell.Shading.Color = Color.FromRgb(245, 248, 252);
                cell.Format.Font.Bold = true;
            }
        }
        row.TopPadding = Unit.FromPoint(4);
        row.BottomPadding = Unit.FromPoint(4);
    }

    private static decimal[] GetLocationAmounts(IReadOnlyDictionary<string, object?> location)
    {
        var import = ParseAmount(Value(location, "Marine_Import"));
        var domestic = ParseAmount(Value(location, "Marine_Domestic"));
        var exportSales = ParseAmount(Value(location, "Marine_Exports_sales"));
        var domesticSales = ParseAmount(Value(location, "Marine_Domestic_sales"));
        return [import, domestic, exportSales, domesticSales, import + domestic + exportSales + domesticSales];
    }

    private static decimal ParseAmount(string value)
        => decimal.TryParse(
            value,
            NumberStyles.Number | NumberStyles.AllowCurrencySymbol,
            CultureInfo.InvariantCulture,
            out var amount)
            ? amount
            : 0m;

    private static string FormatAmount(decimal amount)
        => amount.ToString("N0", CultureInfo.GetCultureInfo("en-IN"));

    private static string FormatClaimExperience(decimal premium, decimal incurred, bool isTotal)
    {
        if (premium <= 0 && !isTotal)
            return "0%";
        return $"{(premium > 0 ? incurred / premium * 100 : 0):F2}%";
    }

    private static string EncodeOrDash(string value)
        => WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(value) ? "-" : value);

    private static readonly string[] LocationHeadings =
    [
        "Sr. No.",
        "Company Name",
        "Insured Name",
        "Address",
        "Import (₹)",
        "Domestic (₹)",
        "Export Sales (₹)",
        "Domestic Sales (₹)",
        "Total (₹)"
    ];

    private static readonly string[] ClaimHeadings =
    [
        "Year",
        "Premium Paid Till (₹)",
        "Incurred Claims (₹)",
        "Claim Experience"
    ];

    private static string BuildFileName(MarineSlipResponse slip, string extension)
    {
        var quoteNumber = Value(slip.Quotation.Header, "Marine_QuoteNumber");
        var identifier = string.IsNullOrWhiteSpace(quoteNumber)
            ? slip.Quotation.QuoteId.ToString(CultureInfo.InvariantCulture)
            : quoteNumber.Trim();
        var safeIdentifier = Regex.Replace(identifier, "[<>:\"/\\\\|?*\\x00-\\x1F]", "_");
        return $"Marine_GenerateSlip_{safeIdentifier}.{extension}";
    }

    private static void Add(List<DocumentRow> rows, string label, string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            rows.Add(new DocumentRow(label, value.Trim()));
    }

    private static string FirstValue(
        IReadOnlyDictionary<string, object?> values,
        params string[] keys)
    {
        foreach (var key in keys)
        {
            var value = Value(values, key);
            if (!string.IsNullOrWhiteSpace(value))
                return value;
        }
        return "";
    }

    private static string Value(IReadOnlyDictionary<string, object?> values, string key)
        => values.TryGetValue(key, out var value)
            ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
            : "";

    private static bool IsTrue(IReadOnlyDictionary<string, object?> values, string key)
        => values.TryGetValue(key, out var value) &&
            value is not null &&
            (value is bool flag
                ? flag
                : bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var parsed) && parsed);

    private static string Join(string first, string second)
        => string.IsNullOrWhiteSpace(first) ? second : string.IsNullOrWhiteSpace(second) ? first : $"{first} - {second}";

    private static string JoinValues(params (string Label, string Value)[] values)
        => string.Join(" | ", values
            .Where(item => !string.IsNullOrWhiteSpace(item.Value))
            .Select(item => $"{item.Label}: {item.Value}"));

    private static string FormatPolicyPeriod(string start, string end)
    {
        if (!DateTime.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var startDate))
            return Join(start, end);
        var formattedStart = startDate.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture);
        if (!DateTime.TryParse(end, CultureInfo.InvariantCulture, DateTimeStyles.None, out var endDate) ||
            endDate <= new DateTime(1800, 1, 1))
            return $"{formattedStart} to Till the end of transit";
        return $"{formattedStart} to {endDate:dd-MMM-yyyy} (Both Days Inclusive)";
    }

    private sealed record DocumentSection(string Title, IReadOnlyList<DocumentRow> Rows);
    private sealed record DocumentRow(string Label, string Value);
    private sealed record ClaimCard(string Title, IReadOnlyList<ClaimTableRow> Rows);
    private sealed record ClaimTableRow(string Year, decimal Premium, decimal Incurred, bool IsTotal);
}
