using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using ArronInsurance.Api.Models.Engineering;
using iTextSharp.text;
using iTextSharp.text.pdf;
using OfficeOpenXml;
using OfficeOpenXml.Style;

namespace ArronInsurance.Api.Services.Engineering;

public interface IEngineeringAboveGenerateSlipExportService
{
    byte[] BuildExcel(EngineeringAboveGenerateSlipViewModel model);
    byte[] BuildWord(EngineeringAboveGenerateSlipViewModel model);
    byte[] BuildPdf(EngineeringAboveGenerateSlipViewModel model);
}

/// <summary>
/// Export service for the Engineering Above Risk (EAR) Generate Slip page.
///
/// Excel  : EPPlus 8.x
/// Word   : Word-compatible HTML document (.doc), same approach as the working IAR export
/// PDF    : iTextSharp.LGPLv2.Core
///
/// The service does not change quotation/business data. It only formats the already-loaded
/// Generate Slip view model for download or for email attachments.
/// </summary>
public sealed class EngineeringAboveGenerateSlipExportService
    : IEngineeringAboveGenerateSlipExportService
{
    private static readonly CultureInfo India = new("hi-IN");

    private static readonly System.Drawing.Color BlueFill =
        System.Drawing.Color.FromArgb(201, 216, 240);

    private static readonly System.Drawing.Color BlueText =
        System.Drawing.Color.FromArgb(7, 56, 183);

    private static readonly System.Drawing.Color Black =
        System.Drawing.Color.Black;

    // ---------------------------------------------------------------------
    // EXCEL
    // ---------------------------------------------------------------------

    public byte[] BuildExcel(EngineeringAboveGenerateSlipViewModel model)
    {
        if (model == null)
            throw new ArgumentNullException(nameof(model));

        ExcelPackage.License.SetNonCommercialPersonal("Deepak Dubey");

        using var package = new ExcelPackage();

        // Keep the Excel structure/design aligned with the legacy
        // Engineering_Above_GenerateSlip.aspx.cs BuildExcelExport():
        //   1. RFQ sheet
        //   2. One project sheet per project
        //
        // No new premium/location/add-on/clauses sheets are introduced.
        BuildExcelRfqSheet(package, model);
        BuildExcelProjectSheets(package, model);

        return package.GetAsByteArray();
    }

    private static void BuildExcelRfqSheet(
        ExcelPackage package,
        EngineeringAboveGenerateSlipViewModel model)
    {
        var ws = package.Workbook.Worksheets.Add("RFQ");

        ws.View.ShowGridLines = false;
        ws.Cells.Style.Font.Name = "Arial";
        ws.Cells.Style.Font.Size = 10;

        // Legacy ASPX BuildExcelExport uses three visible columns.
        ws.Column(1).Width = 6;
        ws.Column(2).Width = 32;
        ws.Column(3).Width = 65;

        int row = 1;

        // -------------------------------------------------------------
        // RFQ TITLE
        // -------------------------------------------------------------
        ws.Cells[row, 1, row, 3].Merge = true;

        string projectTitle = FirstProjectName(model);

        ws.Cells[row, 1].Value =
            $"RFQ For {(!string.IsNullOrWhiteSpace(projectTitle)
                ? projectTitle
                : (!string.IsNullOrWhiteSpace(model.ProjectDescription)
                    ? model.ProjectDescription
                    : "Erection All Risks Policy"))} of {model.InsuredName}";

        StyleExcelTitle(ws.Cells[row, 1, row, 3]);
        ws.Row(row).Height = 24;

        row += 2;

        WriteLegacyRfqRow(ws, ref row, "", "Quote Number",
            model.UniqueNumber);

        // -------------------------------------------------------------
        // RFQ 1 - 14
        // -------------------------------------------------------------
        WriteLegacyRfqRow(ws, ref row, "1", "Project Name",
            projectTitle);

        WriteLegacyRfqRow(ws, ref row, "2", "Brief Scope of work",
            model.ProjectDescription);

        WriteLegacyRfqRow(ws, ref row, "3", "Name of Insured:",
            model.InsuredName);

        WriteLegacyRfqRow(ws, ref row, "4", "Additional Insured",
            "TBA");

        WriteLegacyRfqRow(ws, ref row, "5", "Location of risk",
            model.Address);

        WriteLegacyRfqRow(ws, ref row, "6", "Surrounding exposures",
            "NONE");

        WriteLegacyRfqRow(ws, ref row, "7", "Brief profile of Project",
            model.ProjectDescription);

        WriteLegacyRfqRow(ws, ref row, "8", "Claim details",
            "Fresh Proposal");

        WriteLegacyRfqRow(ws, ref row, "9", "Type of Policy",
            string.IsNullOrWhiteSpace(model.PolicyType)
                ? "Erection All Risks Policy"
                : model.PolicyType);

        // Coverage is now populated from the saved EAR quotation.
        // Keep the existing RFQ row, position, and formatting unchanged.
        WriteLegacyRfqRow(ws, ref row, "10", "Coverage",
            model.Coverage ?? string.Empty);

        WriteLegacyRfqRow(ws, ref row, "11",
            "Policy Period ( testing period included)",
            BuildPolicyPeriodText(model));

        WriteLegacyRfqRow(ws, ref row, "12", "Testing period",
            "No additional testing period required");

        WriteLegacyRfqRow(ws, ref row, "13",
            "Extended maintenance period",
            "12 Months ");

        WriteLegacyRfqRow(ws, ref row, "14",
            "Project Sum insured",
            Money(model.ProjectCost));

        // -------------------------------------------------------------
        // 15 - ADD ON COVERS
        // -------------------------------------------------------------
        WriteLegacySectionRow(ws, ref row, "15", "Add On covers");

        foreach (var addon in model.Addons ??
                              new List<EngineeringAboveGenerateSlipAddon>())
        {
            WriteLegacyValueRow(
                ws,
                ref row,
                addon.Name,
                addon.Value);
        }

        // -------------------------------------------------------------
        // 16 - CLAUSES
        // -------------------------------------------------------------
        WriteLegacySectionRow(ws, ref row, "16", "Clauses");

        foreach (var clause in model.Clauses ??
                               new List<EngineeringAboveGenerateSlipClause>())
        {
            // Legacy ASPX puts the clause text in column C.
            //WriteLegacyColumnCRow(
            //    ws,
            //    ref row,
            //    clause.Name); hz 

            WriteLegacyValueRow(
        ws,
        ref row,
        clause.Name,
        clause.Value);
        }

        // -------------------------------------------------------------
        // 17 - SPECIAL REQUIREMENTS
        // -------------------------------------------------------------
        WriteLegacySectionRow(
            ws,
            ref row,
            "17",
            "Special requirements");

        foreach (var condition in model.SpecialConditions ??
                                  new List<string>())
        {
            if (string.IsNullOrWhiteSpace(condition))
                continue;

            WriteLegacyColumnCRow(
                ws,
                ref row,
                condition);
        }

        // -------------------------------------------------------------
        // 18 - PREMIUM
        // -------------------------------------------------------------
        WriteLegacyDetailRow(
            ws,
            ref row,
            "18",
            "Premium (Excl. GST)",
            "Detailed calculation to be provided along with quote slip");

        // -------------------------------------------------------------
        // 19 - DEDUCTIBLES
        // -------------------------------------------------------------
        WriteLegacySectionRow(
            ws,
            ref row,
            "19",
            "Deductibles");

        foreach (var deductible in model.Deductibles ??
                                   new List<EngineeringAboveGenerateSlipDeductible>())
        {
            // Model property is Description, not Name.
            WriteLegacyValueRow(
                ws,
                ref row,
                deductible.Description,
                deductible.Value);
        }

        // -------------------------------------------------------------
        // 20 - PLACEMENT DETAILS
        // -------------------------------------------------------------
        //WriteLegacySectionRow(
        //    ws,
        //    ref row,
        //    "20",
        //    "Placement details");

        //foreach (var placement in new[]
        //{
        //    "Quote Capacity",
        //    "Type of Placement - Treaty or Facultative or Both",
        //    "Treaty lead Reinsurer",
        //    "Facultative lead Reinsurer if any",
        //    "RI Slip in case of facultative to be submitted along with the quote"
        //})
        //{
        //    WriteLegacyColumnCRow(
        //        ws,
        //        ref row,
        //        placement);
        //} hz

        // -------------------------------------------------------------
        // 21 - INTERMEDIARY
        // -------------------------------------------------------------
        WriteLegacyDetailRow(
            ws,
            ref row,
            "21",
            "Intermediary",
            "The policy will be placed through an intermediary. Details will be provided subsequently");

        if (ws.Dimension != null)
        {
            ws.Dimension.Style.Font.Name = "Arial";
            ws.Dimension.Style.Font.Size = 10;
            ws.Dimension.Style.VerticalAlignment =
                ExcelVerticalAlignment.Top;
            ws.Dimension.Style.WrapText = true;
        }

        ws.PrinterSettings.FitToPage = true;
        ws.PrinterSettings.FitToWidth = 1;
        ws.PrinterSettings.FitToHeight = 0;
    }

    private static void BuildExcelProjectSheets(
        ExcelPackage package,
        EngineeringAboveGenerateSlipViewModel model)
    {
        int projectIndex = 0;

        foreach (var project in model.Projects ??
                                 new List<EngineeringAboveProjectGroup>())
        {
            string sheetName = SanitizeReferenceSheetName(
                project.ProjectName,
                projectIndex++);

            var ws = package.Workbook.Worksheets.Add(sheetName);

            ws.View.ShowGridLines = false;
            ws.Cells.Style.Font.Name = "Arial";
            ws.Cells.Style.Font.Size = 10;

            // Legacy visible project-sheet layout:
            // A = left margin
            // B = Sr No
            // C = Headings
            // D = Inputs (in Cr.)
            ws.Column(1).Width = 4;
            ws.Column(2).Width = 10;
            ws.Column(3).Width = 55;
            ws.Column(4).Width = 22;

            int row = 1;

            // ---------------------------------------------------------
            // TITLE
            // ---------------------------------------------------------
            ws.Cells[row, 2, row, 4].Merge = true;
            ws.Cells[row, 2].Value = "Details for EAR Policy";

            StyleProjectHeader(ws.Cells[row, 2, row, 4]);
            ws.Row(row).Height = 22;
            row++;

            // ---------------------------------------------------------
            // PROJECT NAME
            // ---------------------------------------------------------
            ws.Cells[row, 2, row, 4].Merge = true;
            ws.Cells[row, 2].Value =
                string.IsNullOrWhiteSpace(project.ProjectName)
                    ? "Project"
                    : project.ProjectName;

            StyleProjectHeader(ws.Cells[row, 2, row, 4]);
            ws.Row(row).Height = 20;
            row++;

            // ---------------------------------------------------------
            // HEADERS
            // ---------------------------------------------------------
            ws.Cells[row, 2].Value = "Sr No";
            ws.Cells[row, 3].Value = "Headings";
            ws.Cells[row, 4].Value = "Inputs (in Cr.)";

            StyleProjectHeader(ws.Cells[row, 2, row, 4]);

            ws.Cells[row, 2].Style.HorizontalAlignment =
                ExcelHorizontalAlignment.Center;
            ws.Cells[row, 3].Style.HorizontalAlignment =
                ExcelHorizontalAlignment.Center;
            ws.Cells[row, 4].Style.HorizontalAlignment =
                ExcelHorizontalAlignment.Center;

            ws.Row(row).Height = 20;
            row++;

            // ---------------------------------------------------------
            // PROJECT DETAIL ROWS
            // ---------------------------------------------------------
            var rows = project.Rows ??
                       new List<EngineeringAboveProjectDetailRow>();

            int firstDataRow = row;

            foreach (var item in rows)
            {
                // The total is generated below, as done by the legacy
                // Excel export.
                if (item.IsTotal)
                    continue;

                ws.Cells[row, 2].Value = item.SrNo ?? string.Empty;
                ws.Cells[row, 3].Value = item.Heading ?? string.Empty;
                ws.Cells[row, 4].Value = item.Amount;

                ws.Cells[row, 4].Style.Numberformat.Format = "#,##0.0";

                // Legacy ASPX highlights main/category rows.
                bool mainRow = IsLegacyMainProjectRow(item.SrNo);

                if (mainRow)
                    StyleProjectCategory(ws.Cells[row, 2, row, 4]);
                else
                    StyleProjectDataRow(ws.Cells[row, 2, row, 4]);

                ws.Cells[row, 2].Style.HorizontalAlignment =
                    ExcelHorizontalAlignment.Center;
                ws.Cells[row, 3].Style.HorizontalAlignment =
                    ExcelHorizontalAlignment.Left;
                ws.Cells[row, 4].Style.HorizontalAlignment =
                    ExcelHorizontalAlignment.Right;

                row++;
            }

            // ---------------------------------------------------------
            // TOTAL SUM INSURED
            // ---------------------------------------------------------
            ws.Cells[row, 2].Value = string.Empty;
            ws.Cells[row, 3].Value = "Total Sum Insured";

            decimal total = project.TotalAmount;

            if (total == 0m)
            {
                total = rows
                    .Where(x => !x.IsTotal)
                    .Sum(x => x.Amount);
            }

            ws.Cells[row, 4].Value = total;
            ws.Cells[row, 4].Style.Numberformat.Format = "#,##0.0";

            StyleProjectCategory(ws.Cells[row, 2, row, 4]);

            ws.Cells[row, 3].Style.HorizontalAlignment =
                ExcelHorizontalAlignment.Left;
            ws.Cells[row, 4].Style.HorizontalAlignment =
                ExcelHorizontalAlignment.Right;

            ws.Row(row).Height = 20;

            // Print layout.
            ws.PrinterSettings.FitToPage = true;
            ws.PrinterSettings.FitToWidth = 1;
            ws.PrinterSettings.FitToHeight = 0;
        }
    }

    private static void WriteLegacyRfqRow(
        ExcelWorksheet ws,
        ref int row,
        string number,
        string label,
        string? value)
    {
        ws.Cells[row, 1].Value = number;
        ws.Cells[row, 2].Value = label;
        ws.Cells[row, 3].Value = value ?? string.Empty;

        ws.Cells[row, 1].Style.Font.Bold = true;
        ws.Cells[row, 2].Style.Font.Bold = true;

        ws.Cells[row, 1].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Center;
        ws.Cells[row, 1].Style.VerticalAlignment =
            ExcelVerticalAlignment.Top;

        ws.Cells[row, 2].Style.VerticalAlignment =
            ExcelVerticalAlignment.Top;
        ws.Cells[row, 3].Style.VerticalAlignment =
            ExcelVerticalAlignment.Top;

        ws.Cells[row, 1, row, 3].Style.WrapText = true;

        ApplyExcelBorder(
            ws.Cells[row, 1, row, 3],
            ExcelBorderStyle.Thin);

        SetLegacyRowHeight(ws, row, value);

        row++;
    }

    private static void WriteLegacyDetailRow(
        ExcelWorksheet ws,
        ref int row,
        string number,
        string label,
        string? value)
    {
        WriteLegacyRfqRow(ws, ref row, number, label, value);
    }

    private static void WriteLegacySectionRow(
        ExcelWorksheet ws,
        ref int row,
        string number,
        string heading)
    {
        ws.Cells[row, 1].Value = number;
        ws.Cells[row, 2].Value = heading;
        ws.Cells[row, 3].Value = string.Empty;

        ws.Cells[row, 1].Style.Font.Bold = true;
        ws.Cells[row, 2].Style.Font.Bold = true;

        ws.Cells[row, 1].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Center;

        ws.Cells[row, 1, row, 3].Style.VerticalAlignment =
            ExcelVerticalAlignment.Center;
        ws.Cells[row, 1, row, 3].Style.WrapText = true;

        ApplyExcelBorder(
            ws.Cells[row, 1, row, 3],
            ExcelBorderStyle.Thin);

        ws.Row(row).Height = 20;
        row++;
    }

    private static void WriteLegacyValueRow(
        ExcelWorksheet ws,
        ref int row,
        string? label,
        string? value)
    {
        ws.Cells[row, 2].Value = label ?? string.Empty;
        ws.Cells[row, 3].Value = value ?? string.Empty;

        ws.Cells[row, 2, row, 3].Style.WrapText = true;
        ws.Cells[row, 2, row, 3].Style.VerticalAlignment =
            ExcelVerticalAlignment.Top;

        ApplyExcelBorder(
            ws.Cells[row, 1, row, 3],
            ExcelBorderStyle.Thin);

        SetLegacyRowHeight(ws, row, value);
        row++;
    }

    private static void WriteLegacyColumnCRow(
        ExcelWorksheet ws,
        ref int row,
        string? value)
    {
        ws.Cells[row, 3].Value = value ?? string.Empty;

        ws.Cells[row, 3].Style.WrapText = true;
        ws.Cells[row, 3].Style.VerticalAlignment =
            ExcelVerticalAlignment.Top;

        ApplyExcelBorder(
            ws.Cells[row, 1, row, 3],
            ExcelBorderStyle.Thin);

        SetLegacyRowHeight(ws, row, value);
        row++;
    }

    private static void StyleExcelTitle(ExcelRange range)
    {
        range.Style.Font.Name = "Arial";
        range.Style.Font.Size = 10;
        range.Style.Font.Bold = true;

        range.Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Center;
        range.Style.VerticalAlignment =
            ExcelVerticalAlignment.Center;
        range.Style.WrapText = true;

        range.Style.Fill.PatternType =
            ExcelFillStyle.Solid;
        range.Style.Fill.BackgroundColor.SetColor(
            System.Drawing.Color.FromArgb(201, 216, 240));

        ApplyExcelBorder(
            range,
            ExcelBorderStyle.Thin);
    }

    private static void StyleProjectHeader(ExcelRange range)
    {
        range.Style.Font.Name = "Arial";
        range.Style.Font.Size = 10;
        range.Style.Font.Bold = true;

        range.Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Center;
        range.Style.VerticalAlignment =
            ExcelVerticalAlignment.Center;
        range.Style.WrapText = true;

        range.Style.Fill.PatternType =
            ExcelFillStyle.Solid;
        range.Style.Fill.BackgroundColor.SetColor(
            System.Drawing.Color.FromArgb(217, 217, 217)); // #D9D9D9

        ApplyExcelBorder(
            range,
            ExcelBorderStyle.Thin);
    }

    private static void StyleProjectCategory(ExcelRange range)
    {
        range.Style.Font.Bold = true;
        range.Style.VerticalAlignment =
            ExcelVerticalAlignment.Center;
        range.Style.WrapText = true;

        range.Style.Fill.PatternType =
            ExcelFillStyle.Solid;
        range.Style.Fill.BackgroundColor.SetColor(
            System.Drawing.Color.FromArgb(189, 215, 238));

        ApplyExcelBorder(
            range,
            ExcelBorderStyle.Thin);
    }

    private static void StyleProjectDataRow(ExcelRange range)
    {
        range.Style.VerticalAlignment =
            ExcelVerticalAlignment.Center;
        range.Style.WrapText = true;

        ApplyExcelBorder(
            range,
            ExcelBorderStyle.Thin);
    }

    private static void ApplyExcelBorder(
        ExcelRange range,
        ExcelBorderStyle style)
    {
        range.Style.Border.Top.Style = style;
        range.Style.Border.Bottom.Style = style;
        range.Style.Border.Left.Style = style;
        range.Style.Border.Right.Style = style;
    }

    private static void SetLegacyRowHeight(
        ExcelWorksheet ws,
        int row,
        string? value)
    {
        int lines = CountLines(value);

        if (lines >= 12)
            ws.Row(row).Height = Math.Min(180, 15 * lines);
        else if (lines >= 5)
            ws.Row(row).Height = Math.Min(102.75, 15 * lines);
        else if (lines >= 3)
            ws.Row(row).Height = Math.Min(54, 18 * lines);
        else if (lines == 2)
            ws.Row(row).Height = 30;
        else
            ws.Row(row).Height = 20;
    }

    private static bool IsLegacyMainProjectRow(string? srNo)
    {
        if (string.IsNullOrWhiteSpace(srNo))
            return false;

        // Legacy EAR Excel makes one-digit SR_No rows bold/category rows.
        string value = srNo.Trim();

        return value.Length == 1 &&
               char.IsDigit(value[0]);
    }

    private static int CountLines(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return 1;

        return value
            .Replace("\r\n", "\n")
            .Replace("\r", "\n")
            .Split('\n')
            .Length;
    }

    private static string FirstProjectName(
        EngineeringAboveGenerateSlipViewModel model)
    {
        var project = model.Projects?
            .FirstOrDefault(x =>
                !string.IsNullOrWhiteSpace(x.ProjectName));

        return project?.ProjectName?.Trim() ?? string.Empty;
    }

    private static string BuildPolicyPeriodText(
        EngineeringAboveGenerateSlipViewModel model)
    {
        var values = new List<string>();

        if (!string.IsNullOrWhiteSpace(model.PolicyPeriod))
            values.Add(model.PolicyPeriod.Trim());

        if (!string.IsNullOrWhiteSpace(model.ProjectPeriod) &&
            !values.Contains(
                model.ProjectPeriod.Trim(),
                StringComparer.OrdinalIgnoreCase))
        {
            values.Add(model.ProjectPeriod.Trim());
        }

        return string.Join(
            Environment.NewLine,
            values);
    }

    private static string SanitizeReferenceSheetName(
        string? name,
        int index)
    {
        var value = string.IsNullOrWhiteSpace(name)
            ? "Project"
            : name.Trim();

        char[] invalidChars =
        {
            ':',
            '\\',
            '/',
            '?',
            '*',
            '[',
            ']'
        };

        foreach (char c in invalidChars)
        {
            value = value.Replace(c, '-');
        }

        string suffix =
            index > 0
                ? "-" + (index + 1)
                : string.Empty;

        int maxBase = 31 - suffix.Length;

        if (value.Length > maxBase)
            value = value.Substring(0, maxBase);

        return value + suffix;
    }

    // ---------------------------------------------------------------------
    // WORD
    // ---------------------------------------------------------------------
    // ---------------------------------------------------------------------

    /// <summary>
    /// Creates a Word-compatible .doc file using HTML, matching the working
    /// GenerateSlipExportService implementation. No separate Word package is
    /// required; ASP.NET returns this byte array as application/msword.
    /// </summary>
    public byte[] BuildWord(EngineeringAboveGenerateSlipViewModel model)
    {
        if (model == null)
            throw new ArgumentNullException(nameof(model));

        var sb = new StringBuilder(32 * 1024);

        sb.Append("<!DOCTYPE html>");
        sb.Append("<html xmlns:o='urn:schemas-microsoft-com:office:office' ");
        sb.Append("xmlns:w='urn:schemas-microsoft-com:office:word' ");
        sb.Append("xmlns='http://www.w3.org/TR/REC-html40'>");
        sb.Append("<head>");
        sb.Append("<meta http-equiv='Content-Type' content='text/html; charset=utf-8'/>");
        sb.Append("<meta name='ProgId' content='Word.Document'/>");
        sb.Append("<style>");
        sb.Append("@page Section1 { size:11.69in 8.27in; margin:0.45in 0.45in 0.45in 0.45in; mso-page-orientation:landscape; }");
        sb.Append("div.Section1 { page:Section1; }");
        sb.Append("body{font-family:Arial,Helvetica,sans-serif;color:#10184f;font-size:10.5pt;margin:0;}");
        sb.Append("h1{color:#0638bd;font-size:16pt;background:#C9D8F0;padding:9pt 12pt;border:1pt solid #A0B8D8;margin-bottom:10pt;}");
        sb.Append("h2{color:#0638bd;font-size:13pt;border-bottom:2pt solid #0638bd;padding-bottom:4pt;margin-top:18pt;margin-bottom:8pt;}");
        sb.Append("h3{color:#17399d;font-size:11pt;background:#C9D8F0;padding:5pt 8pt;border:1pt solid #A0B8D8;margin-top:10pt;}");
        sb.Append("table{width:100%;border-collapse:collapse;font-size:9.5pt;margin-bottom:10pt;table-layout:fixed;}");
        sb.Append("th{background:#C9D8F0;color:#0A278D;border:1pt solid #000;padding:5pt;text-align:center;font-weight:bold;}");
        sb.Append("td{border:1pt solid #000;padding:5pt;vertical-align:top;word-wrap:break-word;}");
        sb.Append("td.center{text-align:center;}td.right{text-align:right;}td.num{width:40pt;text-align:center;font-weight:bold;}td.lbl{width:190pt;font-weight:bold;}");
        sb.Append("td.total{font-weight:bold;background:#F0F4FB;}");
        sb.Append(".page-break{page-break-before:always;}");
        sb.Append(".small{font-size:8.5pt;color:#555;}");
        sb.Append("</style></head><body><div class='Section1'>");

        sb.Append("<h1>REQUEST FOR QUOTE — ERECTION ALL RISKS (EAR)");
        if (!string.IsNullOrWhiteSpace(model.InsuredName))
            sb.Append("<br/><span style='font-size:10pt;font-weight:normal'>")
              .Append(H(model.InsuredName))
              .Append("</span>");
        sb.Append("</h1>");

        sb.Append("<table><tbody>");
        AddRfqRow(sb, "", "Quote Number", H(model.UniqueNumber));
        AddRfqRow(sb, "1", "Project Name", H(model.ProjectDescription));
        AddRfqRow(sb, "2", "Brief Scope of Work", H(model.ProjectDescription));
        AddRfqRow(sb, "3", "Name of Insured", H(model.InsuredName));
        AddRfqRow(sb, "4", "Additional Insured", "TBA");
        AddRfqRow(sb, "5", "Location of Risk", HtmlMultiline(model.Address));
        AddRfqRow(sb, "6", "Surrounding Exposures", "NONE");
        AddRfqRow(sb, "7", "Brief Profile of Project", H(model.ProjectDescription));
        AddRfqRow(sb, "8", "Claim Details", "Fresh Proposal");
        AddRfqRow(sb, "9", "Type of Policy", H(model.PolicyType));
        AddRfqRow(sb, "10", "Coverage",
            !string.IsNullOrWhiteSpace(model.Coverage)
                ? HtmlMultiline(model.Coverage)
                : "<b>Section I: Property Damage</b><br/>All Risks cover including fire, accidental damages, earthquake, heavy wind and rains, flood, cyclone, storm, inundation, lightning, tsunami, hailstorm and other natural catastrophes, electrical/electronic/mechanical breakdown during the project period.<br/><br/><b>Section II — Third Party Liability (including cross liability)</b><br/>Legal liability arising out of performance of the project work in respect of death/injury, third-party property damage and associated litigation costs.");
        AddRfqRow(sb, "11", "Policy Period (Testing Period Included)", HtmlMultiline(CombineLines(model.PolicyPeriod, model.ProjectPeriod)));
        AddRfqRow(sb, "12", "Testing Period", "No additional testing period required");
        AddRfqRow(sb, "13", "Extended Maintenance Period", "12 Months");
        AddRfqRow(sb, "14", "Project Sum Insured", $"<b>{Money(model.ProjectCost)}</b>");
        sb.Append("</tbody></table>");

        AddSection(sb, "Add On Covers");
        if (model.Addons != null && model.Addons.Count > 0)
        {
            sb.Append("<table><thead><tr><th style='width:45pt'>S.No.</th><th>Add On Cover</th><th>Value / Limit</th><th>Remark</th></tr></thead><tbody>");
            int i = 1;
            foreach (var addon in model.Addons)
            {
                sb.Append("<tr><td class='center'>")
                  .Append(i++)
                  .Append("</td><td>")
                  .Append(H(addon.Name))
                  .Append("</td><td>")
                  .Append(H(addon.Value))
                  .Append("</td><td></td></tr>");
            }
            sb.Append("</tbody></table>");
        }
        else
        {
            sb.Append("<p class='small'>No add-on covers selected.</p>");
        }

        AddSection(sb, "Clauses");
        if (model.Clauses != null && model.Clauses.Count > 0)
        {
            sb.Append("<table><thead><tr><th style='width:45pt'>S.No.</th><th>Clause</th><th>Value / Description</th></tr></thead><tbody>");
            int i = 1;
            foreach (var clause in model.Clauses)
            {
                sb.Append("<tr><td class='center'>")
                  .Append(i++)
                  .Append("</td><td>")
                  .Append(H(clause.Name))
                  .Append("</td><td>")
                  .Append(H(clause.Value))
                  .Append("</td></tr>");
            }
            sb.Append("</tbody></table>");
        }
        else
        {
            sb.Append("<p class='small'>No clauses selected.</p>");
        }

        AddSection(sb, "Special Requirements");
        AppendStringRows(sb, model.SpecialConditions, "No special requirements.");

        AddSection(sb, "Premium (Excl. GST)");
        AddRfqTableSingle(sb, "Premium (Excl. GST)", "To be quoted. Detailed calculation to be provided along with quote slip.");

        AddSection(sb, "Deductibles");
        if (model.Deductibles != null && model.Deductibles.Count > 0)
        {
            sb.Append("<table><thead><tr><th>Deductible Description</th><th>Value</th></tr></thead><tbody>");
            foreach (var deductible in model.Deductibles)
            {
                sb.Append("<tr><td>")
                  .Append(H(deductible.Description))
                  .Append("</td><td>")
                  .Append(H(deductible.Value))
                  .Append("</td></tr>");
            }
            sb.Append("</tbody></table>");
        }
        else
        {
            sb.Append("<p class='small'>Deductibles to be advised.</p>");
        }

        if (model.Exclusions != null && model.Exclusions.Count > 0)
        {
            AddSection(sb, "Exclusions");
            AppendStringRows(sb, model.Exclusions, "No exclusions specified.");
        }

        //AddSection(sb, "Placement Details");
        //AddRfqTableSingle(sb, "Quote Capacity", "");
        //AddRfqTableSingle(sb, "Type of Placement (Treaty / Facultative / Both)", "");
        //AddRfqTableSingle(sb, "Treaty Lead Reinsurer", "");
        //AddRfqTableSingle(sb, "Facultative Lead Reinsurer (if any)", "");
        //AddRfqTableSingle(sb, "RI Slip (in case of Facultative, to be submitted with quote)", "");

        //AddSection(sb, "Intermediary");
        //AddRfqTableSingle(sb, "", "The policy will be placed through an intermediary. Details will be provided subsequently."); hz

        sb.Append("<div class='page-break'></div>");
        sb.Append("<h2>Annexure — Location Wise Premium Summary</h2>");
        AppendWordAnnexure(sb, model);

        if (model.Projects != null && model.Projects.Count > 0)
        {
            sb.Append("<div class='page-break'></div>");
            sb.Append("<h2>Annexure — Details for EAR Policy (Project Cost Breakdown)</h2>");

            foreach (var project in model.Projects)
            {
                sb.Append("<h3>").Append(H(project.ProjectName)).Append("</h3>");
                sb.Append("<table><thead><tr><th style='width:45pt'>Sr No</th><th>Headings</th><th style='width:110pt'>Amount</th><th>Remarks</th></tr></thead><tbody>");

                foreach (var item in project.Rows ?? new List<EngineeringAboveProjectDetailRow>())
                {
                    if (item.IsTotal)
                        continue;

                    sb.Append("<tr><td class='center'>")
                      .Append(H(item.SrNo))
                      .Append("</td><td>")
                      .Append(H(item.Heading))
                      .Append("</td><td class='right'>")
                      .Append(item.Amount == 0 ? "" : Money(item.Amount))
                      .Append("</td><td>")
                      .Append(H(item.Remarks))
                      .Append("</td></tr>");
                }

                sb.Append("<tr class='total'><td></td><td><b>Total Sum Insured</b></td><td class='right'><b>")
                  .Append(Money(project.TotalAmount))
                  .Append("</b></td><td></td></tr>");
                sb.Append("</tbody></table>");
            }
        }

        if (!string.IsNullOrWhiteSpace(model.Notes))
        {
            sb.Append("<div class='page-break'></div><h2>Notes</h2><div>")
              .Append(HtmlMultiline(model.Notes))
              .Append("</div>");
        }

        sb.Append("</div></body></html>");

        // UTF-8 BOM makes the HTML-based .doc open consistently in Word,
        // especially when the quotation contains non-ASCII characters.
        return Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(sb.ToString()))
            .ToArray();
    }

    // ---------------------------------------------------------------------
    // PDF
    // ---------------------------------------------------------------------

    public byte[] BuildPdf(EngineeringAboveGenerateSlipViewModel model)
    {
        if (model == null)
            throw new ArgumentNullException(nameof(model));

        using var ms = new MemoryStream();

        // EAR location/premium annexure is wide, so landscape A4 is used.
        // This prevents the 13-column premium table from being compressed
        // into unreadable portrait columns.
        using var document = new Document(
            PageSize.A4.Rotate(),
            28f,
            28f,
            36f,
            36f);

        PdfWriter.GetInstance(document, ms);
        document.Open();

        // Use FontFamily instead of BaseFont. This is compatible with the
        // iTextSharp.LGPLv2.Core package version used by the MVC 10 project.

        var heading = new iTextSharp.text.Font(
            iTextSharp.text.Font.FontFamily.HELVETICA,
            14,
            iTextSharp.text.Font.BOLD,
            new BaseColor(6, 56, 189));

        var label = new iTextSharp.text.Font(
            iTextSharp.text.Font.FontFamily.HELVETICA,
            9,
            iTextSharp.text.Font.BOLD,
            new BaseColor(0, 0, 0));

        var value = new iTextSharp.text.Font(
            iTextSharp.text.Font.FontFamily.HELVETICA,
            9,
            iTextSharp.text.Font.NORMAL,
            new BaseColor(0, 0, 0));

        var headerFont = new iTextSharp.text.Font(
            iTextSharp.text.Font.FontFamily.HELVETICA,
            7.5f,
            iTextSharp.text.Font.BOLD,
            new BaseColor(255, 255, 255));

        var bodyFont = new iTextSharp.text.Font(
            iTextSharp.text.Font.FontFamily.HELVETICA,
            7.5f,
            iTextSharp.text.Font.NORMAL,
            new BaseColor(0, 0, 0));

        var boldFont = new iTextSharp.text.Font(
            iTextSharp.text.Font.FontFamily.HELVETICA,
            7.5f,
            iTextSharp.text.Font.BOLD,
            new BaseColor(0, 0, 0));

        AddPdfSectionHeader(
            document,
            "REQUEST FOR QUOTE — ERECTION ALL RISKS (EAR)",
            heading);

        AddPdfPairTable(document, new[]
        {
            ("Quote Number", model.UniqueNumber),
            ("Project Name", model.ProjectDescription),
            ("Name of Insured", model.InsuredName),
            ("Brief Scope of Work", model.ProjectDescription),
            ("Location of Risk", model.Address),
            ("Surrounding Exposures", "NONE"),
            ("Type of Policy", model.PolicyType),
            ("Policy Period", CombineLines(model.PolicyPeriod, model.ProjectPeriod)),
            ("Testing Period", "No additional testing period required"),
            ("Extended Maintenance Period", "12 Months"),
            ("Project Sum Insured", Money(model.ProjectCost))
        }, label, value);

        AddPdfSectionHeader(document, "COVERAGE", heading);
        document.Add(new Paragraph(
            !string.IsNullOrWhiteSpace(model.Coverage)
                ? model.Coverage
                : "Section I: Property Damage — All Risks cover including fire, accidental damages, earthquake, heavy wind and rains, flood, cyclone, storm, inundation, lightning, tsunami, hailstorm and other natural catastrophes, electrical/electronic/mechanical breakdown during the project period.\n\n" +
                  "Section II: Third Party Liability (including cross liability) — Legal liability arising out of performance of the project work in respect of death/injury, third-party property damage and associated litigation costs.",
            value));

        AddPdfSectionHeader(document, "ADD ON COVERS", heading);
        AddPdfRows(
            document,
            model.Addons != null && model.Addons.Count > 0
                ? model.Addons.Select(x => (x.Name, x.Value))
                : new[] { ("Information", "No add-on covers selected.") },
            label,
            value);

        AddPdfSectionHeader(document, "CLAUSES", heading);
        AddPdfRows(
            document,
            model.Clauses != null && model.Clauses.Count > 0
                ? model.Clauses.Select(x => (x.Name, x.Value))
                : new[] { ("Information", "No clauses selected.") },
            label,
            value);

        AddPdfSectionHeader(document, "SPECIAL REQUIREMENTS", heading);
        AddPdfBullets(
            document,
            model.SpecialConditions != null && model.SpecialConditions.Count > 0
                ? model.SpecialConditions
                : new[] { "No special requirements." },
            value);

        AddPdfSectionHeader(document, "DEDUCTIBLES", heading);
        AddPdfRows(
            document,
            model.Deductibles != null && model.Deductibles.Count > 0
                ? model.Deductibles.Select(x => (x.Description, x.Value))
                : new[] { ("Information", "Deductibles to be advised.") },
            label,
            value);

        if (model.Exclusions != null && model.Exclusions.Count > 0)
        {
            AddPdfSectionHeader(document, "EXCLUSIONS", heading);
            AddPdfBullets(document, model.Exclusions, value);
        }

        // -------------------------------------------------------------
        // Location-wise premium annexure
        // -------------------------------------------------------------
        document.NewPage();
        AddPdfSectionHeader(
            document,
            "ANNEXURE — LOCATION WISE PREMIUM SUMMARY",
            heading);

        var locations = model.Locations ?? new List<EngineeringAboveGenerateSlipLocation>();

        var locationTable = new PdfPTable(13)
        {
            WidthPercentage = 100,
            HeaderRows = 1,
            SplitLate = false,
            SplitRows = true,
            KeepTogether = false
        };

        locationTable.SetWidths(new float[]
        {
            5f, 17f, 15f, 10f, 6f,
            13f, 11f, 10f, 10f, 10f,
            12f, 10f, 12f
        });

        foreach (var header in new[]
        {
            "Sr.", "Company Name", "Occupancy", "State", "EQ Zone",
            "Sum Insured", "Basic Premium", "STFI", "EQ Premium", "Terrorism",
            "Premium Before GST", "GST", "Final Premium"
        })
        {
            locationTable.AddCell(PdfHeader(header, headerFont));
        }

        foreach (var loc in locations)
        {
            AddPdfCell(locationTable, loc.LocationNo.ToString(), bodyFont, Element.ALIGN_CENTER);
            AddPdfCell(locationTable, loc.CompanyName, bodyFont, Element.ALIGN_LEFT);
            AddPdfCell(locationTable, loc.Occupancy, bodyFont, Element.ALIGN_LEFT);
            AddPdfCell(locationTable, loc.StateName, bodyFont, Element.ALIGN_CENTER);
            AddPdfCell(locationTable, loc.EQZone, bodyFont, Element.ALIGN_CENTER);
            AddPdfCell(locationTable, Money(loc.TotalSI), bodyFont, Element.ALIGN_RIGHT);
            AddPdfCell(locationTable, Money(loc.BasicPremium), bodyFont, Element.ALIGN_RIGHT);
            AddPdfCell(locationTable, Money(loc.StfiAmt), bodyFont, Element.ALIGN_RIGHT);
            AddPdfCell(locationTable, Money(loc.EqAmt), bodyFont, Element.ALIGN_RIGHT);
            AddPdfCell(locationTable, Money(loc.TerrorismAmt), bodyFont, Element.ALIGN_RIGHT);
            AddPdfCell(locationTable, Money(loc.TotalPremium), bodyFont, Element.ALIGN_RIGHT);
            AddPdfCell(locationTable, Money(loc.GstAmt), bodyFont, Element.ALIGN_RIGHT);
            AddPdfCell(locationTable, Money(loc.FinalPremium), bodyFont, Element.ALIGN_RIGHT);
        }

        var totalLabel = PdfCell("TOTAL", boldFont, Element.ALIGN_CENTER);
        totalLabel.Colspan = 5;
        totalLabel.BackgroundColor = new BaseColor(243, 247, 253);
        locationTable.AddCell(totalLabel);
        AddPdfCell(locationTable, Money(model.TotalSI), boldFont, Element.ALIGN_RIGHT, true);
        AddPdfCell(locationTable, Money(model.TotalBasicPremium), boldFont, Element.ALIGN_RIGHT, true);
        AddPdfCell(locationTable, Money(model.TotalSTFI), boldFont, Element.ALIGN_RIGHT, true);
        AddPdfCell(locationTable, Money(model.TotalEQ), boldFont, Element.ALIGN_RIGHT, true);
        AddPdfCell(locationTable, Money(model.TotalTerrorism), boldFont, Element.ALIGN_RIGHT, true);
        AddPdfCell(locationTable, Money(model.TotalPremiumBeforeGST), boldFont, Element.ALIGN_RIGHT, true);
        AddPdfCell(locationTable, Money(model.TotalGST), boldFont, Element.ALIGN_RIGHT, true);
        AddPdfCell(locationTable, Money(model.GrandTotal), boldFont, Element.ALIGN_RIGHT, true);

        document.Add(locationTable);

        AddPdfSectionHeader(document, "PREMIUM BREAK-UP", heading);
        AddPdfPairTable(document, new[]
        {
            ("Basic Premium", Money(model.TotalBasicPremium)),
            ("STFI Premium", Money(model.TotalSTFI)),
            ("Earthquake Premium", Money(model.TotalEQ)),
            ("NatCat Total", Money(model.TotalNatCat)),
            ("Terrorism Premium", Money(model.TotalTerrorism)),
            ("Premium Before GST", Money(model.TotalPremiumBeforeGST)),
            ("GST", Money(model.TotalGST)),
            ("Grand Total / Final Premium", Money(model.GrandTotal))
        }, label, value);

        // -------------------------------------------------------------
        // Project cost breakdown
        // -------------------------------------------------------------
        if (model.Projects != null && model.Projects.Count > 0)
        {
            document.NewPage();
            AddPdfSectionHeader(
                document,
                "ANNEXURE — DETAILS FOR EAR POLICY",
                heading);

            foreach (var project in model.Projects)
            {
                document.Add(new Paragraph(project.ProjectName ?? "Project", label));

                var projectTable = new PdfPTable(4)
                {
                    WidthPercentage = 100,
                    HeaderRows = 1,
                    SplitLate = false,
                    SplitRows = true,
                    KeepTogether = false
                };

                projectTable.SetWidths(new float[] { 8f, 42f, 18f, 32f });

                foreach (var header in new[] { "Sr No", "Heading", "Amount", "Remarks" })
                    projectTable.AddCell(PdfHeader(header, headerFont));

                foreach (var item in project.Rows ?? new List<EngineeringAboveProjectDetailRow>())
                {
                    if (item.IsTotal)
                        continue;

                    AddPdfCell(projectTable, item.SrNo, bodyFont, Element.ALIGN_CENTER);
                    AddPdfCell(projectTable, item.Heading, bodyFont, Element.ALIGN_LEFT);
                    AddPdfCell(projectTable, item.Amount == 0 ? "" : Money(item.Amount), bodyFont, Element.ALIGN_RIGHT);
                    AddPdfCell(projectTable, item.Remarks, bodyFont, Element.ALIGN_LEFT);
                }

                var projectTotal = PdfCell("TOTAL SUM INSURED", boldFont, Element.ALIGN_LEFT);
                projectTotal.Colspan = 2;
                projectTotal.BackgroundColor = new BaseColor(243, 247, 253);
                projectTable.AddCell(projectTotal);
                AddPdfCell(projectTable, Money(project.TotalAmount), boldFont, Element.ALIGN_RIGHT, true);
                AddPdfCell(projectTable, "", boldFont, Element.ALIGN_LEFT, true);

                document.Add(projectTable);
                document.Add(new Paragraph(" ", bodyFont));
            }
        }

        if (!string.IsNullOrWhiteSpace(model.Notes))
        {
            document.NewPage();
            AddPdfSectionHeader(document, "NOTES", heading);
            document.Add(new Paragraph(model.Notes, value));
        }

        document.Close();
        return ms.ToArray();
    }

    // ---------------------------------------------------------------------
    // PDF helpers
    // ---------------------------------------------------------------------

    private static void AddPdfSectionHeader(
        Document document,
        string text,
        iTextSharp.text.Font font)
    {
        document.Add(new Paragraph(text, font)
        {
            SpacingBefore = 8f,
            SpacingAfter = 6f,
            KeepTogether = true
        });
    }

    private static void AddPdfPairTable(
        Document document,
        IEnumerable<(string Label, string Value)> rows,
        iTextSharp.text.Font label,
        iTextSharp.text.Font value)
    {
        var table = new PdfPTable(2)
        {
            WidthPercentage = 100,
            SplitLate = false,
            SplitRows = true
        };
        table.SetWidths(new[] { 28f, 72f });

        foreach (var row in rows)
        {
            table.AddCell(PdfCell(row.Label, label, Element.ALIGN_LEFT));
            table.AddCell(PdfCell(row.Value, value, Element.ALIGN_LEFT));
        }

        document.Add(table);
    }

    private static void AddPdfRows(
        Document document,
        IEnumerable<(string Name, string Value)> rows,
        iTextSharp.text.Font label,
        iTextSharp.text.Font value)
    {
        var table = new PdfPTable(2)
        {
            WidthPercentage = 100,
            SplitLate = false,
            SplitRows = true
        };
        table.SetWidths(new[] { 45f, 55f });

        foreach (var row in rows)
        {
            table.AddCell(PdfCell(row.Name, label, Element.ALIGN_LEFT));
            table.AddCell(PdfCell(row.Value, value, Element.ALIGN_LEFT));
        }

        document.Add(table);
    }

    private static void AddPdfBullets(
        Document document,
        IEnumerable<string> rows,
        iTextSharp.text.Font value)
    {
        foreach (var row in rows ?? Enumerable.Empty<string>())
        {
            document.Add(new Paragraph("- " + (row ?? string.Empty), value)
            {
                SpacingAfter = 2f
            });
        }
    }

    private static PdfPCell PdfHeader(
        string text,
        iTextSharp.text.Font font)
    {
        return new PdfPCell(new Phrase(text ?? string.Empty, font))
        {
            BackgroundColor = new BaseColor(7, 59, 194),
            HorizontalAlignment = Element.ALIGN_CENTER,
            VerticalAlignment = Element.ALIGN_MIDDLE,
            Padding = 4f,
            NoWrap = false
        };
    }

    private static PdfPCell PdfCell(
        string text,
        iTextSharp.text.Font font,
        int alignment,
        bool total = false)
    {
        var cell = new PdfPCell(new Phrase(text ?? string.Empty, font))
        {
            HorizontalAlignment = alignment,
            VerticalAlignment = Element.ALIGN_MIDDLE,
            Padding = 4f,
            NoWrap = false
        };

        if (total)
            cell.BackgroundColor = new BaseColor(243, 247, 253);

        return cell;
    }

    private static void AddPdfCell(
        PdfPTable table,
        string text,
        iTextSharp.text.Font font,
        int alignment,
        bool total = false)
    {
        table.AddCell(PdfCell(text, font, alignment, total));
    }

    // ---------------------------------------------------------------------
    // WORD helpers
    // ---------------------------------------------------------------------

    private static void AddRfqRow(
        StringBuilder sb,
        string number,
        string label,
        string value)
    {
        sb.Append("<tr><td class='num'>")
          .Append(H(number))
          .Append("</td><td class='lbl'>")
          .Append(H(label))
          .Append("</td><td>")
          .Append(value ?? string.Empty)
          .Append("</td></tr>");
    }

    private static void AddRfqTableSingle(
        StringBuilder sb,
        string label,
        string value)
    {
        sb.Append("<table><tbody><tr><td class='lbl'>")
          .Append(H(label))
          .Append("</td><td>")
          .Append(value ?? string.Empty)
          .Append("</td></tr></tbody></table>");
    }

    private static void AddSection(StringBuilder sb, string heading)
    {
        sb.Append("<h2>")
          .Append(H(heading))
          .Append("</h2>");
    }

    private static void AppendStringRows(
        StringBuilder sb,
        IEnumerable<string>? rows,
        string empty)
    {
        var list = (rows ?? Enumerable.Empty<string>())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToList();

        if (list.Count == 0)
        {
            sb.Append("<p class='small'>")
              .Append(H(empty))
              .Append("</p>");
            return;
        }

        sb.Append("<table><tbody>");
        int i = 1;
        foreach (var row in list)
        {
            sb.Append("<tr><td class='center' style='width:45pt'>")
              .Append(i++)
              .Append("</td><td>")
              .Append(HtmlMultiline(row))
              .Append("</td></tr>");
        }
        sb.Append("</tbody></table>");
    }

    private static void AppendWordAnnexure(
        StringBuilder sb,
        EngineeringAboveGenerateSlipViewModel model)
    {
        var locations = model.Locations ?? new List<EngineeringAboveGenerateSlipLocation>();

        if (locations.Count == 0)
        {
            sb.Append("<p class='small'>No location data available.</p>");
            return;
        }

        sb.Append("<table><thead><tr>");
        foreach (var header in new[]
        {
            "Sr.", "Insured Name", "Occupancy", "State", "EQ Zone",
            "Project Cost", "Basic Premium", "STFI", "EQ Amt", "Terrorism",
            "Total Premium", "GST", "Final Premium"
        })
        {
            sb.Append("<th>").Append(H(header)).Append("</th>");
        }
        sb.Append("</tr></thead><tbody>");

        foreach (var loc in locations)
        {
            sb.Append("<tr>");
            AddWordTd(sb, loc.LocationNo.ToString(), "center");
            AddWordTd(sb, loc.CompanyName);
            AddWordTd(sb, loc.Occupancy);
            AddWordTd(sb, loc.StateName);
            AddWordTd(sb, loc.EQZone, "center");
            AddWordTd(sb, Money(loc.TotalSI), "right");
            AddWordTd(sb, Money(loc.BasicPremium), "right");
            AddWordTd(sb, Money(loc.StfiAmt), "right");
            AddWordTd(sb, Money(loc.EqAmt), "right");
            AddWordTd(sb, Money(loc.TerrorismAmt), "right");
            AddWordTd(sb, Money(loc.TotalPremium), "right");
            AddWordTd(sb, Money(loc.GstAmt), "right");
            AddWordTd(sb, Money(loc.FinalPremium), "right");
            sb.Append("</tr>");
        }

        sb.Append("<tr class='total'>");
        sb.Append("<td colspan='5' class='center'>TOTAL</td>");
        AddWordTd(sb, Money(model.TotalSI), "right");
        AddWordTd(sb, Money(model.TotalBasicPremium), "right");
        AddWordTd(sb, Money(model.TotalSTFI), "right");
        AddWordTd(sb, Money(model.TotalEQ), "right");
        AddWordTd(sb, Money(model.TotalTerrorism), "right");
        AddWordTd(sb, Money(model.TotalPremiumBeforeGST), "right");
        AddWordTd(sb, Money(model.TotalGST), "right");
        AddWordTd(sb, Money(model.GrandTotal), "right");
        sb.Append("</tr>");

        sb.Append("</tbody></table>");

        sb.Append("<table><tbody>");
        AddRfqRow(sb, "", "Basic Premium", Money(model.TotalBasicPremium));
        AddRfqRow(sb, "", "STFI Premium", Money(model.TotalSTFI));
        AddRfqRow(sb, "", "Earthquake Premium", Money(model.TotalEQ));
        AddRfqRow(sb, "", "NatCat Total", Money(model.TotalNatCat));
        AddRfqRow(sb, "", "Terrorism Premium", Money(model.TotalTerrorism));
        AddRfqRow(sb, "", "Premium Before GST", Money(model.TotalPremiumBeforeGST));
        AddRfqRow(sb, "", "GST", Money(model.TotalGST));
        AddRfqRow(sb, "", "Grand Total / Final Premium", Money(model.GrandTotal));
        sb.Append("</tbody></table>");
    }

    private static void AddWordTd(
        StringBuilder sb,
        string? value,
        string cssClass = "")
    {
        sb.Append("<td")
          .Append(string.IsNullOrWhiteSpace(cssClass) ? "" : $" class='{cssClass}'")
          .Append(">")
          .Append(H(value))
          .Append("</td>");
    }

    // ---------------------------------------------------------------------
    // EXCEL helpers
    // ---------------------------------------------------------------------

    private static void StyleRfqTitle(ExcelRange range)
    {
        range.Style.Font.Name = "Arial";
        range.Style.Font.Size = 10;
        range.Style.Font.Bold = true;
        range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
        range.Style.WrapText = true;
        StyleBorder(range);
    }

    private static void WriteReferenceRfqRow(
        ExcelWorksheet ws,
        ref int row,
        string no,
        string label,
        string? value)
    {
        ws.Cells[row, 1].Value = no;
        ws.Cells[row, 2].Value = label;
        ws.Cells[row, 3].Value = value ?? string.Empty;

        StyleBorder(ws.Cells[row, 1, row, 3]);

        ws.Cells[row, 1].Style.Font.Bold = true;
        ws.Cells[row, 2].Style.Font.Bold = true;

        ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        ws.Cells[row, 1].Style.VerticalAlignment = ExcelVerticalAlignment.Center;

        ws.Cells[row, 2].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
        ws.Cells[row, 2].Style.VerticalAlignment = ExcelVerticalAlignment.Center;

        ws.Cells[row, 3].Style.HorizontalAlignment = ExcelHorizontalAlignment.Justify;
        ws.Cells[row, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Center;

        ws.Cells[row, 1, row, 3].Style.WrapText = true;

        // Give longer RFQ descriptions enough room, while keeping the
        // compact row heights used by the reference workbook.
        int lineCount = Math.Max(1, (value ?? string.Empty)
            .Replace("\r\n", "\n")
            .Replace("\r", "\n")
            .Split('\n').Length);

        ws.Row(row).Height = Math.Min(240, Math.Max(20, lineCount * 15));
        row++;
    }

    private static void ApplyReferenceProjectHeader(
        ExcelRange range,
        float fontSize)
    {
        range.Style.Fill.PatternType = ExcelFillStyle.Solid;
        range.Style.Fill.BackgroundColor.SetColor(
            System.Drawing.Color.FromArgb(217, 217, 217)); // #D9D9D9
        range.Style.Font.Color.SetColor(System.Drawing.Color.Black);
        range.Style.Font.Bold = true;
        range.Style.Font.Size = fontSize;
        range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
        range.Style.WrapText = true;
        StyleBorder(range);
    }

    private static void StyleReferenceProjectRow(
        ExcelWorksheet ws,
        int row,
        int lastColumn,
        bool categoryRow)
    {
        var range = ws.Cells[row, 2, row, lastColumn];

        StyleBorder(range);
        range.Style.WrapText = true;
        range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;

        ws.Cells[row, 2].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        ws.Cells[row, 3].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
        ws.Cells[row, 4].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;

        if (lastColumn >= 5)
            ws.Cells[row, 5].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;

        if (categoryRow)
        {
            range.Style.Fill.PatternType = ExcelFillStyle.Solid;
            range.Style.Fill.BackgroundColor.SetColor(
                System.Drawing.Color.FromArgb(189, 215, 238)); // #BDD7EE
            range.Style.Font.Bold = true;
        }
    }

    private static void WriteExcelRow(
        ExcelWorksheet ws,
        ref int row,
        string no,
        string label,
        string? value)
    {
        ws.Cells[row, 1].Value = no;
        ws.Cells[row, 2].Value = label;
        ws.Cells[row, 3].Value = value ?? string.Empty;

        for (int c = 1; c <= 3; c++)
        {
            StyleBorder(ws.Cells[row, c]);
            ws.Cells[row, c].Style.WrapText = true;
            ws.Cells[row, c].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
        }

        ws.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        ws.Cells[row, 1].Style.Font.Bold = true;
        ws.Cells[row, 2].Style.Font.Bold = true;
        row++;
    }

    private static void WriteExcelSectionHeader(
        ExcelWorksheet ws,
        ref int row,
        string no,
        string heading)
    {
        ws.Cells[row, 1].Value = no;
        ws.Cells[row, 2, row, 3].Merge = true;
        ws.Cells[row, 2].Value = heading;
        ApplyHeader(ws.Cells[row, 1, row, 3], 10);
        row++;
    }

    private static void StyleRow(
        ExcelWorksheet ws,
        int row,
        int columns)
    {
        for (int c = 1; c <= columns; c++)
        {
            StyleBorder(ws.Cells[row, c]);
            ws.Cells[row, c].Style.WrapText = true;
            ws.Cells[row, c].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
        }
    }

    private static void ApplyHeader(
        ExcelRange range,
        float fontSize)
    {
        range.Style.Fill.PatternType = ExcelFillStyle.Solid;
        range.Style.Fill.BackgroundColor.SetColor(BlueFill);
        range.Style.Font.Color.SetColor(Black);
        range.Style.Font.Bold = true;
        range.Style.Font.Size = fontSize;
        range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
        range.Style.WrapText = true;
        StyleBorder(range);
    }

    private static void StyleBorder(ExcelRange range)
    {
        range.Style.Border.Top.Style = ExcelBorderStyle.Thin;
        range.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
        range.Style.Border.Left.Style = ExcelBorderStyle.Thin;
        range.Style.Border.Right.Style = ExcelBorderStyle.Thin;

        range.Style.Border.Top.Color.SetColor(Black);
        range.Style.Border.Bottom.Color.SetColor(Black);
        range.Style.Border.Left.Color.SetColor(Black);
        range.Style.Border.Right.Color.SetColor(Black);
    }

    private static string SanitizeSheetName(string? name, int index)
    {
        if (string.IsNullOrWhiteSpace(name))
            name = "Project";

        foreach (char c in new[] { ':', '\\', '/', '?', '*', '[', ']' })
            name = name.Replace(c, '-');

        name = name.Trim();
        if (name.Length > 24)
            name = name.Substring(0, 24);

        return $"{name}-{index + 1}";
    }

    // ---------------------------------------------------------------------
    // COMMON HELPERS
    // ---------------------------------------------------------------------

    private static string Money(decimal value)
        => value.ToString("N2", India);

    private static string CombineLines(string? first, string? second)
    {
        var values = new[] { first, second }
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!.Trim())
            .ToArray();

        return string.Join(Environment.NewLine, values);
    }

    private static string HtmlMultiline(string? value)
    {
        return H(value)
            .Replace("\r\n", "\n")
            .Replace("\r", "\n")
            .Replace("\n", "<br/>");
    }

    private static string H(string? value)
        => WebUtility.HtmlEncode(value ?? string.Empty);
}
