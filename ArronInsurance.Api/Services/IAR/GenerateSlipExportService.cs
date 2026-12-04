using IAR.MVC10.Models.IAR;
using iTextSharp.text;
using iTextSharp.text.pdf;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using PdfBaseColor = iTextSharp.text.BaseColor;
using PdfDocument = iTextSharp.text.Document;
using PdfFont = iTextSharp.text.Font;
using PdfPageSize = iTextSharp.text.PageSize;
using PdfParagraph = iTextSharp.text.Paragraph;
using PdfWriter = iTextSharp.text.pdf.PdfWriter;

namespace IAR.MVC10.Services.IAR;

public interface IGenerateSlipExportService
{
    byte[] BuildExcel(GenerateSlipViewModel model);
    byte[] BuildWord(GenerateSlipViewModel model);
    byte[] BuildPdf(GenerateSlipViewModel model);
}

public sealed class GenerateSlipExportService : IGenerateSlipExportService
{
    private static readonly CultureInfo India = new("hi-IN");

    //public byte[] BuildExcel(GenerateSlipViewModel model)
    //{


    //    ExcelPackage.License.SetNonCommercialPersonal("Deepak Dubey");
    //    using var package = new ExcelPackage();

    //    var ws = package.Workbook.Worksheets.Add("RFQ-IAR");
    //    ws.View.ShowGridLines = false;
    //    ws.Cells.Style.Font.Name = "Arial";
    //    ws.Cells.Style.Font.Size = 10;
    //    ws.Column(1).Width = 8;
    //    ws.Column(2).Width = 38;
    //    ws.Column(3).Width = 60;

    //    int r = 1;
    //    ws.Cells[r, 1, r, 3].Merge = true;
    //    ws.Cells[r, 1].Value = "REQUEST FOR QUOTE FOR MSPVL, MSEL & ANIL";
    //    StyleHeader(ws.Cells[r, 1, r, 3]);
    //    r++;

    //    ws.Cells[r, 3].Value = "Values in INR.";
    //    StyleBorder(ws.Cells[r, 3]);
    //    ws.Cells[r, 3].Style.Font.Bold = true;
    //    r++;

    //    string[] headers = { "S.No.", "Particulars", "Description" };
    //    for (int c = 1; c <= 3; c++)
    //    {
    //        ws.Cells[r, c].Value = headers[c - 1];
    //        ws.Cells[r, c].Style.Font.Bold = true;
    //        StyleBorder(ws.Cells[r, c]);
    //    }
    //    r++;

    //    var rfq = new[]
    //    {
    //        ("1", "Unique Number", model.UniqueNumber),
    //        ("2", "Name of Insured:", model.InsuredName),
    //        ("3", "Address", model.Address),
    //        ("4", "Additional Insured", "As per policy schedule"),
    //        ("5", "Occupancy", model.Occupancy),
    //        ("6", "Type of Policy", model.PolicyType),
    //        ("7", "Policy Period", model.PolicyPeriod),
    //        ("8", "Subject Matter Insured", model.SubjectMatter),
    //        ("9", "Coverage", model.Coverage),
    //        ("10", "Business Interruption cover", "FLOP & MLOP required"),
    //        ("11", "Indemnity Period (Loss of Profit cover)", "12 months"),
    //        ("12", "Sum Insured (Bifurcation in Annexure 1)", model.SumInsured)
    //    };

    //    foreach (var item in rfq)
    //    {
    //        ws.Cells[r, 1].Value = item.Item1;
    //        ws.Cells[r, 2].Value = item.Item2;
    //        ws.Cells[r, 3].Value = item.Item3;
    //        for (int c = 1; c <= 3; c++)
    //        {
    //            StyleBorder(ws.Cells[r, c]);
    //            ws.Cells[r, c].Style.WrapText = true;
    //            ws.Cells[r, c].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
    //        }
    //        ws.Cells[r, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
    //        ws.Cells[r, 1].Style.Font.Bold = true;
    //        ws.Cells[r, 2].Style.Font.Bold = true;
    //        r++;
    //    }

    //    r++;
    //    ws.Cells[r, 1].Value = "2";
    //    ws.Cells[r, 2].Value = "ANNEXURE A - Location Wise Sum Insured Bifurcation";
    //    ws.Cells[r, 1, r, 3].Merge = true;
    //    StyleHeader(ws.Cells[r, 1, r, 3]);
    //    r++;

    //    string[] locationHeaders =
    //    {
    //        "Sr. No.", "Company Name", "Address", "Building Amount",
    //        "Plant & Machinery", "Stock", "Furniture", "Others", "Total Sum Insured"
    //    };

    //    for (int c = 0; c < locationHeaders.Length; c++)
    //    {
    //        ws.Cells[r, c + 1].Value = locationHeaders[c];
    //        ws.Cells[r, c + 1].Style.Font.Bold = true;
    //        StyleBorder(ws.Cells[r, c + 1]);
    //    }
    //    r++;

    //    foreach (var x in model.Locations)
    //    {
    //        object[] values =
    //        {
    //            x.SrNo, x.CompanyName, x.Address,
    //            x.Building, x.PlantAndMachinery, x.Stock,
    //            x.Furniture, x.Other, x.Total
    //        };

    //        for (int c = 0; c < values.Length; c++)
    //        {
    //            ws.Cells[r, c + 1].Value = values[c];
    //            StyleBorder(ws.Cells[r, c + 1]);
    //            ws.Cells[r, c + 1].Style.WrapText = true;
    //        }

    //        for (int c = 4; c <= 9; c++)
    //            ws.Cells[r, c].Style.Numberformat.Format = "#,##0";

    //        r++;
    //    }

    //    ws.Cells[r, 1, r, 3].Merge = true;
    //    ws.Cells[r, 1].Value = "TOTAL";
    //    ws.Cells[r, 1].Style.Font.Bold = true;
    //    StyleBorder(ws.Cells[r, 1, r, 3]);

    //    decimal[] totals =
    //    {
    //        model.TotalBuilding, model.TotalPlantAndMachinery,
    //        model.TotalStock, model.TotalFurniture,
    //        model.TotalOther, model.GrandTotal
    //    };

    //    for (int i = 0; i < totals.Length; i++)
    //    {
    //        ws.Cells[r, i + 4].Value = totals[i];
    //        ws.Cells[r, i + 4].Style.Font.Bold = true;
    //        ws.Cells[r, i + 4].Style.Numberformat.Format = "#,##0";
    //        StyleBorder(ws.Cells[r, i + 4]);
    //    }

    //    for (int c = 1; c <= 9; c++)
    //        ws.Column(c).Width = c == 3 ? 42 : (c >= 4 ? 18 : 16);

    //    if (model.HasAddons)
    //    {
    //        var wa = package.Workbook.Worksheets.Add("Add On Covers");
    //        wa.View.ShowGridLines = false;
    //        wa.Cells[1, 1].Value = "ADD ON COVER";
    //        wa.Cells[1, 2].Value = "VALUES / LIMIT";
    //        StyleHeader(wa.Cells[1, 1, 1, 2]);

    //        int ar = 2;
    //        foreach (var addon in model.Addons)
    //        {
    //            wa.Cells[ar, 1].Value = addon.AddonName;
    //            wa.Cells[ar, 2].Value = addon.AddonValue;
    //            StyleBorder(wa.Cells[ar, 1]);
    //            StyleBorder(wa.Cells[ar, 2]);
    //            ar++;
    //        }

    //        wa.Column(1).Width = 45;
    //        wa.Column(2).Width = 45;
    //    }

    //    if (model.HasClaims)
    //    {
    //        var wc = package.Workbook.Worksheets.Add("Claim Experience");
    //        wc.View.ShowGridLines = false;
    //        wc.Cells[1, 1].Value = "Company";
    //        wc.Cells[1, 2].Value = "Year";
    //        wc.Cells[1, 3].Value = "Premium bef. GST";
    //        wc.Cells[1, 4].Value = "Incurred Claims";
    //        wc.Cells[1, 5].Value = "Claims Ratio";
    //        StyleHeader(wc.Cells[1, 1, 1, 5]);

    //        int cr = 2;
    //        foreach (var company in model.ClaimCompanies)
    //        {
    //            foreach (var item in company.Rows)
    //            {
    //                wc.Cells[cr, 1].Value = company.CompanyName;
    //                wc.Cells[cr, 2].Value = item.Year;
    //                wc.Cells[cr, 3].Value = item.Premium;
    //                wc.Cells[cr, 4].Value = item.Incurred;
    //                wc.Cells[cr, 5].Value = item.Ratio / 100m;
    //                wc.Cells[cr, 5].Style.Numberformat.Format = "0.00%";

    //                for (int c = 1; c <= 5; c++)
    //                {
    //                    StyleBorder(wc.Cells[cr, c]);
    //                    if (item.IsTotal)
    //                        wc.Cells[cr, c].Style.Font.Bold = true;
    //                }

    //                cr++;
    //            }
    //        }

    //        wc.Column(1).Width = 30;
    //        wc.Column(2).Width = 14;
    //        wc.Column(3).Width = 20;
    //        wc.Column(4).Width = 20;
    //        wc.Column(5).Width = 16;
    //    }

    //    return package.GetAsByteArray();
    //}

    public byte[] BuildExcel(GenerateSlipViewModel model)
    {
        ExcelPackage.License.SetNonCommercialPersonal("Deepak Dubey");

        using var package = new ExcelPackage();

        // ============================================================
        // COMMON EXCEL SETTINGS
        // ============================================================

        Color titleBg = Color.FromArgb(0xC9, 0xD8, 0xF0);
        Color sectionBg = Color.FromArgb(0xC9, 0xD8, 0xF0);
        Color black = Color.Black;
        Color borderColor = Color.Black;

        CultureInfo india = new CultureInfo("hi-IN");

        // ============================================================
        // SHEET 1 - RFQ-IAR
        // ============================================================

        var ws = package.Workbook.Worksheets.Add("RFQ-IAR");

        ws.View.ShowGridLines = false;

        ws.Cells.Style.Font.Name = "Arial";
        ws.Cells.Style.Font.Size = 10;

        ws.Column(1).Width = 8;
        ws.Column(2).Width = 38;
        ws.Column(3).Width = 60;

        int r = 1;

        // ------------------------------------------------------------
        // TITLE
        // ------------------------------------------------------------

        ws.Cells[r, 1, r, 3].Merge = true;

        ws.Cells[r, 1].Value =
            "REQUEST FOR QUOTE FOR MSPVL, MSEL & ANIL";

        XlFill(ws.Cells[r, 1, r, 3], titleBg);
        XlFont(ws.Cells[r, 1, r, 3], black, true, 11);
        XlBorder(ws.Cells[r, 1, r, 3], borderColor);

        ws.Cells[r, 1, r, 3].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Center;

        ws.Cells[r, 1, r, 3].Style.VerticalAlignment =
            ExcelVerticalAlignment.Center;

        ws.Row(r).Height = 20;

        r++;

        // ------------------------------------------------------------
        // MAIN HEADER
        // ------------------------------------------------------------

        string[] headers =
        {
        "S.No.",
        "Particulars",
        "Description"
    };

        for (int c = 1; c <= 3; c++)
        {
            ws.Cells[r, c].Value = headers[c - 1];

            XlFont(ws.Cells[r, c], black, true);
            XlBorder(ws.Cells[r, c], borderColor);

            ws.Cells[r, c].Style.HorizontalAlignment =
                ExcelHorizontalAlignment.Left;

            ws.Cells[r, c].Style.VerticalAlignment =
                ExcelVerticalAlignment.Center;
        }

        ws.Row(r).Height = 16;

        r++;

        // ============================================================
        // RFQ DETAILS
        // Same structure as legacy GenerateSlip.aspx.cs
        // ============================================================

        string occupancyText = model.Occupancy ?? "";

        var rfqRows = new[]
        {
        new
        {
            Num = "1",
            Label = "Name of Insured:",
            Desc = model.InsuredName ?? ""
        },
        new
        {
            Num = "2",
            Label = "Address",
            Desc = model.Address ?? ""
        },
        new
        {
            Num = "3",
            Label = "Additional Insured",
            Desc = "NA"
        },
        new
        {
            Num = "4",
            Label = "Occupancy",
            Desc = occupancyText
        },
        new
        {
            Num = "5",
            Label = "Type of Policy",
            Desc = model.PolicyType ?? "IAR / Mega policy"
        },
        new
        {
            Num = "6",
            Label = "Policy Period",
            Desc = model.PolicyPeriod ?? ""
        },
        new
        {
            Num = "7",
            Label = "Subject Matter Insured",
            Desc = model.SubjectMatter ?? ""
        },
        new
        {
            Num = "8",
            Label = "Coverage",
            Desc = (model.Coverage ?? "")
                .Replace("\r\n", "\n")
                .Replace("\r", "\n")
        },
        new
        {
            Num = "9",
            Label = "Business Interruption cover",
            Desc = "FLOP & MLOP required;"
        }
    };

        foreach (var row in rfqRows)
        {
            // S.No.
            ws.Cells[r, 1].Value = row.Num;

            XlFont(ws.Cells[r, 1], black, true);
            XlBorder(ws.Cells[r, 1], borderColor);

            ws.Cells[r, 1].Style.HorizontalAlignment =
                ExcelHorizontalAlignment.Center;

            ws.Cells[r, 1].Style.VerticalAlignment =
                ExcelVerticalAlignment.Top;

            // Particular
            ws.Cells[r, 2].Value = row.Label;

            XlFont(ws.Cells[r, 2], black, true);
            XlBorder(ws.Cells[r, 2], borderColor);

            ws.Cells[r, 2].Style.HorizontalAlignment =
                ExcelHorizontalAlignment.Left;

            ws.Cells[r, 2].Style.VerticalAlignment =
                ExcelVerticalAlignment.Top;

            // Description
            ws.Cells[r, 3].Value = row.Desc;

            XlFont(ws.Cells[r, 3], black, false);
            XlBorder(ws.Cells[r, 3], borderColor);

            ws.Cells[r, 3].Style.WrapText = true;

            ws.Cells[r, 3].Style.HorizontalAlignment =
                ExcelHorizontalAlignment.Left;

            ws.Cells[r, 3].Style.VerticalAlignment =
                ExcelVerticalAlignment.Top;

            ws.Cells[r, 1, r, 3].Style.WrapText = true;

            r++;
        }

        // ============================================================
        // INDEMNITY PERIOD
        // ============================================================

        ws.Cells[r, 1].Value = "10";
        ws.Cells[r, 2].Value =
            "Indemnity Period (Loss of Profit cover)";
        ws.Cells[r, 3].Value = "12 months";

        XlFont(ws.Cells[r, 1], black, true);
        XlFont(ws.Cells[r, 2], black, true);
        XlFont(ws.Cells[r, 3], black, false);

        XlBorder(ws.Cells[r, 1], borderColor);
        XlBorder(ws.Cells[r, 2], borderColor);
        XlBorder(ws.Cells[r, 3], borderColor);

        ws.Cells[r, 1].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Center;

        ws.Cells[r, 2].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Left;

        ws.Cells[r, 3].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Left;

        r++;

        // ============================================================
        // SUM INSURED HEADER
        // ============================================================

        ws.Cells[r, 1].Value = "11";
        ws.Cells[r, 2].Value =
            "Sum Insured (Bifurcation in Annexure 1)";
        ws.Cells[r, 3].Value = "";

        XlFont(ws.Cells[r, 1], black, true);
        XlFont(ws.Cells[r, 2], black, true);
        XlFont(ws.Cells[r, 3], black, true);

        XlBorder(ws.Cells[r, 1], borderColor);
        XlBorder(ws.Cells[r, 2], borderColor);
        XlBorder(ws.Cells[r, 3], borderColor);

        ws.Cells[r, 1].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Center;

        r++;

        // ============================================================
        // TOTAL SUM INSURED
        // ============================================================

        ws.Cells[r, 1, r, 2].Merge = true;

        XlBorder(ws.Cells[r, 1, r, 2], borderColor);

        decimal totalSI = model.GrandTotal;

        ws.Cells[r, 3].Value = totalSI;

        ws.Cells[r, 3].Style.Numberformat.Format = "#,##0.00";

        XlFont(ws.Cells[r, 3], black, true);
        XlBorder(ws.Cells[r, 3], borderColor);

        ws.Cells[r, 3].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Right;

        r++;

        // Spacer
        ws.Cells[r, 1].Style.Border.Left.Style =
            ExcelBorderStyle.Thin;

        ws.Cells[r, 1].Style.Border.Left.Color.SetColor(
            borderColor);

        ws.Cells[r, 3].Style.Border.Right.Style =
            ExcelBorderStyle.Thin;

        ws.Cells[r, 3].Style.Border.Right.Color.SetColor(
            borderColor);

        r++;

        // ============================================================
        // ADD ON COVER SECTION
        // ============================================================

        ws.Cells[r, 1].Value = "12";
        ws.Cells[r, 2].Value = "ADD ON COVER:";
        ws.Cells[r, 3].Value = "Values";

        XlFill(ws.Cells[r, 1, r, 3], sectionBg);

        for (int c = 1; c <= 3; c++)
        {
            XlFont(ws.Cells[r, c], black, true);
            XlBorder(ws.Cells[r, c], borderColor);
        }

        ws.Cells[r, 1].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Center;

        ws.Cells[r, 2].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Left;

        ws.Cells[r, 3].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Left;

        r++;

        // ------------------------------------------------------------
        // ADDONS
        // ------------------------------------------------------------

        if (model.Addons != null)
        {
            foreach (var addon in model.Addons)
            {
                ws.Cells[r, 1].Value = "";

                ws.Cells[r, 2].Value =
                    addon.AddonName ?? "";

                XlBorder(ws.Cells[r, 1], borderColor);
                XlBorder(ws.Cells[r, 2], borderColor);

                ws.Cells[r, 2].Style.WrapText = true;

                decimal addonValue;

                if (decimal.TryParse(
                    Convert.ToString(addon.AddonValue),
                    out addonValue))
                {
                    ws.Cells[r, 3].Value = addonValue;
                    ws.Cells[r, 3].Style.Numberformat.Format =
                        "#,##0";
                }
                else
                {
                    ws.Cells[r, 3].Value =
                        addon.AddonValue ?? "";

                    ws.Cells[r, 3].Style.WrapText = true;
                }

                XlFont(ws.Cells[r, 2], black, false);
                XlFont(ws.Cells[r, 3], black, false);

                XlBorder(ws.Cells[r, 3], borderColor);

                ws.Cells[r, 2].Style.HorizontalAlignment =
                    ExcelHorizontalAlignment.Left;

                ws.Cells[r, 3].Style.HorizontalAlignment =
                    ExcelHorizontalAlignment.Left;

                r++;
            }
        }

        // Spacer
        ws.Cells[r, 1].Style.Border.Left.Style =
            ExcelBorderStyle.Thin;

        ws.Cells[r, 1].Style.Border.Left.Color.SetColor(
            borderColor);

        ws.Cells[r, 3].Style.Border.Right.Style =
            ExcelBorderStyle.Thin;

        ws.Cells[r, 3].Style.Border.Right.Color.SetColor(
            borderColor);

        r++;

        // ============================================================
        // CLAUSES
        // ============================================================

        ws.Cells[r, 1].Value = "13";

        ws.Cells[r, 2, r, 3].Merge = true;

        ws.Cells[r, 2].Value = "Clauses";

        XlFill(ws.Cells[r, 1, r, 3], sectionBg);

        XlFont(ws.Cells[r, 1], black, true);
        XlFont(ws.Cells[r, 2], black, true);

        XlBorder(ws.Cells[r, 1], borderColor);
        XlBorder(ws.Cells[r, 2, r, 3], borderColor);

        ws.Cells[r, 1].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Center;

        ws.Cells[r, 2].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Left;

        r++;

        // ------------------------------------------------------------
        // CLAUSE DATA
        // ------------------------------------------------------------

        if (model.Clauses != null)
        {
            foreach (var clause in model.Clauses)
            {
                ws.Cells[r, 1].Value = "";

                ws.Cells[r, 2, r, 3].Merge = true;

                ws.Cells[r, 2].Value =
                    clause ?? "";

                XlBorder(ws.Cells[r, 1], borderColor);
                XlBorder(ws.Cells[r, 2, r, 3], borderColor);

                ws.Cells[r, 2].Style.WrapText = true;

                ws.Cells[r, 2].Style.HorizontalAlignment =
                    ExcelHorizontalAlignment.Left;

                r++;
            }
        }

        // Spacer
        ws.Cells[r, 1].Style.Border.Left.Style =
            ExcelBorderStyle.Thin;

        ws.Cells[r, 1].Style.Border.Left.Color.SetColor(
            borderColor);

        ws.Cells[r, 3].Style.Border.Right.Style =
            ExcelBorderStyle.Thin;

        ws.Cells[r, 3].Style.Border.Right.Color.SetColor(
            borderColor);

        r++;

        // ============================================================
        // SPECIAL CONDITIONS
        // ============================================================

        ws.Cells[r, 1].Value = "14";

        ws.Cells[r, 2, r, 3].Merge = true;

        ws.Cells[r, 2].Value = "Special Conditions";

        XlFill(ws.Cells[r, 1, r, 3], sectionBg);

        XlFont(ws.Cells[r, 1], black, true);
        XlFont(ws.Cells[r, 2], black, true);

        XlBorder(ws.Cells[r, 1], borderColor);
        XlBorder(ws.Cells[r, 2, r, 3], borderColor);

        ws.Cells[r, 1].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Center;

        ws.Cells[r, 2].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Left;

        r++;

        // ------------------------------------------------------------
        // SPECIAL CONDITION DATA
        // ------------------------------------------------------------

        ws.Cells[r, 1].Value = "";

        ws.Cells[r, 2, r, 3].Merge = true;

        ws.Cells[r, 2].Value =
            model.SpecialConditions ?? "";

        XlFont(ws.Cells[r, 2], black, false);

        XlBorder(ws.Cells[r, 1], borderColor);
        XlBorder(ws.Cells[r, 2, r, 3], borderColor);

        ws.Cells[r, 2].Style.WrapText = true;

        ws.Cells[r, 2].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Left;

        ws.Cells[r, 2].Style.VerticalAlignment =
            ExcelVerticalAlignment.Top;

        if (!string.IsNullOrWhiteSpace(model.SpecialConditions))
        {
            int lineCount =
                model.SpecialConditions
                    .Split('\n')
                    .Length;

            ws.Row(r).Height =
                Math.Max(18, lineCount * 15);
        }
        else
        {
            ws.Row(r).Height = 18;
        }

        r++;

        // Spacer
        ws.Cells[r, 1].Style.Border.Left.Style =
            ExcelBorderStyle.Thin;

        ws.Cells[r, 1].Style.Border.Left.Color.SetColor(
            borderColor);

        ws.Cells[r, 3].Style.Border.Right.Style =
            ExcelBorderStyle.Thin;

        ws.Cells[r, 3].Style.Border.Right.Color.SetColor(
            borderColor);

        r++;

        // ============================================================
        // DEDUCTIBLES
        // ============================================================

        ws.Cells[r, 1].Value = "15";

        ws.Cells[r, 2, r, 3].Merge = true;

        ws.Cells[r, 2].Value = "Deductibles";

        XlFill(ws.Cells[r, 1, r, 3], sectionBg);

        XlFont(ws.Cells[r, 1], black, true);
        XlFont(ws.Cells[r, 2], black, true);

        XlBorder(ws.Cells[r, 1], borderColor);
        XlBorder(ws.Cells[r, 2, r, 3], borderColor);

        ws.Cells[r, 1].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Center;

        ws.Cells[r, 2].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Left;

        r++;

        if (model.Deductibles != null)
        {
            foreach (var ded in model.Deductibles)
            {
                ws.Cells[r, 1].Value = "";

                ws.Cells[r, 2].Value = ded.Deductible ?? "";
                ws.Cells[r, 3].Value = ded.DeductibleValue ?? "";

                XlFont(ws.Cells[r, 2], black, false);
                XlFont(ws.Cells[r, 3], black, false);

                XlBorder(ws.Cells[r, 1], borderColor);
                XlBorder(ws.Cells[r, 2], borderColor);
                XlBorder(ws.Cells[r, 3], borderColor);

                ws.Cells[r, 2, r, 3].Style.WrapText = true;

                ws.Cells[r, 2, r, 3].Style.HorizontalAlignment =
                    ExcelHorizontalAlignment.Left;

                ws.Cells[r, 2, r, 3].Style.VerticalAlignment =
                    ExcelVerticalAlignment.Top;

                // Wrapped text in a normal (non-merged) cell: give the row room.
                int valueLines = Math.Max(
                    1,
                    (int)Math.Ceiling((ded.DeductibleValue ?? "").Length / 55.0));
                ws.Row(r).Height = Math.Max(18, valueLines * 15);

                r++;
            }
        }


        r--;

        // ============================================================
        // SHEET 1 FINAL FORMATTING
        // ============================================================

        ws.Cells[1, 1, r, 3].Style.Font.Name = "Arial";

        ws.Cells[1, 1, r, 3].Style.VerticalAlignment =
            ExcelVerticalAlignment.Top;

        // ============================================================
        // SHEET 2 - IAR ANNEXURE 1
        // ============================================================

        var ws2 = package.Workbook.Worksheets.Add(
            "IAR Annexure 1");

        ws2.View.ShowGridLines = false;

        ws2.Cells.Style.Font.Name = "Arial";
        ws2.Cells.Style.Font.Size = 10;

        ws2.Column(1).Width = 22;
        ws2.Column(2).Width = 18;
        ws2.Column(3).Width = 22;
        ws2.Column(4).Width = 18;
        ws2.Column(5).Width = 18;
        ws2.Column(6).Width = 18;
        ws2.Column(7).Width = 18;

        int ar = 1;

        // ------------------------------------------------------------
        // TITLE
        // ------------------------------------------------------------

        ws2.Cells[ar, 1, ar, 7].Merge = true;

        ws2.Cells[ar, 1].Value =
            "IAR ANNEXURE 1 - Location Wise Sum Insured";

        XlFill(ws2.Cells[ar, 1, ar, 7], titleBg);
        XlFont(ws2.Cells[ar, 1, ar, 7], black, true, 11);
        XlBorder(ws2.Cells[ar, 1, ar, 7], borderColor);

        ws2.Cells[ar, 1].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Center;

        ws2.Cells[ar, 1].Style.VerticalAlignment =
            ExcelVerticalAlignment.Center;

        ws2.Row(ar).Height = 20;

        ar++;

        // ------------------------------------------------------------
        // ANNEXURE HEADER
        // ------------------------------------------------------------

        string[] annexHeaders =
        {
        "Company Name",
        "MD",
        "MBD (already\nconsidered in MD SI)",
        "Stocks",
        "BI",
        "Other",
        "Total"
    };

        for (int c = 1; c <= 7; c++)
        {
            ws2.Cells[ar, c].Value =
                annexHeaders[c - 1];

            XlFont(ws2.Cells[ar, c], black, true);
            XlBorder(ws2.Cells[ar, c], borderColor);

            ws2.Cells[ar, c].Style.WrapText = true;

            ws2.Cells[ar, c].Style.HorizontalAlignment =
                c == 1
                    ? ExcelHorizontalAlignment.Left
                    : ExcelHorizontalAlignment.Right;

            ws2.Cells[ar, c].Style.VerticalAlignment =
                ExcelVerticalAlignment.Center;
        }

        ws2.Row(ar).Height = 36;

        ar++;

        int annexDataStart = ar;

        // ------------------------------------------------------------
        // LOCATION DATA
        // ------------------------------------------------------------

        if (model.Locations != null)
        {
            foreach (var loc in model.Locations)
            {
                decimal building =
                    Convert.ToDecimal(loc.Building);

                decimal plant =
                    Convert.ToDecimal(loc.PlantAndMachinery);

                decimal furniture =
                    Convert.ToDecimal(loc.Furniture);

                decimal stock =
                    Convert.ToDecimal(loc.Stock);

                decimal other =
                    Convert.ToDecimal(loc.Other);

                // Same business mapping as legacy export:
                //
                // MD      = Building + Furniture + Plant & Machinery
                // MBD     = Furniture
                // Stocks  = Stock
                // BI      = Other
                // Total   = MD + Stocks + Other

                decimal md =
                    building +
                    furniture +
                    plant;

                decimal mbd =
                    furniture;

                decimal bi =
                    other;

                decimal total =
                    md +
                    stock +
                    other;

                ws2.Cells[ar, 1].Value =
                    loc.CompanyName ?? "";

                XlFont(ws2.Cells[ar, 1], black, false);
                XlBorder(ws2.Cells[ar, 1], borderColor);

                ws2.Cells[ar, 1].Style.HorizontalAlignment =
                    ExcelHorizontalAlignment.Left;

                decimal[] values =
                {
                md,
                mbd,
                stock,
                bi,
                other,
                total
            };

                for (int c = 2; c <= 7; c++)
                {
                    ws2.Cells[ar, c].Value =
                        values[c - 2];

                    ws2.Cells[ar, c].Style.Numberformat.Format =
                        "#,##0";

                    XlFont(
                        ws2.Cells[ar, c],
                        black,
                        c == 7);

                    XlBorder(
                        ws2.Cells[ar, c],
                        borderColor);

                    ws2.Cells[ar, c].Style.HorizontalAlignment =
                        ExcelHorizontalAlignment.Right;
                }

                ws2.Row(ar).Height = 16;

                ar++;
            }
        }

        // ------------------------------------------------------------
        // ANNEXURE TOTAL
        // ------------------------------------------------------------

        ws2.Cells[ar, 1].Value = "Total";

        XlFont(ws2.Cells[ar, 1], black, true);
        XlBorder(ws2.Cells[ar, 1], borderColor);

        string[] annexColumns =
        {
        "B", "C", "D", "E", "F", "G"
    };

        for (int c = 2; c <= 7; c++)
        {
            string col = annexColumns[c - 2];

            if (ar > annexDataStart)
            {
                ws2.Cells[ar, c].Formula =
                    $"=SUM({col}{annexDataStart}:{col}{ar - 1})";
            }
            else
            {
                ws2.Cells[ar, c].Value = 0;
            }

            ws2.Cells[ar, c].Style.Numberformat.Format =
                "#,##0";

            XlFont(ws2.Cells[ar, c], black, true);
            XlBorder(ws2.Cells[ar, c], borderColor);

            ws2.Cells[ar, c].Style.HorizontalAlignment =
                ExcelHorizontalAlignment.Right;
        }

        ws2.Row(ar).Height = 18;

        // Same as legacy - Other column hidden.
        ws2.Column(6).Hidden = true;

        // ============================================================
        // SHEET 3 - IAR CLAIM EXPERIENCE
        // ============================================================

        var ws3 = package.Workbook.Worksheets.Add(
            "IAR Claim exp.");

        ws3.View.ShowGridLines = false;

        ws3.Cells.Style.Font.Name = "Arial";
        ws3.Cells.Style.Font.Size = 10;

        ws3.Column(1).Width = 12;
        ws3.Column(2).Width = 18;
        ws3.Column(3).Width = 18;
        ws3.Column(4).Width = 14;

        int cr = 1;

        // ------------------------------------------------------------
        // CLAIM TITLE
        // ------------------------------------------------------------

        ws3.Cells[cr, 1, cr, 4].Merge = true;

        ws3.Cells[cr, 1].Value =
            "CLAIMS EXPERIENCE";

        XlFill(ws3.Cells[cr, 1, cr, 4], titleBg);
        XlFont(ws3.Cells[cr, 1, cr, 4], black, true, 12);
        XlBorder(ws3.Cells[cr, 1, cr, 4], borderColor);

        ws3.Cells[cr, 1].Style.HorizontalAlignment =
            ExcelHorizontalAlignment.Center;

        ws3.Cells[cr, 1].Style.VerticalAlignment =
            ExcelVerticalAlignment.Center;

        ws3.Row(cr).Height = 22;

        cr++;

        // ------------------------------------------------------------
        // CLAIM COMPANIES
        // ------------------------------------------------------------

        if (model.ClaimCompanies != null)
        {
            foreach (var company in model.ClaimCompanies)
            {
                // Company name
                ws3.Cells[cr, 1, cr, 4].Merge = true;

                ws3.Cells[cr, 1].Value =
                    company.CompanyName ?? "";

                XlFill(
                    ws3.Cells[cr, 1, cr, 4],
                    sectionBg);

                XlFont(
                    ws3.Cells[cr, 1, cr, 4],
                    black,
                    true);

                XlBorder(
                    ws3.Cells[cr, 1, cr, 4],
                    borderColor);

                ws3.Cells[cr, 1].Style.HorizontalAlignment =
                    ExcelHorizontalAlignment.Left;

                ws3.Row(cr).Height = 16;

                cr++;

                // ----------------------------------------------------
                // CLAIM HEADER
                // ----------------------------------------------------

                string[] claimHeaders =
                {
                "Year",
                "Premium\nbef. GST",
                "Incurred\nclaims",
                "Claims\nRatio"
            };

                for (int c = 1; c <= 4; c++)
                {
                    ws3.Cells[cr, c].Value =
                        claimHeaders[c - 1];

                    XlFont(
                        ws3.Cells[cr, c],
                        black,
                        true);

                    XlBorder(
                        ws3.Cells[cr, c],
                        borderColor);

                    ws3.Cells[cr, c].Style.WrapText = true;

                    ws3.Cells[cr, c].Style.HorizontalAlignment =
                        c == 1
                            ? ExcelHorizontalAlignment.Left
                            : ExcelHorizontalAlignment.Right;

                    ws3.Cells[cr, c].Style.VerticalAlignment =
                        ExcelVerticalAlignment.Center;
                }

                ws3.Row(cr).Height = 28;

                cr++;

                int claimStart = cr;

                // ----------------------------------------------------
                // CLAIM ROWS
                // ----------------------------------------------------

                if (company.Rows != null)
                {
                    foreach (var claim in company.Rows)
                    {
                        ws3.Cells[cr, 1].Value =
                            claim.Year;

                        XlFont(
                            ws3.Cells[cr, 1],
                            black,
                            false);

                        XlBorder(
                            ws3.Cells[cr, 1],
                            borderColor);

                        ws3.Cells[cr, 1].Style.HorizontalAlignment =
                            ExcelHorizontalAlignment.Left;

                        ws3.Cells[cr, 2].Value =
                            claim.Premium;

                        ws3.Cells[cr, 2].Style.Numberformat.Format =
                            "#,##0.000";

                        XlBorder(
                            ws3.Cells[cr, 2],
                            borderColor);

                        ws3.Cells[cr, 2].Style.HorizontalAlignment =
                            ExcelHorizontalAlignment.Right;

                        ws3.Cells[cr, 3].Value =
                            claim.Incurred;

                        ws3.Cells[cr, 3].Style.Numberformat.Format =
                            "#,##0.000";

                        XlBorder(
                            ws3.Cells[cr, 3],
                            borderColor);

                        ws3.Cells[cr, 3].Style.HorizontalAlignment =
                            ExcelHorizontalAlignment.Right;

                        // Formula exactly like legacy export
                        ws3.Cells[cr, 4].Formula =
                            $"=IFERROR(C{cr}/B{cr},0)";

                        ws3.Cells[cr, 4].Style.Numberformat.Format =
                            "0%";

                        XlBorder(
                            ws3.Cells[cr, 4],
                            borderColor);

                        ws3.Cells[cr, 4].Style.HorizontalAlignment =
                            ExcelHorizontalAlignment.Right;

                        ws3.Row(cr).Height = 16;

                        cr++;
                    }
                }

                // ----------------------------------------------------
                // COMPANY TOTAL
                // ----------------------------------------------------

                int claimEnd = cr - 1;

                ws3.Cells[cr, 1].Value = "TOTAL";

                XlFont(
                    ws3.Cells[cr, 1],
                    black,
                    true);

                XlBorder(
                    ws3.Cells[cr, 1],
                    borderColor);

                if (claimEnd >= claimStart)
                {
                    ws3.Cells[cr, 2].Formula =
                        $"=SUM(B{claimStart}:B{claimEnd})";

                    ws3.Cells[cr, 3].Formula =
                        $"=SUM(C{claimStart}:C{claimEnd})";
                }
                else
                {
                    ws3.Cells[cr, 2].Value = 0;
                    ws3.Cells[cr, 3].Value = 0;
                }

                ws3.Cells[cr, 2].Style.Numberformat.Format =
                    "#,##0.000";

                ws3.Cells[cr, 3].Style.Numberformat.Format =
                    "#,##0.000";

                ws3.Cells[cr, 4].Formula =
                    $"=IFERROR(C{cr}/B{cr},0)";

                ws3.Cells[cr, 4].Style.Numberformat.Format =
                    "0%";

                for (int c = 2; c <= 4; c++)
                {
                    XlFont(
                        ws3.Cells[cr, c],
                        black,
                        true);

                    XlBorder(
                        ws3.Cells[cr, c],
                        borderColor);

                    ws3.Cells[cr, c].Style.HorizontalAlignment =
                        ExcelHorizontalAlignment.Right;
                }

                ws3.Row(cr).Height = 16;

                cr++;

                // Spacer
                cr++;
            }
        }

        // ============================================================
        // CONSOLIDATED CLAIM TOTAL
        //
        // Legacy code creates a consolidated block.
        // ============================================================

        if (model.ClaimCompanies != null &&
            model.ClaimCompanies.Any())
        {
            var allClaimRows =
                model.ClaimCompanies
                    .Where(x => x.Rows != null)
                    .SelectMany(x => x.Rows)
                    .ToList();

            if (allClaimRows.Count > 0)
            {
                ws3.Cells[cr, 1, cr, 4].Merge = true;

                ws3.Cells[cr, 1].Value =
                    "TOTAL (Consolidated)";

                XlFill(
                    ws3.Cells[cr, 1, cr, 4],
                    sectionBg);

                XlFont(
                    ws3.Cells[cr, 1, cr, 4],
                    black,
                    true);

                XlBorder(
                    ws3.Cells[cr, 1, cr, 4],
                    borderColor);

                cr++;

                string[] consolidatedHeaders =
                {
                "Year",
                "Premium\nbef. GST",
                "Incurred\nclaims",
                "Claims\nRatio"
            };

                for (int c = 1; c <= 4; c++)
                {
                    ws3.Cells[cr, c].Value =
                        consolidatedHeaders[c - 1];

                    XlFont(
                        ws3.Cells[cr, c],
                        black,
                        true);

                    XlBorder(
                        ws3.Cells[cr, c],
                        borderColor);

                    ws3.Cells[cr, c].Style.WrapText = true;

                    ws3.Cells[cr, c].Style.HorizontalAlignment =
                        c == 1
                            ? ExcelHorizontalAlignment.Left
                            : ExcelHorizontalAlignment.Right;
                }

                cr++;

                int consStart = cr;

                var yearGroups =
                    allClaimRows
                        .GroupBy(x => x.Year)
                        .OrderBy(x => x.Key);

                foreach (var yearGroup in yearGroups)
                {
                    decimal premium =
                        yearGroup.Sum(x => x.Premium);

                    decimal incurred =
                        yearGroup.Sum(x => x.Incurred);

                    ws3.Cells[cr, 1].Value =
                        yearGroup.Key;

                    ws3.Cells[cr, 2].Value =
                        premium;

                    ws3.Cells[cr, 3].Value =
                        incurred;

                    ws3.Cells[cr, 4].Formula =
                        $"=IFERROR(C{cr}/B{cr},0)";

                    ws3.Cells[cr, 2].Style.Numberformat.Format =
                        "#,##0.000";

                    ws3.Cells[cr, 3].Style.Numberformat.Format =
                        "#,##0.000";

                    ws3.Cells[cr, 4].Style.Numberformat.Format =
                        "0%";

                    for (int c = 1; c <= 4; c++)
                    {
                        XlBorder(
                            ws3.Cells[cr, c],
                            borderColor);

                        ws3.Cells[cr, c].Style.HorizontalAlignment =
                            c == 1
                                ? ExcelHorizontalAlignment.Left
                                : ExcelHorizontalAlignment.Right;
                    }

                    cr++;
                }

                int consEnd = cr - 1;

                // Consolidated total
                ws3.Cells[cr, 1].Value = "TOTAL";

                XlFont(
                    ws3.Cells[cr, 1],
                    black,
                    true);

                XlBorder(
                    ws3.Cells[cr, 1],
                    borderColor);

                if (consEnd >= consStart)
                {
                    ws3.Cells[cr, 2].Formula =
                        $"=SUM(B{consStart}:B{consEnd})";

                    ws3.Cells[cr, 3].Formula =
                        $"=SUM(C{consStart}:C{consEnd})";
                }
                else
                {
                    ws3.Cells[cr, 2].Value = 0;
                    ws3.Cells[cr, 3].Value = 0;
                }

                ws3.Cells[cr, 4].Formula =
                    $"=IFERROR(C{cr}/B{cr},0)";

                ws3.Cells[cr, 2].Style.Numberformat.Format =
                    "#,##0.000";

                ws3.Cells[cr, 3].Style.Numberformat.Format =
                    "#,##0.000";

                ws3.Cells[cr, 4].Style.Numberformat.Format =
                    "0%";

                for (int c = 2; c <= 4; c++)
                {
                    XlFont(
                        ws3.Cells[cr, c],
                        black,
                        true);

                    XlBorder(
                        ws3.Cells[cr, c],
                        borderColor);

                    ws3.Cells[cr, c].Style.HorizontalAlignment =
                        ExcelHorizontalAlignment.Right;
                }
            }
        }

        // ============================================================
        // FINAL WORKBOOK SETTINGS
        // ============================================================

        ws2.View.FreezePanes(3, 1);
        ws3.View.FreezePanes(3, 1);

        ws2.Cells[1, 1, ar, 7].Style.Font.Name = "Arial";
        ws3.Cells[1, 1, cr, 4].Style.Font.Name = "Arial";

        return package.GetAsByteArray();
    }

    public byte[] BuildWord(GenerateSlipViewModel model)
    {
        var sb = new StringBuilder();

        sb.Append(@"
<html xmlns:o='urn:schemas-microsoft-com:office:office'
      xmlns:w='urn:schemas-microsoft-com:office:word'
      xmlns='http://www.w3.org/TR/REC-html40'>
<head>
<meta charset='utf-8'/>
<style>
body { font-family: Arial, Helvetica, sans-serif; color:#10184f; font-size:12px; }
h2 { color:#0638bd; font-size:16px; border-bottom:2px solid #0638bd; padding-bottom:4px; }
table { width:100%; border-collapse:collapse; font-size:11px; margin-bottom:14px; }
th { background:#f3f7fd; color:#0a278d; border:1px solid #dce4f0; padding:8px; text-align:center; }
td { border:1px solid #dce4f0; padding:8px; vertical-align:top; }
.label { font-weight:bold; width:220px; }
.total { font-weight:bold; background:#f5f8fc; }
</style>
</head><body>");

        sb.Append("<h2>1. RFQ-IAR</h2><table>");
        AddWordRfq(sb, "1", "Unique Number", model.UniqueNumber);
        AddWordRfq(sb, "2", "Name of Insured", model.InsuredName);
        AddWordRfq(sb, "3", "Address", model.Address.Replace("\r\n", "\n").Replace("\n", "<br/>"));
        AddWordRfq(sb, "4", "Additional Insured", "As per policy schedule");
        AddWordRfq(sb, "5", "Occupancy", model.Occupancy.Replace("\r\n", "\n").Replace("\n", "<br/>"));
        AddWordRfq(sb, "6", "Type of Policy", model.PolicyType);
        AddWordRfq(sb, "7", "Policy Period", model.PolicyPeriod);
        AddWordRfq(sb, "8", "Subject Matter Insured", model.SubjectMatter);
        AddWordRfq(sb, "9", "Coverage", model.Coverage.Replace("\r\n", "\n").Replace("\n", "<br/>"));
        AddWordRfq(sb, "10", "Business Interruption cover", "FLOP &amp; MLOP required");
        AddWordRfq(sb, "11", "Indemnity Period (Loss of Profit cover)", "12 months");
        AddWordRfq(sb, "12", "Sum Insured (Bifurcation in Annexure 1)", model.SumInsured);
        sb.Append("</table>");

        sb.Append("<h2>2. ANNEXURE A</h2>");
        sb.Append("<table><thead><tr>");
        foreach (var h in new[] { "Sr. No.", "Company Name", "Building", "Plant & Machinery", "Stock", "Furniture", "Others", "Total SI" })
            sb.Append("<th>").Append(WebUtility.HtmlEncode(h)).Append("</th>");
        sb.Append("</tr></thead><tbody>");

        foreach (var x in model.Locations)
        {
            sb.Append("<tr>");
            AddTd(sb, x.SrNo.ToString());
            AddTd(sb, x.CompanyName);
            //AddTd(sb, x.Address.Replace("\r\n", "\n").Replace("\n", "<br/>"));
            AddTd(sb, x.Building.ToString("N0", India));
            AddTd(sb, x.PlantAndMachinery.ToString("N0", India));
            AddTd(sb, x.Stock.ToString("N0", India));
            AddTd(sb, x.Furniture.ToString("N0", India));
            AddTd(sb, x.Other.ToString("N0", India));
            AddTd(sb, x.Total.ToString("N0", India));
            sb.Append("</tr>");
        }

        sb.Append("<tr class='total'><td colspan='3'>TOTAL</td>");
        foreach (var total in new[]
        {
            model.TotalBuilding, model.TotalPlantAndMachinery, model.TotalStock,
            model.TotalFurniture, model.TotalOther, model.GrandTotal
        })
            sb.Append("<td>").Append(total.ToString("N0", India)).Append("</td>");
        sb.Append("</tr></tbody></table>");

        if (model.HasClaims)
        {
            sb.Append("<h2>3. IAR CLAIM EXPERIENCE</h2>");
            sb.Append("<table><thead><tr><th>Company</th><th>Year</th><th>Premium bef. GST</th><th>Incurred Claims</th><th>Claims Ratio</th></tr></thead><tbody>");

            foreach (var company in model.ClaimCompanies)
            {
                foreach (var row in company.Rows)
                {
                    sb.Append("<tr").Append(row.IsTotal ? " class='total'" : "").Append(">");
                    AddTd(sb, company.CompanyName);
                    AddTd(sb, row.Year);
                    AddTd(sb, row.Premium.ToString("N3", India));
                    AddTd(sb, row.Incurred.ToString("N3", India));
                    AddTd(sb, row.Ratio.ToString("N2", India) + "%");
                    sb.Append("</tr>");
                }
            }

            sb.Append("</tbody></table>");
        }

        if (model.HasAddons)
        {
            sb.Append("<h2>4. ADD ON COVERS</h2><table><thead><tr><th>Add On Cover</th><th>Values / Limit</th></tr></thead><tbody>");
            foreach (var x in model.Addons)
            {
                sb.Append("<tr>");
                AddTd(sb, x.AddonName);
                AddTd(sb, x.AddonValue);
                sb.Append("</tr>");
            }
            sb.Append("</tbody></table>");
        }

        if (model.HasClauses)
        {
            sb.Append("<h2>5. CLAUSES</h2><ul>");
            foreach (var x in model.Clauses)
                sb.Append("<li>").Append(WebUtility.HtmlEncode(x)).Append("</li>");
            sb.Append("</ul>");
        }

        if (model.HasSpecialConditions)
        {
            sb.Append("<h2>6. SPECIAL CONDITIONS</h2><div>");
            sb.Append(WebUtility.HtmlEncode(model.SpecialConditions).Replace("\r\n", "<br/>").Replace("\n", "<br/>"));
            sb.Append("</div>");
        }

        if (model.HasDeductibles)
        {
            sb.Append("<h2>7. DEDUCTIBLES</h2><table><thead><tr><th>Deductible</th><th>Deductible Value</th></tr></thead><tbody>");
            foreach (var x in model.Deductibles)
            {
                sb.Append("<tr>");
                AddTd(sb, x.Deductible);
                AddTd(sb, x.DeductibleValue);
                sb.Append("</tr>");
            }
            sb.Append("</tbody></table>");
        }

        if (model.HasNotes)
        {
            sb.Append("<h2>8. NOTES</h2><div>");
            sb.Append(WebUtility.HtmlEncode(model.Notes).Replace("\r\n", "<br/>").Replace("\n", "<br/>"));
            sb.Append("</div>");
        }

        sb.Append("</body></html>");
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    public byte[] BuildPdf(GenerateSlipViewModel model)
    {
        using var ms = new MemoryStream();
        using var document = new PdfDocument(PdfPageSize.A4, 30f, 30f, 30f, 35f);
        PdfWriter.GetInstance(document, ms);
        document.Open();

        var titleFont = FontFactory.GetFont(
    FontFactory.HELVETICA_BOLD,
    14f,
    iTextSharp.text.Font.BOLD,
    new PdfBaseColor(7, 56, 183));

        var headerFont = FontFactory.GetFont(
            FontFactory.HELVETICA_BOLD,
            9f,
            iTextSharp.text.Font.BOLD,
            new PdfBaseColor(255, 255, 255));

        var bodyFont = FontFactory.GetFont(
            FontFactory.HELVETICA,
            8f,
            iTextSharp.text.Font.NORMAL,
            new PdfBaseColor(0, 0, 0));

        var boldFont = FontFactory.GetFont(
            FontFactory.HELVETICA_BOLD,
            8f,
            iTextSharp.text.Font.BOLD,
            new PdfBaseColor(0, 0, 0));

        AddPdfSectionHeader(document, "1. RFQ-IAR", titleFont);
        var rfq = new PdfPTable(3) { WidthPercentage = 100 };
        rfq.SetWidths(new[] { 8f, 30f, 62f });
        string[,] rows =
        {
            { "1", "Unique Number", model.UniqueNumber },
            { "2", "Name of Insured", model.InsuredName },
            { "3", "Address", model.Address },
            { "4", "Additional Insured", "As per policy schedule" },
            { "5", "Occupancy", model.Occupancy },
            { "6", "Type of Policy", model.PolicyType },
            { "7", "Policy Period", model.PolicyPeriod },
            { "8", "Subject Matter Insured", model.SubjectMatter },
            { "9", "Coverage", model.Coverage },
            { "10", "Business Interruption cover", "FLOP & MLOP required" },
            { "11", "Indemnity Period (Loss of Profit cover)", "12 months" },
            { "12", "Sum Insured (Bifurcation in Annexure 1)", model.SumInsured }
        };

        for (int i = 0; i < rows.GetLength(0); i++)
        {
            rfq.AddCell(PdfCell(rows[i, 0], boldFont, Element.ALIGN_CENTER));
            rfq.AddCell(PdfCell(rows[i, 1], boldFont, Element.ALIGN_LEFT));
            rfq.AddCell(PdfCell(rows[i, 2], bodyFont, Element.ALIGN_LEFT));
        }
        document.Add(rfq);

        AddPdfSectionHeader(document, "2. ANNEXURE A", titleFont);

        // IMPORTANT: this table has exactly 8 columns. The previous version
        // declared 9 columns but supplied only 8 cells per row, which shifted
        // cells and made Sr. No./Company/Total appear in the wrong columns.
        var table = new PdfPTable(8) { WidthPercentage = 100 };
        table.SetWidths(new[] { 6f, 24f, 13f, 13f, 12f, 11f, 10f, 13f });
        table.HeaderRows = 1;

        foreach (var h in new[] { "Sr.", "Company", "Building", "P&M", "Stock", "Furniture", "Others", "Total" })
            table.AddCell(PdfCell(h, headerFont, Element.ALIGN_CENTER, new PdfBaseColor(7, 59, 194)));

        foreach (var x in model.Locations)
        {
            AddPdfCell(table, x.SrNo.ToString(), bodyFont);
            AddPdfCell(table, x.CompanyName, bodyFont);
            AddPdfCell(table, x.Building.ToString("N0", India), bodyFont);
            AddPdfCell(table, x.PlantAndMachinery.ToString("N0", India), bodyFont);
            AddPdfCell(table, x.Stock.ToString("N0", India), bodyFont);
            AddPdfCell(table, x.Furniture.ToString("N0", India), bodyFont);
            AddPdfCell(table, x.Other.ToString("N0", India), bodyFont);
            AddPdfCell(table, x.Total.ToString("N0", India), boldFont);
        }

        // 2 label cells + 6 numeric cells = exactly 8 columns.
        var totalLabel = PdfCell("TOTAL", boldFont, Element.ALIGN_CENTER);
        totalLabel.Colspan = 2;
        table.AddCell(totalLabel);

        foreach (var x in new[]
        {
            model.TotalBuilding, model.TotalPlantAndMachinery, model.TotalStock,
            model.TotalFurniture, model.TotalOther, model.GrandTotal
        })
            AddPdfCell(table, x.ToString("N0", India), boldFont);

        document.Add(table);

        if (model.HasClaims)
        {
            AddPdfSectionHeader(document, "3. IAR CLAIM EXPERIENCE", titleFont);
            foreach (var company in model.ClaimCompanies)
            {
                document.Add(new PdfParagraph(company.CompanyName, boldFont));
                var ct = new PdfPTable(4) { WidthPercentage = 100 };
                ct.SetWidths(new[] { 20f, 30f, 30f, 20f });
                foreach (var h in new[] { "Year", "Premium bef. GST", "Incurred Claims", "Claims Ratio" })
                    ct.AddCell(PdfCell(h, headerFont, Element.ALIGN_CENTER, new PdfBaseColor(7, 59, 194)));

                foreach (var row in company.Rows)
                {
                    var font = row.IsTotal ? boldFont : bodyFont;
                    AddPdfCell(ct, row.Year, font);
                    AddPdfCell(ct, row.Premium.ToString("N3", India), font);
                    AddPdfCell(ct, row.Incurred.ToString("N3", India), font);
                    AddPdfCell(ct, row.Ratio.ToString("N2", India) + "%", font);
                }
                document.Add(ct);
                document.Add(new PdfParagraph(" ", bodyFont));
            }
        }

        if (model.HasAddons)
        {
            AddPdfSectionHeader(document, "4. ADD ON COVERS", titleFont);
            var at = new PdfPTable(2) { WidthPercentage = 100 };
            at.SetWidths(new[] { 60f, 40f });
            at.AddCell(PdfCell("Add On Cover", headerFont, Element.ALIGN_CENTER, new PdfBaseColor(7, 59, 194)));
            at.AddCell(PdfCell("Values / Limit", headerFont, Element.ALIGN_CENTER, new PdfBaseColor(7, 59, 194)));
            foreach (var x in model.Addons)
            {
                AddPdfCell(at, x.AddonName, bodyFont);
                AddPdfCell(at, x.AddonValue, bodyFont);
            }
            document.Add(at);
        }

        if (model.HasClauses)
        {
            AddPdfSectionHeader(document, "5. CLAUSES", titleFont);
            foreach (var clause in model.Clauses)
                document.Add(new PdfParagraph("• " + clause, bodyFont));
        }

        if (model.HasSpecialConditions)
        {
            AddPdfSectionHeader(document, "6. SPECIAL CONDITIONS", titleFont);
            document.Add(new PdfParagraph(model.SpecialConditions, bodyFont));
        }

        if (model.HasDeductibles)
        {
            AddPdfSectionHeader(document, "7. DEDUCTIBLES", titleFont);
            var dt = new PdfPTable(2) { WidthPercentage = 100 };
            dt.SetWidths(new[] { 30f, 70f });
            dt.AddCell(PdfCell("Deductible", headerFont, Element.ALIGN_CENTER, new PdfBaseColor(7, 59, 194)));
            dt.AddCell(PdfCell("Deductible Value", headerFont, Element.ALIGN_CENTER, new PdfBaseColor(7, 59, 194)));
            foreach (var x in model.Deductibles)
            {
                AddPdfCell(dt, x.Deductible, bodyFont);
                AddPdfCell(dt, x.DeductibleValue, bodyFont);
            }
            document.Add(dt);
        }

        if (model.HasNotes)
        {
            AddPdfSectionHeader(document, "8. NOTES", titleFont);
            document.Add(new PdfParagraph(model.Notes, bodyFont));
        }

        document.Close();
        return ms.ToArray();
    }

    private void XlFont(
    ExcelRange rng,
    Color color,
    bool bold = false,
    float size = 10)
    {
        rng.Style.Font.Name = "Arial";
        rng.Style.Font.Color.SetColor(color);
        rng.Style.Font.Bold = bold;
        rng.Style.Font.Size = size;
    }

    private void XlFill(
        ExcelRange rng,
        Color bg)
    {
        rng.Style.Fill.PatternType =
            ExcelFillStyle.Solid;

        rng.Style.Fill.BackgroundColor.SetColor(bg);
    }

    private void XlBorder(
        ExcelRange rng,
        Color color)
    {
        var border = rng.Style.Border;

        border.Top.Style =
            ExcelBorderStyle.Thin;

        border.Bottom.Style =
            ExcelBorderStyle.Thin;

        border.Left.Style =
            ExcelBorderStyle.Thin;

        border.Right.Style =
            ExcelBorderStyle.Thin;

        border.Top.Color.SetColor(color);
        border.Bottom.Color.SetColor(color);
        border.Left.Color.SetColor(color);
        border.Right.Color.SetColor(color);
    }
    private static void StyleHeader(ExcelRange range)
    {
        range.Style.Font.Bold = true;
        range.Style.Fill.PatternType = ExcelFillStyle.Solid;
        range.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(201, 216, 240));
        range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        StyleBorder(range);
    }

    private static void StyleBorder(ExcelRange range)
    {
        var border = range.Style.Border;
        border.Top.Style = ExcelBorderStyle.Thin;
        border.Bottom.Style = ExcelBorderStyle.Thin;
        border.Left.Style = ExcelBorderStyle.Thin;
        border.Right.Style = ExcelBorderStyle.Thin;
    }

    private static void AddWordRfq(StringBuilder sb, string number, string label, string value)
    {
        sb.Append("<tr><td>").Append(number).Append("</td><td class='label'>")
          .Append(WebUtility.HtmlEncode(label)).Append("</td><td>")
          .Append(value).Append("</td></tr>");
    }

    private static void AddTd(StringBuilder sb, string value)
    {
        sb.Append("<td>").Append(WebUtility.HtmlEncode(value ?? "")).Append("</td>");
    }

    private static void AddPdfSectionHeader(PdfDocument document, string text, PdfFont font)
    {
        document.Add(new PdfParagraph(text, font) { SpacingBefore = 8f, SpacingAfter = 6f });
    }

    private static PdfPCell PdfCell(
        string text,
        PdfFont font,
        int alignment,
        PdfBaseColor background = null)
    {
        var cell = new PdfPCell(new Phrase(text ?? "", font))
        {
            HorizontalAlignment = alignment,
            VerticalAlignment = Element.ALIGN_MIDDLE,
            Padding = 4f,
            NoWrap = false
        };

        if (background != null)
            cell.BackgroundColor = background;

        return cell;
    }

    private static void AddPdfCell(PdfPTable table, string text, PdfFont font)
    {
        table.AddCell(PdfCell(text, font, Element.ALIGN_CENTER));
    }
}
