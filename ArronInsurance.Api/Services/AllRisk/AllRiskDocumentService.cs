using System.Net;
using System.Text;
using ArronInsurance.Api.DTOs.AllRisk;
using ClosedXML.Excel;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace ArronInsurance.Api.Services.AllRisk;

public sealed class AllRiskDocumentService
{
    private static readonly XLColor HeaderColor = XLColor.FromHtml("#D7E6F4");

    public AllRiskGeneratedDocument CreateExcel(AllRiskSlipResponse slip)
    {
        var quote = slip.Quote;
        var template = GetTemplate(quote.ProductId);
        using var workbook = new XLWorkbook();

        var rfq = workbook.Worksheets.Add(GetRfqSheetName(quote.ProductId));
        rfq.Range(1, 1, 1, 3).Merge();
        rfq.Cell(1, 1).Value = template.Title;
        rfq.Cell(1, 1).Style.Font.Bold = true;
        rfq.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        rfq.Cell(1, 1).Style.Fill.BackgroundColor = HeaderColor;

        SetExcelRow(rfq, 3, ["", "Particulars", "Description"], header: true);
        var detailRows = GetRfqRows(quote, template);
        for (var index = 0; index < detailRows.Count; index++)
        {
            var row = index + 4;
            rfq.Cell(row, 1).Value = index + 1;
            rfq.Cell(row, 2).Value = detailRows[index].Label;
            rfq.Cell(row, 3).Value = detailRows[index].Value;
            rfq.Cell(row, 2).Style.Font.Bold = true;
        }

        var sortedLocations = quote.Locations.OrderBy(location => location.LocationNo).ToArray();
        var premiumTitleRow = detailRows.Count + 5;
        var premiumHeaderRow = premiumTitleRow + 1;
        rfq.Cell(premiumTitleRow, 1).Value = detailRows.Count + 1;
        rfq.Cell(premiumTitleRow, 2).Value = "Premium calculation";
        rfq.Range(premiumTitleRow, 1, premiumTitleRow, 3).Style.Font.Bold = true;
        rfq.Range(premiumTitleRow, 1, premiumTitleRow, 3).Style.Fill.BackgroundColor = HeaderColor;
        SetExcelRow(rfq, premiumHeaderRow, ["", "Plant", "Premium before GST"], header: true);

        var premiumRow = premiumHeaderRow + 1;
        foreach (var location in sortedLocations)
        {
            rfq.Cell(premiumRow, 2).Value = GetPlantName(location);
            WriteOptionalAmount(rfq.Cell(premiumRow, 3), GetLocationPremium(location, quote.ProductId));
            premiumRow++;
        }
        premiumRow++;
        rfq.Cell(premiumRow, 2).Value = "TOTAL";
        rfq.Cell(premiumRow, 3).Value = quote.TotalPremium;
        rfq.Cell(premiumRow, 2).Style.Font.Bold = true;
        rfq.Cell(premiumRow, 3).Style.Font.Bold = true;
        rfq.Cell(premiumRow, 3).Style.NumberFormat.Format = "#,##0.00";
        rfq.Range(premiumHeaderRow + 1, 2, premiumRow, 3).Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Left;
        rfq.Range(3, 1, premiumRow, 3).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        rfq.Range(3, 1, premiumRow, 3).Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        rfq.Column(1).Width = 6;
        rfq.Column(2).Width = 28;
        rfq.Column(3).Width = 58;
        rfq.Rows(1, premiumRow).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        rfq.Rows(1, premiumRow).Style.Alignment.WrapText = true;

        var annexure = workbook.Worksheets.Add("Annexure");
        var isAllRisk = quote.ProductId == 50;
        var annexureHeaders = isAllRisk
            ? new[]
            {
                "Plant", "Co. Name", "Address", "Configuration", "Net Premium", "STFI Premium", "EQ Premium"
            }
            : new[]
            {
                "Plant", "Co. Name", "Address", "Configuration", "Turnover", "Paid-Up Capital", "Net Premium"
            };
        var annexureColumnCount = annexureHeaders.Length;
        SetExcelRow(annexure, 1, annexureHeaders, header: true);
        var turnoverValues = quote.Locations
            .Select(location => GetTurnover(location, quote.ProductId))
            .ToArray();
        var capitalValues = quote.Locations.Select(location => location.PaidUpCapital).ToArray();
        for (var index = 0; index < sortedLocations.Length; index++)
        {
            var row = index + 2;
            var location = sortedLocations[index];
            annexure.Cell(row, 1).Value = GetPlantName(location);
            annexure.Cell(row, 2).Value = location.EntityName;
            annexure.Cell(row, 3).Value = location.Address ?? "";
            annexure.Cell(row, 4).Value = location.Configuration ?? "";
            if (isAllRisk)
            {
                WriteOptionalAmount(annexure.Cell(row, 5), location.NetPremium);
                WriteOptionalAmount(annexure.Cell(row, 6), location.StfiPremium);
                WriteOptionalAmount(annexure.Cell(row, 7), location.EqPremium);
            }
            else
            {
                WriteOptionalAmount(annexure.Cell(row, 5), GetTurnover(location, quote.ProductId));
                WriteOptionalAmount(annexure.Cell(row, 6), location.PaidUpCapital);
                WriteOptionalAmount(annexure.Cell(row, 7), location.NetPremium);
            }
        }
        var totalRow = sortedLocations.Length + 2;
        annexure.Cell(totalRow, 1).Value = "TOTAL";
        annexure.Cell(totalRow, 1).Style.Font.Bold = true;
        if (isAllRisk)
        {
            WriteOptionalAmount(annexure.Cell(totalRow, 5), SumOptional(quote.Locations.Select(location => location.NetPremium)));
            WriteOptionalAmount(annexure.Cell(totalRow, 6), SumOptional(quote.Locations.Select(location => location.StfiPremium)));
            WriteOptionalAmount(annexure.Cell(totalRow, 7), SumOptional(quote.Locations.Select(location => location.EqPremium)));
        }
        else
        {
            WriteOptionalAmount(annexure.Cell(totalRow, 5), SumOptional(turnoverValues));
            WriteOptionalAmount(annexure.Cell(totalRow, 6), SumOptional(capitalValues));
            WriteOptionalAmount(annexure.Cell(totalRow, 7), SumOptional(quote.Locations.Select(location => location.NetPremium)));
        }
        annexure.Range(1, 1, totalRow, annexureColumnCount).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        annexure.Range(1, 1, totalRow, annexureColumnCount).Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        annexure.Columns(1, annexureColumnCount).AdjustToContents(8, 60);
        annexure.Columns(2, 2).Width = 32;
        annexure.Columns(3, 4).Width = 32;
        annexure.Column(7).Width = 16;
        if (isAllRisk)
            annexure.Columns(5, 6).Width = 16;
        else
            // PL values use #,##0.00 formatting and can exceed the default auto-sized width.
            annexure.Columns(5, 6).Width = 22;
        annexure.Rows(1, totalRow).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        annexure.Rows(1, totalRow).Style.Alignment.WrapText = true;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new AllRiskGeneratedDocument(
            stream.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            GetExportFileName(quote, template, "xlsx"));
    }

    public AllRiskGeneratedDocument CreateWord(AllRiskSlipResponse slip)
    {
        var quote = slip.Quote;
        var details = GetSlipDetailRows(quote);
        var locationTable = GetLocationTableData(quote);
        var builder = new StringBuilder(
            """
            <html><head><meta charset="utf-8"/><style>
            body{font-family:Arial,sans-serif;color:#10184f;font-size:12px}
            h2{color:#2a6ab1;font-size:16px;text-transform:uppercase;margin:16px 0 8px}
            table{width:100%;border-collapse:collapse;margin-bottom:16px;table-layout:fixed}
            td,th{border:1px solid #dce4f0;padding:7px;text-align:left;vertical-align:top;overflow-wrap:anywhere}
            th{background:#f3f7fd;color:#0a278d}
            .detail-number{width:5%;text-align:center}
            .detail-label{width:30%;font-weight:bold;background:#f8fafc}
            .location-table{font-size:9px}
            .location-table th,.location-table td{text-align:center;padding:5px 4px}
            .location-table td.left{text-align:left}
            .total{font-weight:bold;background:#f5f8fc}
            </style></head><body><h2>Quotation Details</h2><table>
            """);
        for (var index = 0; index < details.Count; index++)
            AddWordRow(builder, index + 1, details[index].Label, details[index].Value);

        var columnWidths = quote.ProductId == 50
            ? new[] { 5, 14, 7, 9, 10, 8, 8, 8, 15, 16 }
            : new[] { 5, 14, 7, 9, 8, 8, 10, 8, 15, 16 };
        builder.Append("</table><h2>Location-wise Details</h2><table class=\"location-table\"><colgroup>");
        foreach (var width in columnWidths)
            builder.Append("<col style=\"width:").Append(width).Append("%\">");
        builder.Append("</colgroup><thead><tr>");
        foreach (var heading in locationTable.Headers)
            builder.Append("<th>").Append(Encode(heading)).Append("</th>");
        builder.Append("</tr></thead><tbody>");
        foreach (var row in locationTable.Rows)
        {
            builder.Append("<tr>");
            for (var index = 0; index < row.Length; index++)
            {
                var leftAligned = index == 1 || index >= row.Length - 2;
                builder.Append(leftAligned ? "<td class=\"left\">" : "<td>")
                    .Append(Encode(row[index]))
                    .Append("</td>");
            }
            builder.Append("</tr>");
        }
        builder.Append("</tbody><tfoot><tr class=\"total\">");
        builder.Append("<td colspan=\"4\">TOTAL</td>");
        for (var index = 4; index < locationTable.TotalRow.Length - 2; index++)
            builder.Append("<td>").Append(Encode(locationTable.TotalRow[index])).Append("</td>");
        builder.Append("<td colspan=\"2\"></td>");
        builder.Append("</tr></tfoot></table>");
        if (!string.IsNullOrWhiteSpace(quote.Notes))
        {
            builder.Append("<h2>Notes</h2><p>")
                .Append(Encode(quote.Notes).Replace("\r\n", "<br>").Replace("\n", "<br>"))
                .Append("</p>");
        }
        builder.Append("</body></html>");

        return new AllRiskGeneratedDocument(
            Encoding.UTF8.GetBytes(builder.ToString()),
            "application/msword",
            GetExportFileName(quote, GetTemplate(quote.ProductId), "doc"));
    }

    public AllRiskGeneratedDocument CreatePdf(AllRiskSlipResponse slip)
    {
        var quote = slip.Quote;
        var details = GetSlipDetailRows(quote);
        var locationTableData = GetLocationTableData(quote);
        var document = new Document();
        document.Info.Title = $"AllRisk Quotation {quote.QuoteNumber}";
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
        section.PageSetup.TopMargin = Unit.FromPoint(36);
        section.PageSetup.BottomMargin = Unit.FromPoint(36);

        var headingColor = Color.FromRgb(6, 56, 189);
        var tableHeaderBackground = headingColor;
        var tableBorderColor = Color.FromRgb(203, 213, 225);
        var alternateRowBackground = Color.FromRgb(245, 248, 253);
        var totalRowBackground = Color.FromRgb(230, 238, 250);

        AddPdfSectionHeading(section, "1", GetRfqPdfHeading(quote.ProductId), headingColor);
        var table = section.AddTable();
        SetPdfTableStyle(table);
        table.Borders.Color = tableBorderColor;
        table.AddColumn(Unit.FromCentimeter(8.3));
        table.AddColumn(Unit.FromCentimeter(19.4));
        for (var index = 0; index < details.Count; index++)
        {
            var row = table.AddRow();
            row.TopPadding = Unit.FromPoint(6);
            row.BottomPadding = Unit.FromPoint(6);
            row.Cells[0].Shading.Color = Color.FromRgb(243, 247, 253);
            row.Cells[0].Format.Font.Color = Color.FromRgb(10, 39, 141);
            row.Cells[0].Format.Font.Bold = true;
            row.Cells[0].AddParagraph(details[index].Label);
            row.Cells[1].AddParagraph(details[index].Value ?? "");
        }

        AddPdfSectionHeading(section, "2", "ANNEXURE - Location Wise Details", headingColor);
        var locationTable = section.AddTable();
        SetPdfTableStyle(locationTable);
        locationTable.Borders.Color = tableBorderColor;
        var columnWidths = quote.ProductId == 50
            ? new[] { 1.27, 3.56, 1.78, 2.29, 2.54, 2.03, 2.03, 2.03, 3.81, 4.06 }
            : new[] { 1.27, 3.56, 1.78, 2.29, 2.03, 2.03, 2.54, 2.03, 3.81, 4.06 };
        foreach (var width in columnWidths)
            locationTable.AddColumn(Unit.FromCentimeter(width));
        var header = locationTable.AddRow();
        header.HeadingFormat = true;
        header.Format.Font.Bold = true;
        header.Format.Font.Size = 8;
        header.Format.Font.Color = Colors.White;
        header.Shading.Color = tableHeaderBackground;
        header.Format.Alignment = ParagraphAlignment.Center;
        header.TopPadding = Unit.FromPoint(7);
        header.BottomPadding = Unit.FromPoint(7);
        for (var index = 0; index < locationTableData.Headers.Length; index++)
        {
            var paragraph = header.Cells[index].AddParagraph(locationTableData.Headers[index]);
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            header.Cells[index].VerticalAlignment = VerticalAlignment.Center;
        }
        var locationIndex = 0;
        foreach (var values in locationTableData.Rows)
        {
            var row = locationTable.AddRow();
            row.TopPadding = Unit.FromPoint(5);
            row.BottomPadding = Unit.FromPoint(5);
            if (locationIndex++ % 2 == 1)
                row.Shading.Color = alternateRowBackground;
            for (var index = 0; index < values.Length; index++)
            {
                var paragraph = row.Cells[index].AddParagraph(values[index]);
                paragraph.Format.Font.Size = 8;
                row.Cells[index].VerticalAlignment = VerticalAlignment.Center;
            }
        }
        var totalRow = locationTable.AddRow();
        totalRow.TopPadding = Unit.FromPoint(6);
        totalRow.BottomPadding = Unit.FromPoint(6);
        totalRow.Format.Font.Bold = true;
        totalRow.Format.Font.Color = Color.FromRgb(10, 39, 141);
        totalRow.Shading.Color = totalRowBackground;
        totalRow.Cells[0].MergeRight = 3;
        totalRow.Cells[0].AddParagraph("TOTAL").Format.Font.Bold = true;
        for (var index = 4; index < locationTableData.TotalRow.Length - 2; index++)
            totalRow.Cells[index].AddParagraph(locationTableData.TotalRow[index]).Format.Font.Bold = true;

        if (!string.IsNullOrWhiteSpace(quote.Notes))
        {
            AddPdfSectionHeading(section, "3", "NOTES", headingColor, keepWithNext: true);
            var notes = section.AddParagraph(quote.Notes.Replace("\r\n", "\n"));
            notes.Format.KeepTogether = true;
            notes.Format.SpaceAfter = Unit.FromPoint(4);
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream);
        return new AllRiskGeneratedDocument(
            stream.ToArray(),
            "application/pdf",
            GetExportFileName(quote, GetTemplate(quote.ProductId), "pdf"));
    }

    private static List<(string Label, string Value)> GetRfqRows(
        AllRiskQuoteResponse quote,
        SlipTemplate template)
    {
        var policyType = GetPolicyType(quote, template);
        return
        [
            ("Name of Insured", quote.InsuredName),
            ("Address", "Various, As per Annexure"),
            ("Additional Insured", "TBA"),
            ("Occupation", quote.Occupancy),
            ("Type of Policy", policyType),
            ("Policy Period", $"{quote.InceptionDate:dd/MM/yyyy} to {quote.ExpiryDate:dd/MM/yyyy} (Both Days Inclusive)"),
            ("Subject Matter Insured", quote.SubjectMatterInsured),
            ("Coverage", quote.Coverage),
            ("Sum Insured", "Refer Annexure")
        ];
    }

    private static List<(string Label, string Value)> GetSlipDetailRows(AllRiskQuoteResponse quote)
    {
        var productName = quote.ProductId switch
        {
            40 => "Public Liability Insurance - Industrial Policy",
            41 => "Public Liability Insurance - Non-industrial Policy",
            42 => "Public Liability Insurance - Act Policy",
            50 => "All Risk Insurance Policy",
            _ => throw new ArgumentOutOfRangeException(nameof(quote), "Unsupported AllRisk product.")
        };
        var details = new List<(string Label, string Value)>
        {
            ("Quote Number", quote.QuoteNumber),
            ("Name of Insured", quote.InsuredName),
            ("Type of Policy", string.IsNullOrWhiteSpace(quote.TypeOfPolicy) ? productName : quote.TypeOfPolicy)
        };

        if (quote.ProductId != 50 && quote.AssociatedProductId.HasValue)
        {
            var associatedProduct = quote.DepartmentId.HasValue
                ? $"{quote.DepartmentId.Value} / {quote.AssociatedProductId.Value}"
                : quote.AssociatedProductId.Value.ToString();
            details.Add(("Associated Product (Department / Product ID)", associatedProduct));
        }

        details.AddRange(
        [
            ("Insurance Company", quote.InsuranceCompanyName),
            ("Policy Period", $"{FormatDate(quote.InceptionDate)} to {FormatDate(quote.ExpiryDate)}"),
            ("Occupancy", quote.Occupancy),
            ("Subject Matter Insured", quote.SubjectMatterInsured),
            ("Coverage", quote.Coverage),
            ("Sum Insured (Rs.)", FormatAmount(quote.SumInsured))
        ]);
        return details;
    }

    private static LocationTableData GetLocationTableData(AllRiskQuoteResponse quote)
    {
        var columns = quote.ProductId switch
        {
            50 => new[]
            {
                new LocationColumn("Location No.", location => location.LocationNo.ToString(), null),
                new LocationColumn("Company Name", location => location.EntityName, null),
                new LocationColumn("Company Code", location => location.CoCode, null),
                new LocationColumn("Type of Plant", location => location.TypeOfPlant ?? "", null),
                new LocationColumn("Annual Turnover (Rs.)", location => FormatOptionalAmount(location.AnnualTurnover), location => location.AnnualTurnover),
                new LocationColumn("Net Premium", location => FormatOptionalAmount(location.NetPremium), location => location.NetPremium),
                new LocationColumn("STFI Premium", location => FormatOptionalAmount(location.StfiPremium), location => location.StfiPremium),
                new LocationColumn("EQ Premium", location => FormatOptionalAmount(location.EqPremium), location => location.EqPremium),
                new LocationColumn("Address", location => location.Address ?? "", null),
                new LocationColumn("Configuration", location => location.Configuration ?? "", null)
            },
            40 or 41 or 42 => new[]
            {
                new LocationColumn("Location No.", location => location.LocationNo.ToString(), null),
                new LocationColumn("Company Name", location => location.EntityName, null),
                new LocationColumn("Company Code", location => location.CoCode, null),
                new LocationColumn("Type of Plant", location => location.TypeOfPlant ?? "", null),
                new LocationColumn("Paid Up Capital", location => FormatOptionalAmount(location.PaidUpCapital), location => location.PaidUpCapital),
                new LocationColumn("Turnover", location => FormatOptionalAmount(location.Turnover), location => location.Turnover),
                new LocationColumn("Limit of Liability (AOA)", location => FormatOptionalAmount(location.LimitOfLiability), location => location.LimitOfLiability),
                new LocationColumn("Net Premium", location => FormatOptionalAmount(location.NetPremium), location => location.NetPremium),
                new LocationColumn("Address", location => location.Address ?? "", null),
                new LocationColumn("Configuration", location => location.Configuration ?? "", null)
            },
            _ => throw new ArgumentOutOfRangeException(nameof(quote), "Unsupported AllRisk product.")
        };
        var locations = quote.Locations.OrderBy(location => location.LocationNo).ToArray();
        var rows = locations
            .Select(location => columns.Select(column => column.GetValue(location)).ToArray())
            .ToArray();
        var totals = new string[columns.Length];
        totals[0] = "";
        totals[1] = "";
        totals[2] = "";
        totals[3] = "";
        for (var index = 4; index < columns.Length - 2; index++)
        {
            var total = SumOptional(locations.Select(location => columns[index].GetAmount!(location)));
            totals[index] = FormatOptionalAmount(total);
        }
        totals[^2] = "";
        totals[^1] = "";
        return new LocationTableData(columns.Select(column => column.Header).ToArray(), rows, totals);
    }

    private static string FormatAmount(decimal amount) =>
        amount.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("en-IN"));

    private static string FormatDate(DateOnly date) =>
        date.ToString("dd-MMM-yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GB"));

    private static SlipTemplate GetTemplate(int productId) => productId switch
    {
        40 => new(
            "REQUEST FOR QUOTE FOR RENEWAL OF PUBLIC LIABILITY (INDUSTRIAL) POLICIES",
            "Public Liability Insurance - Industrial Policy",
            "Public Liability (Industrial) Policy"),
        41 => new(
            "REQUEST FOR QUOTE FOR RENEWAL OF PUBLIC LIABILITY (NON-INDUSTRIAL) POLICIES",
            "Public Liability Insurance - Non-industrial Policy",
            "Public Liability (Non-industrial) Policy"),
        42 => new(
            "REQUEST FOR QUOTE FOR RENEWAL OF PUBLIC LIABILITY (ACT) POLICIES",
            "Public Liability Insurance - Act Policy",
            "Public Liability (Act) Policy"),
        50 => new(
            "REQUEST FOR QUOTE FOR RENEWAL OF ALL RISK POLICIES",
            "All Risk Insurance Policy",
            "All Risk Insurance Policy"),
        _ => throw new ArgumentOutOfRangeException(nameof(productId), "Unsupported AllRisk product.")
    };

    private static decimal? GetTurnover(AllRiskQuoteLocation location, int productId) =>
        productId == 50 ? location.AnnualTurnover : location.Turnover;

    private static decimal? GetLocationPremium(AllRiskQuoteLocation location, int productId)
    {
        if (productId == 50 &&
            (!location.NetPremium.HasValue ||
             !location.StfiPremium.HasValue ||
             !location.EqPremium.HasValue))
            return null;

        return SumOptional([location.NetPremium, location.StfiPremium, location.EqPremium]);
    }

    private static string FormatOptionalAmount(decimal? amount) =>
        amount?.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("en-IN")) ?? "-";

    private static decimal? SumOptional(IEnumerable<decimal?> values)
    {
        var presentValues = values.Where(value => value.HasValue).Select(value => value!.Value).ToArray();
        return presentValues.Length == 0 ? null : presentValues.Sum();
    }

    private static void SetExcelRow(IXLWorksheet worksheet, int row, string[] values, bool header)
    {
        for (var column = 0; column < values.Length; column++)
            worksheet.Cell(row, column + 1).Value = values[column];
        if (header)
        {
            var range = worksheet.Range(row, 1, row, values.Length);
            range.Style.Font.Bold = true;
            range.Style.Fill.BackgroundColor = HeaderColor;
            range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }
    }

    private static void WriteOptionalAmount(IXLCell cell, decimal? amount)
    {
        if (amount.HasValue)
        {
            cell.Value = amount.Value;
            cell.Style.NumberFormat.Format = "#,##0.00";
        }
        else
        {
            cell.Value = "-";
        }
    }

    private static string GetRfqSheetName(int productId) => productId switch
    {
        40 => "RFQ - PL(Industrial)",
        41 => "RFQ - PL(Non-Ind)",
        42 => "RFQ - PL(Act)",
        50 => "RFQ - All Risk",
        _ => "RFQ"
    };

    private static void AddWordRow(StringBuilder builder, int number, string label, string? value) =>
        builder.Append("<tr><td class=\"detail-number\">").Append(number)
            .Append("</td><th class=\"detail-label\">").Append(Encode(label)).Append("</th><td>")
            .Append(Encode(value)).Append("</td></tr>");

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
        row.Cells[0].Format.Alignment = ParagraphAlignment.Center;
        row.Cells[0].Format.Font.Size = 10;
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

    private static string GetRfqPdfHeading(int productId) => productId switch
    {
        40 => "RFQ - PUBLIC LIABILITY (INDUSTRIAL)",
        41 => "RFQ - PUBLIC LIABILITY (NON-INDUSTRIAL)",
        42 => "RFQ - PUBLIC LIABILITY (ACT)",
        50 => "RFQ - ALL RISK",
        _ => throw new ArgumentOutOfRangeException(nameof(productId), "Unsupported AllRisk product.")
    };

    private static string GetPlantName(AllRiskQuoteLocation location) =>
        string.IsNullOrWhiteSpace(location.TypeOfPlant)
            ? $"Plant {location.LocationNo}"
            : location.TypeOfPlant;

    private static string Encode(string? value) => WebUtility.HtmlEncode(value ?? "");

    private static string SafeFileName(string quoteNumber, long quoteId)
    {
        var value = string.IsNullOrWhiteSpace(quoteNumber) ? $"Quote_{quoteId}" : quoteNumber.Trim();
        var safe = new string(value.Where(char.IsLetterOrDigit).ToArray());
        return string.IsNullOrWhiteSpace(safe) ? $"Quote_{quoteId}" : safe;
    }

    private static string GetExportFileName(
        AllRiskQuoteResponse quote,
        SlipTemplate template,
        string extension)
    {
        var policyType = quote.ProductId switch
        {
            40 => "PL_Industrial",
            41 => "PL_NonIndustrial",
            42 => "PL_Act",
            50 => "AllRisk",
            _ => "Policy"
        };
        var safePolicyType = new string(policyType
            .Where(char.IsLetterOrDigit)
            .ToArray());
        if (string.IsNullOrWhiteSpace(safePolicyType))
            safePolicyType = "Policy";

        return $"{safePolicyType}_Quotation_{SafeFileName(quote.QuoteNumber, quote.QuoteId)}.{extension}";
    }

    private static string GetPolicyType(AllRiskQuoteResponse quote, SlipTemplate template) =>
        string.IsNullOrWhiteSpace(quote.TypeOfPolicy) ||
        quote.TypeOfPolicy.Equals(template.ProductName, StringComparison.OrdinalIgnoreCase)
            ? template.PolicyType
            : quote.TypeOfPolicy;

    private sealed record SlipTemplate(
        string Title,
        string ProductName,
        string PolicyType);

    private sealed record LocationColumn(
        string Header,
        Func<AllRiskQuoteLocation, string> GetValue,
        Func<AllRiskQuoteLocation, decimal?>? GetAmount);

    private sealed record LocationTableData(
        string[] Headers,
        string[][] Rows,
        string[] TotalRow);
}
