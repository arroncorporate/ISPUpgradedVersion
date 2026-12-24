

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ArronInsurance.Api.Models.Engineering;
using ArronInsurance.Api.Services.Engineering;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using OfficeOpenXml;
using OfficeOpenXml.Style;
namespace ArronInsurance.Api.Controllers;

[Route("[controller]")]
[Authorize]
public sealed class EngineeringAboveGenerateSlipController : Controller
{
    private readonly IEngineeringAboveGenerateSlipService _service;
    private readonly IEngineeringAboveGenerateSlipExportService _exports;

    public EngineeringAboveGenerateSlipController(
        IEngineeringAboveGenerateSlipService service,
        IEngineeringAboveGenerateSlipExportService exports)
    {
        _service = service;
        _exports = exports;
    }

    [HttpGet("")]
    [HttpGet("Index")]
    public async Task<IActionResult> Index(
        long quoteId,
        long quotationId,
        int productId = 0,
        bool print = false,
        bool mailsent = false,
        string? to = null,
        CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest("quoteId and quotationId are required.");

        var target = "/Engineering/generate-slip.html?quoteId=" + quoteId + "&quotationId=" + quotationId + "&productId=" + productId;
        if (print) target += "&print=true";
        if (mailsent) target += "&mailsent=true";
        if (!string.IsNullOrWhiteSpace(to)) target += "&to=" + Uri.EscapeDataString(to);
        return Redirect(target);
    }

    [HttpGet("Data")]
    public async Task<IActionResult> Data(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "quoteId and quotationId are required." });
        var model = await _service.LoadAsync(quoteId, quotationId, productId, ct);
        if (model == null) return NotFound(new { message = "No quotation record found." });
        return Ok(model);
    }

    // Add To Compare page: the quotation as asked (clauses, add-ons, premium ...). Read only: does not mark the slip generated.
    [HttpGet("CompareData")]
    public async Task<IActionResult> CompareData(long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { message = "quoteId and quotationId are required." });
        if (ct.IsCancellationRequested)
            return StatusCode(499);
        try
        {
            var model = await _service.LoadForCompareAsync(quoteId, quotationId, productId, CancellationToken.None);
            if (model == null) return NotFound(new { message = "No quotation record found." });
            return Ok(model);
        }
        catch (OperationCanceledException)
        {
            return StatusCode(499);
        }
    }

    // Add To Compare page: every insurance company the EAR RFQ was sent to and what it answered
    // (same JSON as /api/peei/rfq-comparison: { success, data: [ ... ] }).
    [HttpGet("RfqComparison")]
    public async Task<IActionResult> RfqComparison(long quoteId, long quotationId, CancellationToken ct = default)
    {
        if (quotationId <= 0)
            return BadRequest(new { success = false, message = "A valid quotationId is required." });
        if (ct.IsCancellationRequested)
            return StatusCode(499);
        try
        {
            var data = await _service.GetRfqComparisonAsync(quoteId, quotationId, CancellationToken.None);
            return Ok(new { success = true, data });
        }
        catch (OperationCanceledException)
        {
            return StatusCode(499);
        }
    }

    [HttpGet("RfqComparisonDownload")]
    public async Task<IActionResult> RfqComparisonDownload(
        long quoteId, long quotationId, int productId = 0, CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { success = false, message = "quoteId and quotationId are required." });

        var slip = await _service.LoadForCompareAsync(quoteId, quotationId, productId, ct);
        if (slip == null) return NotFound(new { success = false, message = "No quotation record found." });
        var companies = (await _service.GetRfqComparisonAsync(quoteId, quotationId, ct))
            .Where(company => company.ResponseId > 0)
            .ToList();

        using var stream = new MemoryStream(_exports.BuildExcel(slip));
        using var workbook = new ExcelPackage(stream);
        var worksheet = workbook.Workbook.Worksheets["RFQ"];
        if (worksheet?.Dimension == null)
            return StatusCode(500, new { success = false, message = "Original EAR RFQ worksheet was not generated." });

        var titleColor = Color.FromArgb(23, 54, 93);       // #17365D (IAR title banner)
        var sectionColor = Color.FromArgb(31, 78, 121);    // #1F4E79 (IAR dark navy header)
        var headerColor = Color.FromArgb(201, 216, 240);   // #C9D8F0 (IAR light steel blue)
        var stripeColor = Color.FromArgb(247, 249, 252);   // #F7F9FC (IAR zebra stripe)
        var agreedColor = Color.FromArgb(226, 240, 217);   // #E2F0D9 (IAR Agreed)
        var notAgreedColor = Color.FromArgb(252, 228, 214);// #FCE4D6 (IAR Not Agreed)
        var borderColor = Color.FromArgb(191, 191, 191);

        void ApplyBorder(ExcelRange range)
        {
            range.Style.Border.Top.Style = ExcelBorderStyle.Thin;
            range.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
            range.Style.Border.Left.Style = ExcelBorderStyle.Thin;
            range.Style.Border.Right.Style = ExcelBorderStyle.Thin;
            range.Style.Border.Top.Color.SetColor(borderColor);
            range.Style.Border.Bottom.Color.SetColor(borderColor);
            range.Style.Border.Left.Color.SetColor(borderColor);
            range.Style.Border.Right.Color.SetColor(borderColor);
        }
        void StyleTitle(ExcelRange range)
        {
            range.Style.Font.Bold = true;
            range.Style.Font.Size = 12;
            range.Style.Font.Color.SetColor(Color.White);
            range.Style.Fill.PatternType = ExcelFillStyle.Solid;
            range.Style.Fill.BackgroundColor.SetColor(titleColor);
            range.Style.WrapText = true;
            range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
            ApplyBorder(range);
        }
        void StyleSectionHeader(ExcelRange range)
        {
            range.Style.Font.Bold = true;
            range.Style.Font.Color.SetColor(Color.White);
            range.Style.Fill.PatternType = ExcelFillStyle.Solid;
            range.Style.Fill.BackgroundColor.SetColor(sectionColor);
            range.Style.WrapText = true;
            range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
            ApplyBorder(range);
        }
        void StyleHeader(ExcelRange range)
        {
            range.Style.Font.Bold = true;
            range.Style.Font.Color.SetColor(Color.Black);
            range.Style.Fill.PatternType = ExcelFillStyle.Solid;
            range.Style.Fill.BackgroundColor.SetColor(headerColor);
            range.Style.WrapText = true;
            range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
            ApplyBorder(range);
        }
        void StyleBody(ExcelRange range, Color? bgColor = null)
        {
            range.Style.WrapText = true;
            range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
            if (bgColor.HasValue)
            {
                range.Style.Fill.PatternType = ExcelFillStyle.Solid;
                range.Style.Fill.BackgroundColor.SetColor(bgColor.Value);
            }
            ApplyBorder(range);
        }
        void StyleAgreedCell(ExcelRange cell, string agreedText)
        {
            StyleBody(cell);
            cell.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            cell.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
            if (string.Equals(agreedText, "Agreed", StringComparison.OrdinalIgnoreCase))
            {
                cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                cell.Style.Fill.BackgroundColor.SetColor(agreedColor);
                cell.Style.Font.Bold = true;
            }
            else if (string.Equals(agreedText, "Not Agreed", StringComparison.OrdinalIgnoreCase))
            {
                cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                cell.Style.Fill.BackgroundColor.SetColor(notAgreedColor);
                cell.Style.Font.Bold = true;
            }
        }
        string NormalizeText(string? value) => string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : Regex.Replace(value.Trim().ToLowerInvariant(), @"[\s\-_./(),:;]+", string.Empty);

        worksheet.Cells.Style.Font.Name = "Arial";
        worksheet.Cells.Style.Font.Size = 10;
        var totalSheetCols = Math.Max(3, 3 + (companies.Count * 2));
        worksheet.Cells[1, 1, 1, 3].Merge = true;
        StyleTitle(worksheet.Cells[1, 1, 1, totalSheetCols]);
        worksheet.Cells[1, 1].Style.Font.Size = 13;
        worksheet.Row(1).Height = 34;

        worksheet.Cells[2, 1].Value = "S.No.";
        worksheet.Cells[2, 2].Value = "Particulars";
        worksheet.Cells[2, 3].Value = "Description";
        StyleSectionHeader(worksheet.Cells[2, 1, 2, totalSheetCols]);
        worksheet.Row(2).Height = 24;
        worksheet.Column(1).Width = 8;
        worksheet.Column(2).Width = 46;
        worksheet.Column(3).Width = 64;

        var originalLastRow = worksheet.Dimension.End.Row;

        // Apply IAR zebra striping and dark navy section headers on base RFQ rows (rows 3..originalLastRow)
        for (var r = 3; r <= originalLastRow; r++)
        {
            var sNo = worksheet.Cells[r, 1].Text.Trim();
            var label = NormalizeText(worksheet.Cells[r, 2].Text);
            var isSectionHeader =
                (sNo == "15" && label.Contains("addon")) ||
                (sNo == "16" && label.Contains("clause")) ||
                (sNo == "17" && label.Contains("special")) ||
                (sNo == "19" && label.Contains("deductible"));

            if (isSectionHeader)
            {
                StyleSectionHeader(worksheet.Cells[r, 1, r, totalSheetCols]);
                worksheet.Cells[r, 2].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
                worksheet.Row(r).Height = 24;
            }
            else if (r % 2 == 0)
            {
                StyleBody(worksheet.Cells[r, 1, r, 3], stripeColor);
                if (totalSheetCols > 3) ApplyBorder(worksheet.Cells[r, 4, r, totalSheetCols]);
            }
            else
            {
                StyleBody(worksheet.Cells[r, 1, r, 3], Color.White);
                if (totalSheetCols > 3) ApplyBorder(worksheet.Cells[r, 4, r, totalSheetCols]);
            }

            if (!isSectionHeader)
            {
                var colBLines = Math.Max(1, (int)Math.Ceiling(worksheet.Cells[r, 2].Text.Length / 38.0) + worksheet.Cells[r, 2].Text.Count(ch => ch == '\n'));
                var colCLines = Math.Max(1, (int)Math.Ceiling(worksheet.Cells[r, 3].Text.Length / 54.0) + worksheet.Cells[r, 3].Text.Count(ch => ch == '\n'));
                var maxLines = Math.Max(colBLines, colCLines);
                worksheet.Row(r).Height = Math.Max(24, (maxLines * 15) + 10);
            }
        }

        var insurerStartColumn = 4;
        var unmatchedDetails = new List<(int CompanyIndex, string Section, string ItemKey, string Description, string Agreed, string Remark)>();
        for (var index = 0; index < companies.Count; index++)
        {
            var company = companies[index];
            var agreedColumn = insurerStartColumn + (index * 2);
            var companyName = string.IsNullOrWhiteSpace(company.CompanyName)
                ? $"Insurance Company {company.CompanyId}"
                : company.CompanyName;

            worksheet.Cells[15, agreedColumn, 15, agreedColumn + 1].Merge = true;
            worksheet.Cells[15, agreedColumn].Value = companyName;
            worksheet.Cells[16, agreedColumn].Value = "Agreed / Not Agreed";
            worksheet.Cells[16, agreedColumn + 1].Value = "Remark";
            StyleHeader(worksheet.Cells[15, agreedColumn, 15, agreedColumn + 1]);
            StyleSectionHeader(worksheet.Cells[16, agreedColumn, 16, agreedColumn + 1]);
            worksheet.Column(agreedColumn).Width = 22;
            worksheet.Column(agreedColumn + 1).Width = 30;

            foreach (var item in company.Details)
            {
                var description = NormalizeText(item.ItemDescription);
                var itemKey = NormalizeText(item.ItemKey);
                var matchedRow = 0;
                for (var row = 18; row <= originalLastRow; row++)
                {
                    var particulars = NormalizeText(worksheet.Cells[row, 2].Text);
                    var value = NormalizeText(worksheet.Cells[row, 3].Text);
                    if ((description.Length > 0 && (particulars == description || value == description)) ||
                        (itemKey.Length > 0 && (particulars == itemKey || value == itemKey)))
                    {
                        matchedRow = row;
                        break;
                    }
                }
                var agreedText = item.Agreed.HasValue
                    ? item.Agreed.Value ? "Agreed" : "Not Agreed"
                    : "Pending";
                if (matchedRow == 0)
                {
                    unmatchedDetails.Add((index, item.SectionCode ?? string.Empty, item.ItemKey ?? string.Empty,
                        item.ItemDescription ?? string.Empty, agreedText, item.Remark ?? string.Empty));
                    continue;
                }

                worksheet.Cells[matchedRow, agreedColumn].Value = agreedText;
                worksheet.Cells[matchedRow, agreedColumn + 1].Value = item.Remark ?? string.Empty;
                StyleAgreedCell(worksheet.Cells[matchedRow, agreedColumn], agreedText);
                StyleBody(worksheet.Cells[matchedRow, agreedColumn + 1], matchedRow % 2 == 0 ? stripeColor : Color.White);
            }
        }

        var lastInsurerColumn = insurerStartColumn + (companies.Count * 2) - 1;
        var comparisonLastRow = originalLastRow;
        if (unmatchedDetails.Count > 0)
        {
            var nextSectionNumber = 0;
            for (var existingRow = 18; existingRow <= originalLastRow; existingRow++)
            {
                if (int.TryParse(worksheet.Cells[existingRow, 1].Text, out var sectionNumber))
                    nextSectionNumber = Math.Max(nextSectionNumber, sectionNumber);
            }

            var row = originalLastRow + 1;
            worksheet.Cells[row, 1].Value = (nextSectionNumber + 1).ToString();
            worksheet.Cells[row, 2, row, 3].Merge = true;
            worksheet.Cells[row, 2].Value = "Additional Response Details";
            StyleSectionHeader(worksheet.Cells[row, 1, row, Math.Max(3, lastInsurerColumn)]);
            worksheet.Cells[row, 2].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
            row++;

            foreach (var group in unmatchedDetails.GroupBy(detail =>
                         $"{NormalizeText(detail.Section)}|{NormalizeText(detail.ItemKey)}|{NormalizeText(detail.Description)}"))
            {
                var first = group.First();
                var rowBg = row % 2 == 0 ? stripeColor : Color.White;
                worksheet.Cells[row, 2].Value = string.IsNullOrWhiteSpace(first.Description) ? first.ItemKey : first.Description;
                StyleBody(worksheet.Cells[row, 1, row, Math.Max(3, lastInsurerColumn)], rowBg);
                foreach (var detail in group)
                {
                    var agreedColumn = insurerStartColumn + (detail.CompanyIndex * 2);
                    worksheet.Cells[row, agreedColumn].Value = detail.Agreed;
                    worksheet.Cells[row, agreedColumn + 1].Value = detail.Remark;
                    StyleAgreedCell(worksheet.Cells[row, agreedColumn], detail.Agreed);
                    StyleBody(worksheet.Cells[row, agreedColumn + 1], rowBg);
                }
                row++;
            }
            comparisonLastRow = row - 1;
        }

        if (companies.Count > 0)
        {
            worksheet.Row(15).Height = 30;
            worksheet.Row(16).Height = 30;
            worksheet.Cells[15, insurerStartColumn, comparisonLastRow, lastInsurerColumn].Style.WrapText = true;
        }

        // Tab 1: RFQ-EAR (matching IAR's RFQ-IAR tab)
        worksheet.Name = "RFQ-EAR";

        // Tab 2: EAR Annexure 1 (matching IAR's IAR Annexure 1 tab) - includes Premium Summary & Applied Rates
        ExcelWorksheet annexSheet;
        if (workbook.Workbook.Worksheets.Count > 1)
        {
            annexSheet = workbook.Workbook.Worksheets[1];
            annexSheet.Name = "EAR Annexure 1";
            var aLastRow = annexSheet.Dimension?.End.Row ?? 0;
            var aLastCol = Math.Max(2, annexSheet.Dimension?.End.Column ?? 2);
            if (aLastRow >= 1)
            {
                StyleTitle(annexSheet.Cells[1, 1, 1, aLastCol]);
                annexSheet.Row(1).Height = 24;
                if (aLastRow >= 2)
                {
                    StyleSectionHeader(annexSheet.Cells[2, 1, 2, aLastCol]);
                    annexSheet.Row(2).Height = 22;
                }
                if (aLastRow >= 3)
                {
                    StyleSectionHeader(annexSheet.Cells[3, 1, 3, aLastCol]);
                    annexSheet.Row(3).Height = 22;
                }
                for (var r = 4; r <= aLastRow; r++)
                    StyleBody(annexSheet.Cells[r, 1, r, aLastCol], r % 2 == 0 ? stripeColor : Color.White);
            }
        }
        else
        {
            annexSheet = workbook.Workbook.Worksheets.Add("EAR Annexure 1");
        }

        // Write QUOTATION PREMIUM SUMMARY into EAR Annexure 1
        var annexRow = (annexSheet.Dimension?.End.Row ?? 0) + 2;
        annexSheet.Cells[annexRow, 1, annexRow, 2].Merge = true;
        annexSheet.Cells[annexRow, 1].Value = "QUOTATION PREMIUM SUMMARY";
        StyleSectionHeader(annexSheet.Cells[annexRow, 1, annexRow, 2]);
        annexRow++;
        annexSheet.Cells[annexRow, 1].Value = "Particulars";
        annexSheet.Cells[annexRow, 2].Value = "Amount";
        StyleHeader(annexSheet.Cells[annexRow, 1, annexRow, 2]);
        annexRow++;

        var premiumRows = new[]
        {
            new[] { "Total Sum Insured", slip.TotalSI.ToString("N2") },
            new[] { "Basic Premium", slip.TotalBasicPremium.ToString("N2") },
            new[] { "STFI", slip.TotalSTFI.ToString("N2") },
            new[] { "Earthquake", slip.TotalEQ.ToString("N2") },
            new[] { "Terrorism", slip.TotalTerrorism.ToString("N2") },
            new[] { "Premium Before GST", slip.TotalPremiumBeforeGST.ToString("N2") },
            new[] { "GST", slip.TotalGST.ToString("N2") },
            new[] { "Premium Payable", slip.TotalFinalPremium.ToString("N2") }
        };
        foreach (var premiumRow in premiumRows)
        {
            annexSheet.Cells[annexRow, 1].Value = premiumRow[0];
            annexSheet.Cells[annexRow, 2].Value = premiumRow[1];
            StyleBody(annexSheet.Cells[annexRow, 1, annexRow, 2], annexRow % 2 == 0 ? stripeColor : Color.White);
            annexRow++;
        }

        // Write APPLIED RATES & PREMIUM SUMMARY (per-insurer submitted fields) into EAR Annexure 1
        if (companies.Count > 0)
        {
            var extraCols = companies.Count + 1;
            var extraRow = annexRow + 2;

            var earFieldLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["OCCUPANCY"] = "Selected Occupancy",
                ["OCCUPANCYNAME"] = "Selected Occupancy",
                ["EAR_OCCUPANCY_NAME_1"] = "Selected Occupancy",
                ["TOTALSI"] = "Total Sum Insured",
                ["TOTALSUMINSURED"] = "Total Sum Insured",
                ["EAR_RATE_FMONTH"] = "Rate for 1st Month + 1 month testing",
                ["EAR_RATE_TENMONTH"] = "Rate for subsequent 10 months",
                ["EAR_RATE_24MONTH"] = "Rate for period exceeding 12 months",
                ["EAR_BASIC_RATE"] = "Basic EAR Rate",
                ["EAR_DISCOUNT"] = "Discount (%)",
                ["EAR_RATE_AFTER_DISCOUNT"] = "Rate After Discount",
                ["EAR_BASIC_PREMIUM"] = "Basic EAR Premium",
                ["EAR_STFI_RATE"] = "STFI Rate / Per Mille",
                ["EAR_STFI_PREMIUM"] = "STFI Premium",
                ["EAR_EQ_RATE"] = "Earthquake Rate / Per Mille",
                ["EAR_EQ_PREMIUM"] = "Earthquake Premium",
                ["EAR_NATCAT_DISCOUNT"] = "Discount on NATCAT (%)",
                ["EAR_AFTER_NATCAT"] = "Premium After NATCAT Discount",
                ["EAR_TERRORISM_PREMIUM"] = "Terrorism Premium",
                ["EAR_LONG_TERM_DISCOUNT"] = "Long Term Discount (%)",
                ["DISCOUNT"] = "Discount (%)",
                ["DISCOUNTPERCENT"] = "Discount (%)",
                ["NET_PREMIUM"] = "Net Premium",
                ["NETPREMIUM"] = "Net Premium",
                ["PREMIUMBEFOREGST"] = "Premium Before GST",
                ["GST_AMOUNT"] = "GST Amount",
                ["GST"] = "GST",
                ["PREMIUM_INCL_GST"] = "Premium Including GST",
                ["PREMIUM_PAYABLE"] = "Premium Payable",
                ["PREMIUMPAYABLE"] = "Premium Payable",
                ["BAGIC_CAPACITY"] = "Capacity (%)"
            };

            var fieldKeys = companies
                .SelectMany(c => c.Fields?.Keys ?? Enumerable.Empty<string>())
                .Where(k => !string.IsNullOrWhiteSpace(k) &&
                            !k.StartsWith("EAR_OCCUPANCY_ID", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (fieldKeys.Count > 0)
            {
                annexSheet.Cells[extraRow, 1, extraRow, extraCols].Merge = true;
                annexSheet.Cells[extraRow, 1].Value = "APPLIED RATES & PREMIUM SUMMARY";
                StyleSectionHeader(annexSheet.Cells[extraRow, 1, extraRow, extraCols]);
                extraRow++;

                annexSheet.Cells[extraRow, 1].Value = "Particulars";
                StyleHeader(annexSheet.Cells[extraRow, 1]);
                for (var i = 0; i < companies.Count; i++)
                {
                    var name = string.IsNullOrWhiteSpace(companies[i].CompanyName)
                        ? $"Insurance Company {companies[i].CompanyId}"
                        : companies[i].CompanyName;
                    annexSheet.Cells[extraRow, i + 2].Value = name;
                    StyleHeader(annexSheet.Cells[extraRow, i + 2]);
                    annexSheet.Column(i + 2).Width = Math.Max(annexSheet.Column(i + 2).Width, 24);
                }
                extraRow++;

                foreach (var key in fieldKeys)
                {
                    var label = earFieldLabels.TryGetValue(key, out var mapped) ? mapped : key;
                    var normalizedKey = Regex.Replace(key, "[^A-Za-z0-9]", "").ToUpperInvariant();
                    var occupancyMatch = Regex.Match(normalizedKey, @"^EAROCCUPANCYNAME(\d+)$");
                    if (occupancyMatch.Success && int.TryParse(occupancyMatch.Groups[1].Value, out var occupancyNumber))
                    {
                        var occupancyIndex = occupancyNumber - 1;
                        var occupancy = occupancyIndex >= 0 && occupancyIndex < slip.Locations.Count
                            ? slip.Locations[occupancyIndex].Occupancy.Trim()
                            : "";
                        if (string.IsNullOrWhiteSpace(occupancy))
                            occupancy = slip.Locations.Select(location => location.Occupancy.Trim())
                                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? "";
                        label = string.IsNullOrWhiteSpace(occupancy) ? "Selected Occupancy" : $"Occupancy({occupancy})";
                    }
                    var rowBg = extraRow % 2 == 0 ? stripeColor : Color.White;
                    annexSheet.Cells[extraRow, 1].Value = label;
                    for (var i = 0; i < companies.Count; i++)
                    {
                        var val = companies[i].Fields != null && companies[i].Fields.TryGetValue(key, out var fVal) ? fVal : "";
                        annexSheet.Cells[extraRow, i + 2].Value = val;
                    }
                    StyleBody(annexSheet.Cells[extraRow, 1, extraRow, extraCols], rowBg);
                    extraRow++;
                }
            }
        }

        annexSheet.Column(1).Width = Math.Max(annexSheet.Column(1).Width, 38);
        annexSheet.Column(2).Width = Math.Max(annexSheet.Column(2).Width, 24);
        annexSheet.View.ShowGridLines = false;
        annexSheet.View.FreezePanes(3, 1);

        // Keep the comparison workbook limited to the RFQ and annexure tabs.
        while (workbook.Workbook.Worksheets.Count > 2)
        {
            workbook.Workbook.Worksheets.Delete(2);
        }

        worksheet.Column(1).Width = 8;
        worksheet.Column(2).Width = 46;
        worksheet.Column(3).Width = 64;
        worksheet.View.ShowGridLines = false;

        return File(workbook.GetAsByteArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"EAR_Comparison_{quoteId}_{quotationId}.xlsx");
    }

    [HttpGet("email-recipients")]
    public async Task<IActionResult> SearchEmailRecipients(
        [FromQuery] string searchTerm, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(searchTerm) || searchTerm.Trim().Length < 2)
            return Ok(Array.Empty<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>());

        return Ok(await _service.SearchEmailRecipientsAsync(searchTerm, ct));
    }

    [HttpGet("ExportExcel")]
    public async Task<IActionResult> ExportExcel(
        long quoteId,
        long quotationId,
        int productId = 0,
        CancellationToken ct = default)
    {
        var model = await _service.LoadAsync(quoteId, quotationId, productId, ct);
        if (model == null) return NotFound("No quotation record found.");
        return File(_exports.BuildExcel(model), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"EAR_RFQ_{quoteId}.xlsx");
    }

    [HttpGet("ExportWord")]
    public async Task<IActionResult> ExportWord(
        long quoteId,
        long quotationId,
        int productId = 0,
        CancellationToken ct = default)
    {
        var model = await _service.LoadAsync(quoteId, quotationId, productId, ct);
        if (model == null) return NotFound("No quotation record found.");
        return File(_exports.BuildWord(model), "application/msword", $"EAR_RFQ_{quoteId}_{quotationId}.doc");
    }

    [HttpGet("ExportPdf")]
    public async Task<IActionResult> ExportPdf(
        long quoteId,
        long quotationId,
        int productId = 0,
        CancellationToken ct = default)
    {
        var model = await _service.LoadAsync(quoteId, quotationId, productId, ct);
        if (model == null) return NotFound("No quotation record found.");
        return File(_exports.BuildPdf(model), "application/pdf", $"EAR_GenerateSlip_{quoteId}_{quotationId}.pdf");
    }

    [HttpPost("SendMail")]
    public async Task<IActionResult> SendMail(
        [FromBody] EngineeringAboveGenerateSlipMailRequest request,
        CancellationToken ct = default)
    {
        var model = await _service.LoadAsync(request.QuoteId, request.QuotationId, request.ProductId, ct);
        if (model == null) return NotFound("No quotation record found.");

        request.To = request.To?.Trim() ?? "";
        request.Cc = request.Cc?.Trim() ?? "";
        request.Subject = request.Subject?.Trim() ?? "";
        request.Body = request.Body ?? "";

        if (string.IsNullOrWhiteSpace(request.To))
        {
            model.MailTo = request.To;
            model.MailCC = request.Cc;
            model.MailSubject = request.Subject;
            model.MailBody = request.Body;
            model.MailError = "Recipient email is required.";
            return BadRequest(new { success = false, message = model.MailError });
        }

        if (!ValidAddresses(request.To) || (!string.IsNullOrWhiteSpace(request.Cc) && !ValidAddresses(request.Cc)))
        {
            model.MailTo = request.To;
            model.MailCC = request.Cc;
            model.MailSubject = request.Subject;
            model.MailBody = request.Body;
            model.MailError = "Please enter valid recipient/CC email address(es).";
            return BadRequest(new { success = false, message = model.MailError });
        }

        try
        {
            byte[]? excel = string.Equals(request.KeepExcel, "1", StringComparison.Ordinal)
                ? _exports.BuildExcel(model)
                : null;
            byte[]? pdf = string.Equals(request.KeepPdf, "1", StringComparison.Ordinal)
                ? _exports.BuildPdf(model)
                : null;

            await _service.SendMailAsync(request, model, excel, pdf, ct);
            return Ok(new { success = true, message = "Quotation email sent." });
        }
        catch (Exception ex)
        {
            model.MailTo = request.To ?? "";
            model.MailCC = request.Cc ?? "";
            model.MailSubject = request.Subject ?? model.MailSubject;
            model.MailBody = request.Body ?? model.MailBody;
            model.MailError = "Failed to send mail: " + ex.Message;
            return BadRequest(new { success = false, message = model.MailError });
        }
    }
    private static bool ValidAddresses(string value)
    {
        foreach (var address in value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()))
        {
            if (!MailAddress.TryCreate(address, out _))
                return false;
        }
        return true;
    }

}
