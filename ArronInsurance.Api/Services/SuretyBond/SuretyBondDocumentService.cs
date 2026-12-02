using System.Globalization;
using System.Net;
using System.Text;
using ArronInsurance.Api.DTOs.SuretyBond;
using ClosedXML.Excel;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace ArronInsurance.Api.Services.SuretyBond;

public sealed class SuretyBondDocumentService
{
    private const string ExcelContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public SuretyBondGeneratedFile Create(SuretyBondQuoteDetails quote, string format)
        => format switch
        {
            "xlsx" => CreateExcel(quote),
            "doc" => CreateWord(quote),
            "pdf" => CreatePdf(quote),
            _ => throw new ArgumentException("Format must be xlsx, doc, or pdf.")
        };

    public SuretyBondGeneratedFile CreateExcel(SuretyBondQuoteDetails quote)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Surety Bond RFQ");
        worksheet.Cell(1, 1).Value = "REQUEST FOR QUOTE FOR SURETY BOND";
        worksheet.Range(1, 1, 1, 3).Merge();
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 12;
        worksheet.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        worksheet.Cell(1, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");

        worksheet.Cell(3, 2).Value = "Particulars";
        worksheet.Cell(3, 3).Value = "Description";
        var header = worksheet.Range(3, 1, 3, 3);
        header.Style.Font.Bold = true;
        header.Style.Font.FontSize = 10;
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");

        var row = 4;
        var particulars = GetExcelRows(quote);
        foreach (var (label, value) in particulars)
        {
            worksheet.Cell(row, 1).Value = row - 3;
            worksheet.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            worksheet.Cell(row, 2).Value = label;
            worksheet.Cell(row, 2).Style.Font.Bold = true;
            worksheet.Cell(row, 3).Value = value;
            worksheet.Range(row, 1, row, 3).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            worksheet.Cell(row, 3).Style.Alignment.WrapText = true;
            row++;
        }

        row++;

        worksheet.Range(row, 1, row, 3).Merge();
        worksheet.Cell(row, 1).Value = "Supporting Documents";
        worksheet.Cell(row, 1).Style.Font.Bold = true;
        worksheet.Cell(row, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");
        row++;

        foreach (var (documentType, label) in SupportingDocumentTypes)
        {
            var fileNames = quote.Documents
                .Where(document => string.Equals(document.DocumentType, documentType, StringComparison.Ordinal))
                .Select(document => document.OriginalFileName)
                .ToArray();

            worksheet.Cell(row, 1).Value = row - 3;
            worksheet.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            worksheet.Cell(row, 2).Value = label;
            worksheet.Cell(row, 2).Style.Font.Bold = true;
            worksheet.Cell(row, 3).Value = fileNames.Length == 0
                ? "Not uploaded"
                : string.Join(Environment.NewLine, fileNames);
            worksheet.Cell(row, 3).Style.Alignment.WrapText = true;
            worksheet.Range(row, 1, row, 3).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            row++;
        }

        var content = worksheet.Range(1, 1, row - 1, 3);
        content.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        content.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        content.Style.Border.OutsideBorderColor = XLColor.Black;
        content.Style.Border.InsideBorderColor = XLColor.Black;
        content.Style.Font.FontName = "Arial";
        content.Style.Font.FontSize = 10;
        worksheet.Cell(1, 1).Style.Font.FontSize = 12;
        worksheet.Column(1).Width = 7;
        worksheet.Column(2).Width = 31;
        worksheet.Column(3).Width = 72;
        worksheet.Row(1).Height = 21;
        worksheet.Row(3).Height = 20;
        worksheet.Rows(4, row - 1).Style.Alignment.WrapText = true;
        worksheet.Rows(4, row - 1).AdjustToContents();
        worksheet.SheetView.ZoomScale = 90;
        worksheet.PageSetup.PagesWide = 1;
        worksheet.PageSetup.PrintAreas.Add(1, 1, row - 1, 3);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new SuretyBondGeneratedFile(
            stream.ToArray(),
            ExcelContentType,
            BuildFileName(quote, "xlsx"));
    }

    public SuretyBondGeneratedFile CreateWord(SuretyBondQuoteDetails quote)
    {
        var builder = new StringBuilder(
            """
            <html xmlns:o="urn:schemas-microsoft-com:office:office"
                  xmlns:w="urn:schemas-microsoft-com:office:word"
                  xmlns="http://www.w3.org/TR/REC-html40">
            <head><meta charset="utf-8"/><style>
            body{font-family:Arial,Helvetica,sans-serif;color:#14243a;font-size:12px}
            h1{color:#183b66;font-size:20px}
            table{width:100%;border-collapse:collapse}
            th,td{border:1px solid #d5deea;padding:8px;text-align:left;vertical-align:top}
            th{width:30%;background:#eef3f8}
            </style></head><body>
            <h1>Surety Bond RFQ</h1><table>
            """);
        foreach (var (label, value) in GetRows(quote))
        {
            builder.Append("<tr><th>")
                .Append(WebUtility.HtmlEncode(label))
                .Append("</th><td>")
                .Append(WebUtility.HtmlEncode(value).Replace("\r\n", "<br/>").Replace("\n", "<br/>"))
                .Append("</td></tr>");
        }
        builder.Append("</table><h2>Supporting documents</h2><ul>");
        foreach (var document in quote.Documents)
        {
            builder.Append("<li>")
                .Append(WebUtility.HtmlEncode(document.DocumentType))
                .Append(": ")
                .Append(WebUtility.HtmlEncode(document.OriginalFileName))
                .Append("</li>");
        }
        builder.Append("</ul></body></html>");

        return new SuretyBondGeneratedFile(
            Encoding.UTF8.GetBytes(builder.ToString()),
            "application/msword",
            BuildFileName(quote, "doc"));
    }

    public SuretyBondGeneratedFile CreatePdf(SuretyBondQuoteDetails quote)
    {
        var document = new Document();
        document.Info.Title = $"Surety Bond RFQ {quote.QuoteNumber}";
        var normalStyle = document.Styles[StyleNames.Normal]
            ?? throw new InvalidOperationException("The PDF document's normal text style is unavailable.");
        normalStyle.Font.Name = "Arial";
        normalStyle.Font.Size = 9;
        normalStyle.ParagraphFormat.SpaceAfter = Unit.FromPoint(4);

        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.LeftMargin = Unit.FromPoint(42);
        section.PageSetup.RightMargin = Unit.FromPoint(42);
        var title = section.AddParagraph("SURETY BOND RFQ");
        title.Format.Font.Size = 17;
        title.Format.Font.Bold = true;
        title.Format.Font.Color = Color.FromRgb(24, 59, 102);
        title.Format.SpaceAfter = Unit.FromPoint(12);

        var table = section.AddTable();
        table.Borders.Color = Color.FromRgb(213, 222, 234);
        table.Borders.Width = 0.5;
        table.AddColumn(Unit.FromCentimeter(5.2));
        table.AddColumn(Unit.FromCentimeter(11.0));
        foreach (var (label, value) in GetRows(quote))
        {
            var row = table.AddRow();
            row.Cells[0].Shading.Color = Color.FromRgb(238, 243, 248);
            row.Cells[0].AddParagraph(label).Format.Font.Bold = true;
            row.Cells[1].AddParagraph(value);
        }

        var documentsHeader = section.AddParagraph("Supporting documents");
        documentsHeader.Format.Font.Bold = true;
        documentsHeader.Format.Font.Size = 12;
        documentsHeader.Format.SpaceBefore = Unit.FromPoint(12);
        foreach (var item in quote.Documents)
            section.AddParagraph($"- {item.DocumentType}: {item.OriginalFileName}");

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, closeStream: false);
        return new SuretyBondGeneratedFile(stream.ToArray(), "application/pdf", BuildFileName(quote, "pdf"));
    }

    private static IReadOnlyList<(string Label, string Value)> GetRows(SuretyBondQuoteDetails quote) =>
    [
        ("Quote Number", quote.QuoteNumber),
        ("Project Details", quote.ProjectDetails),
        ("Bidding Company", quote.BiddingCompany),
        ("Beneficiary", quote.Beneficiary),
        ("RFP/LOA Details", quote.RfpLoaDetails),
        ("Beneficiary Address", quote.BeneficiaryAddress),
        ("Contract Value", FormatAmount(quote.ContractValue)),
        ("Project Tenor", quote.ProjectTenor),
        ("Tender ID", quote.TenderId),
        ("Bond Type", quote.BondType),
        ("Bond Value", FormatAmount(quote.BondValue)),
        ("Bond Tenor", quote.BondTenor),
        ("Notes", quote.Notes),
        ("Bond Submission Date", FormatDate(quote.SubmissionDate)),
        ("Bond Start Date", FormatDate(quote.StartDate)),
        ("Bond End Date", FormatDate(quote.EndDate)),
        ("Status", quote.Status),
        ("Created On", quote.CreatedOn.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture))
    ];

    private static IReadOnlyList<(string Label, string Value)> GetExcelRows(SuretyBondQuoteDetails quote) =>
    [
        ("Project Details", quote.ProjectDetails),
        ("Project Tenor", quote.ProjectTenor),
        ("Bidding Company", quote.BiddingCompany),
        ("Beneficiary", quote.Beneficiary),
        ("Beneficiary Address", quote.BeneficiaryAddress),
        ("RFP/LOA Details", quote.RfpLoaDetails),
        ("Contract Value", FormatAmount(quote.ContractValue)),
        ("Tender ID", quote.TenderId),
        ("Bond Type", quote.BondType),
        ("Bond Value", FormatAmount(quote.BondValue)),
        ("Bond Tenor", quote.BondTenor),
        ("Notes", quote.Notes),
        ("Bond Submission Date", FormatExcelDate(quote.SubmissionDate)),
        ("Bond Start Date", FormatExcelDate(quote.StartDate)),
        ("Bond End Date", FormatExcelDate(quote.EndDate))
    ];

    private static readonly (string DocumentType, string Label)[] SupportingDocumentTypes =
    [
        ("TenderDetails", "Tender details"),
        ("Corrigendum", "Corrigendum"),
        ("DraftBondWording", "Draft bond wording"),
        ("NFA", "NFA")
    ];

    private static string FormatAmount(decimal? amount)
        => amount?.ToString("N2", CultureInfo.InvariantCulture) ?? "";

    private static string FormatDate(DateTime? date)
        => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

    private static string FormatExcelDate(DateTime? date)
        => date?.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) ?? "";

    private static string BuildFileName(SuretyBondQuoteDetails quote, string extension)
    {
        var safeNumber = string.Concat(quote.QuoteNumber.Select(character =>
            char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '_'));
        return $"SuretyBond_{safeNumber}.{extension}";
    }
}
