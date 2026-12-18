using ArronInsurance.Api.DTOs.MBD;
using ArronInsurance.Api.Repositories.MBD;
using ClosedXML.Excel;
using ExcelDataReader;

namespace ArronInsurance.Api.Services.MBD;

/// <summary>
/// MBD business logic. Premium formulas are ported 1:1 from the old MBD.aspx.cs:
///   • description row : Premium = Round(Value × Rate / 100, 0)                 (addNewCategory)
///   • add-on rate     : Percentage, or Percentage × PrecentageValue, Round 3    (getAddonRates)
///   • add-on premium  : Round(Amount × Rate / 100, 0)                           (calculateAddonPremium)
///   • totals          : calculateNetPremium() — see CalculatePremium below.
/// Math.Round on decimal uses banker's rounding, exactly like the old page.
/// </summary>
public sealed class MbdService : IMbdService
{
    public const string PolicyTypeName = "Machinery Breakdown";
    public const string AnnexureUrlPrefix = "/Uploads/MBD/ExpiryPolicy/";

    public const string DescriptionUrlPrefix = "/Uploads/MBD/Description/";
    /// <summary>Static first option of the Risk Description list (not in the master table); rate 0 is valid.</summary>
    private const string AttachedListDescription = "As per attached list";

    private readonly IMbdRepository _repo;
    public MbdService(IMbdRepository repo) => _repo = repo;

    // ── Lookups ──────────────────────────────────────────────────────────

    public Task<IReadOnlyList<MbdDescriptionDto>> GetDescriptionsAsync() => _repo.GetDescriptionsAsync();

    public async Task<IReadOnlyList<MbdAddonDto>> GetAddonsAsync()
    {
        var addons = await _repo.GetAddonsAsync();
        foreach (var a in addons) a.Rate = AddonRate(a);
        return addons;
    }

    public async Task<MbdServiceTaxDto> GetServiceTaxAsync(DateTime inceptionDate)
        => new(await _repo.GetServiceTaxRateAsync(inceptionDate));

    /// <summary>Old getAddonRates() + lblRate = Math.Round(rates, 3).</summary>
    private static decimal AddonRate(MbdAddonDto a)
    {
        decimal rate = 0;
        if (a.MBD_Percentage > 0)
        {
            rate = a.MBD_Percentage;
            if (a.MBD_PrecentageValue > 0)
                rate = a.MBD_Percentage * a.MBD_PrecentageValue;
        }
        return Math.Round(rate, 3);
    }

    // ── Excel template ────────────────────────────────────────────────────

    // Column layout (shared by template + upload):
    private const int ColSrNo = 1, ColDesc = 2, ColDetails = 3, ColValue = 4, ColRiskCode = 5, ColRate = 6, ColPremium = 7;

    /// <summary>
    /// Same approach as CPM's BuildRateTemplate: one row per master description,
    /// grey = auto-filled/locked, white = user input, Premium is a live formula.
    /// </summary>
    public async Task<byte[]> BuildDescriptionTemplateAsync()
    {
        var descriptions = await _repo.GetDescriptionsAsync();

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("MBD Description");

        var headerFill = XLColor.FromHtml("#0739b8");
        var lockedFill = XLColor.FromHtml("#f3f4f6");
        var borderColor = XLColor.FromHtml("#cbd5e1");

        string[] headers = ["Sr. No.", "Description", "Details", "Value / Sum Insured", "Risk Code", "Rate (%)", "Premium"];
        for (int col = 1; col <= headers.Length; col++)
        {
            var cell = ws.Cell(1, col);
            cell.Value = headers[col - 1];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = headerFill;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = borderColor;
        }
        ws.SheetView.FreezeRows(1);

        for (int i = 0; i < descriptions.Count; i++)
        {
            int row = i + 2;
            var d = descriptions[i];

            ws.Cell(row, ColSrNo).Value = i + 1;
            Style(ws.Cell(row, ColSrNo), lockedFill, borderColor, locked: true);

            ws.Cell(row, ColDesc).Value = d.Description;
            Style(ws.Cell(row, ColDesc), lockedFill, borderColor, locked: true);

            ws.Cell(row, ColDetails).Value = "";
            Style(ws.Cell(row, ColDetails), XLColor.White, borderColor, locked: false);

            ws.Cell(row, ColValue).Value = 0;
            ws.Cell(row, ColValue).Style.NumberFormat.Format = "#,##0";
            Style(ws.Cell(row, ColValue), XLColor.White, borderColor, locked: false);

            ws.Cell(row, ColRiskCode).Value = d.RiskCode;
            Style(ws.Cell(row, ColRiskCode), lockedFill, borderColor, locked: true);

            ws.Cell(row, ColRate).Value = d.Rate;
            ws.Cell(row, ColRate).Style.NumberFormat.Format = "0.000";
            Style(ws.Cell(row, ColRate), lockedFill, borderColor, locked: true);

            // Old ASPX: Math.Round(Value * Rate / 100, 0)
            ws.Cell(row, ColPremium).FormulaA1 = $"=IF(D{row}=0,0,ROUND(D{row}*F{row}/100,0))";
            ws.Cell(row, ColPremium).Style.NumberFormat.Format = "#,##0";
            Style(ws.Cell(row, ColPremium), lockedFill, borderColor, locked: true);
        }

        ws.Column(ColSrNo).Width = 8;
        ws.Column(ColDesc).Width = 45;
        ws.Column(ColDetails).Width = 40;
        ws.Column(ColValue).Width = 20;
        ws.Column(ColRiskCode).Width = 12;
        ws.Column(ColRate).Width = 10;
        ws.Column(ColPremium).Width = 16;

        var info = wb.Worksheets.Add("Instructions");
        info.Cell("A1").Value = "MBD Description Template — Instructions";
        info.Cell("A1").Style.Font.Bold = true;
        info.Cell("A1").Style.Font.FontSize = 14;
        info.Cell("A3").Value = "1. Grey cells are pre-filled from the master — do NOT edit them.";
        info.Cell("A4").Value = "2. Fill in 'Details' (column C) — machine / equipment details.";
        info.Cell("A5").Value = "3. Fill in 'Value / Sum Insured' (column D) — whole numbers only, no commas.";
        info.Cell("A6").Value = "4. Premium (column G) = Value × Rate / 100, rounded — calculated automatically.";
        info.Cell("A7").Value = "5. Leave Value = 0 for descriptions you do not want to include.";
        info.Cell("A8").Value = "6. To insure a description more than once, copy its row and change Details / Value.";
        info.Cell("A9").Value = "7. Save as .xlsx and upload it back using 'Upload & Calculate'.";
        info.Column("A").Width = 90;

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void Style(IXLCell cell, XLColor fill, XLColor border, bool locked)
    {
        cell.Style.Fill.BackgroundColor = fill;
        cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        cell.Style.Border.OutsideBorderColor = border;
        cell.Style.Font.FontColor = locked ? XLColor.FromHtml("#374151") : XLColor.Black;
    }

    // ── Excel upload ──────────────────────────────────────────────────────

    /// <summary>
    /// Reads Description / Details / Sum Insured / Rate from the first sheet of an .xlsx or .xls
    /// file, locating the columns by their headings. Rows with Sum Insured &gt; 0 are returned.
    /// A blank rate is filled from MBD_Desc_Master when the description matches; Premium is
    /// always recomputed here.
    /// </summary>
    public async Task<MbdUploadResultDto> ParseDescriptionUploadAsync(Stream excelStream)
    {
        var master = await DescriptionsByNameAsync();

        using var reader = ExcelReaderFactory.CreateReader(excelStream);
        int colDesc = -1, colDetails = -1, colValue = -1, colRate = -1, rowNo = 0;
        var rows = new List<MbdRiskRowDto>();

        while (reader.Read())
        {
            rowNo++;
            if (colDesc < 0)   // still looking for the heading row
            {
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    var head = new string((reader.GetValue(i)?.ToString() ?? "").Where(char.IsLetter).ToArray()).ToLowerInvariant();
                    if (head == "description") colDesc = i;
                    else if (head == "details") colDetails = i;
                    else if (head.Contains("suminsured") || head == "value") colValue = i;
                    else if (head.StartsWith("rate")) colRate = i;
                }
                if (colDesc < 0 || colValue < 0)
                {
                    colDesc = colDetails = colValue = colRate = -1;
                    if (rowNo >= 20) break;
                }
                continue;
            }

            var description = CellText(reader, colDesc);
            if (description.Length == 0 || description.Equals("total", StringComparison.OrdinalIgnoreCase)
                || description.Equals("subtotal", StringComparison.OrdinalIgnoreCase)) continue;
            if (!TryReadDecimal(reader, colValue, out var value) || value <= 0) continue;

            master.TryGetValue(description, out var desc);
            if (!TryReadDecimal(reader, colRate, out var rate)) rate = desc?.Rate ?? 0;
            rate = Math.Round(rate, 3);

            // Old ASPX: Value = long.Parse(txtValue) → whole rupees.
            value = Math.Round(value, 0);
            rows.Add(new MbdRiskRowDto
            {
                SrNo = rows.Count + 1,
                DescriptionId = desc?.Id ?? 0,
                Description = description,
                Details = CellText(reader, colDetails),
                SumInsured = value,
                RiskCode = desc?.RiskCode ?? "",
                Rate = rate,
                Premium = RowPremium(value, rate),
            });
        }

        return new MbdUploadResultDto
        {
            Rows = rows,
            TotalSumInsured = rows.Sum(r => r.SumInsured),
            Subtotal = rows.Sum(r => r.Premium),
        };
    }

    private async Task<Dictionary<string, MbdDescriptionDto>> DescriptionsByNameAsync()
        => (await _repo.GetDescriptionsAsync())
            .GroupBy(d => d.Description.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    private static string CellText(IExcelDataReader reader, int col)
        => col < 0 || col >= reader.FieldCount ? "" : reader.GetValue(col)?.ToString()?.Trim() ?? "";

    private static bool TryReadDecimal(IExcelDataReader reader, int col, out decimal value)
    {
        value = 0;
        if (col < 0 || col >= reader.FieldCount) return false;
        if (reader.GetValue(col) is double number)
        {
            // A percent-formatted cell stores 0.55% as 0.0055.
            if (reader.GetNumberFormatString(col)?.Contains('%') == true) number *= 100;
            value = (decimal)number;
            return true;
        }
        return decimal.TryParse(CellText(reader, col).Replace(",", "").Replace("%", ""),
            System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    // ── Premium (old calculateNetPremium) ─────────────────────────────────

    private static decimal RowPremium(decimal value, decimal rate) => Math.Round(value * rate / 100, 0);

    public MbdPremiumSummaryDto CalculatePremium(IReadOnlyList<MbdRiskRowDto> rows,
                                                 IReadOnlyList<MbdAddonSaveDto> addons,
                                                 decimal discountPercent,
                                                 decimal serviceTaxRate)
    {
        decimal addonPremium = addons.Sum(a => a.Premium);
        decimal descPremium = rows.Sum(r => r.Premium);

        decimal total = Math.Round(addonPremium + descPremium, 0);
        decimal discountAmount = total * discountPercent / 100;
        decimal netPremium = total - discountAmount;               // unrounded discount, as in the old page
        decimal serviceTax = netPremium * serviceTaxRate / 100;
        decimal payable = netPremium + serviceTax;

        return new MbdPremiumSummaryDto
        {
            TotalSumInsured = rows.Sum(r => r.SumInsured),
            DescriptionPremium = descPremium,
            AddonPremium = Math.Round(addonPremium, 0),
            TotalPremium = total,
            DiscountPercent = discountPercent,
            DiscountAmount = Math.Round(discountAmount, 0),
            NetPremium = Math.Round(netPremium, 0),
            ServiceTaxRate = serviceTaxRate,
            ServiceTax = Math.Round(serviceTax, 0),
            PayablePremium = Math.Round(payable, 0),
        };
    }

    /// <summary>
    /// Recomputes every premium (description rows use the entered Sum Insured and Rate; add-on
    /// rates come from the master). Returns an error message, or null when the request is valid.
    /// </summary>
    private async Task<string?> NormaliseAsync(SaveMbdQuotationRequest req)
    {
        if (req.DiscountPercent < 0 || req.DiscountPercent > 100)
            return "Discount must be between 0 and 100.";

        var master = await DescriptionsByNameAsync();
        int sr = 1;
        foreach (var r in req.RiskRows)
        {
            r.Description = (r.Description ?? "").Trim();
            if (r.Description.Length == 0)
                return "Description is required for every row.";
            if (r.SumInsured <= 0)
                return $"Sum Insured must be greater than 0 for '{r.Description}'.";
            r.Rate = Math.Round(r.Rate, 3);
            bool attachedList = r.Description.Equals(AttachedListDescription, StringComparison.OrdinalIgnoreCase);
            if (r.Rate < 0 || r.Rate > 100 || (r.Rate == 0 && !attachedList))
                return $"Rate must be greater than 0 and not more than 100 for '{r.Description}'.";

            master.TryGetValue(r.Description, out var d);
            r.SrNo = sr++;
            r.DescriptionId = d?.Id ?? 0;
            r.RiskCode = d?.RiskCode ?? "";
            r.SumInsured = Math.Round(r.SumInsured, 0);
            r.Premium = RowPremium(r.SumInsured, r.Rate);
            r.Details ??= "";
        }
        var addonMaster = (await GetAddonsAsync()).ToDictionary(a => a.MBD_AddonID);
        foreach (var a in req.Addons)
        {
            if (!addonMaster.TryGetValue(a.AddonId, out var m))
                return $"Add-on {a.AddonId} is not active.";
            if (a.Amount <= 0)
                return $"Please enter Sum Insured for add-on '{m.MBD_AddonName}'.";
            a.Rate = m.Rate;
            a.Premium = Math.Round(a.Amount * a.Rate / 100, 0);
        }

        // Policy Type is fixed for this product (field replaced by the MBD full form on the page).
        req.PolicyType = PolicyTypeName;

        if (!string.IsNullOrWhiteSpace(req.DescriptionFilePath)
            && (!req.DescriptionFilePath.StartsWith(DescriptionUrlPrefix, StringComparison.OrdinalIgnoreCase)
                || req.DescriptionFilePath.Contains("..") || req.DescriptionFilePath.Length > 500))
            return "Invalid Excel file reference. Please choose the file again.";

        // Only accept expiry-policy paths produced by POST /api/mbd/annexure.
        if (!string.IsNullOrWhiteSpace(req.AnnexurePath)
            && (!req.AnnexurePath.StartsWith(AnnexureUrlPrefix, StringComparison.OrdinalIgnoreCase)
                || req.AnnexurePath.Contains("..")))
            return "Invalid expiry policy file reference. Please upload the file again.";

        foreach (var rec in req.ClaimRecords ?? [])
        {
            if (string.IsNullOrWhiteSpace(rec.CompanyName) && (rec.Rows ?? []).Any(r => r.PremBefGst != 0 || r.ClaimsPaid != 0))
                return "Please select the Company Name for every claim record.";
            foreach (var r in rec.Rows ?? [])
            {
                if (r.PremBefGst < 0 || r.ClaimsPaid < 0 || r.Outstanding < 0)
                    return "Claim amounts cannot be negative.";
                r.Incurred = r.ClaimsPaid + r.Outstanding;
            }
        }

        // GST % always comes from the master for the inception date (old GetServiceTax()).
        var inception = DateTime.TryParse(req.InceptionDate, out var inc) ? inc : DateTime.Today;
        req.ServiceTaxRate = await _repo.GetServiceTaxRateAsync(inception);
        return null;
    }

    // ── CRUD ─────────────────────────────────────────────────────────────

    public Task<IReadOnlyList<MbdQuoteHeaderDto>> GetQuotesAsync(int locationId) => _repo.GetQuotesAsync(locationId);

    public Task<MbdQuotationDetailDto?> GetQuotationAsync(long quotationId) => _repo.GetQuotationAsync(quotationId);

    public async Task<MbdSaveResult> SaveQuotationAsync(SaveMbdQuotationRequest req, int locationId, long loginId)
    {
        try
        {
            var error = await NormaliseAsync(req);
            if (error is not null) return new MbdSaveResult(false, error, 0, 0);

            var totals = CalculatePremium(req.RiskRows, req.Addons, req.DiscountPercent, req.ServiceTaxRate);

            long quoteId;
            string quoteNumber = "";
            if (req.QuoteId > 0)
            {
                quoteId = req.QuoteId;
                await _repo.UpdateQuoteHeaderAsync(quoteId, req, loginId);
            }
            else
            {
                quoteNumber = await _repo.GenerateUniqueQuoteNumberAsync(req.EntityName, req.EntityCode);
                req.QuoteNumber = quoteNumber;
                quoteId = await _repo.InsertQuoteHeaderAsync(req, locationId, loginId);
                if (quoteId <= 0)
                    throw new InvalidOperationException("sp_insert_MBD_QuotationHeader_Master did not return the new quote id.");
            }

            long quotationId = await _repo.InsertQuotationAsync(quoteId, req, totals, locationId);
            if (quotationId <= 0)
                throw new InvalidOperationException("sp_insert_MBD_Quotation_master did not return the new quotation id.");

            var warning = await SaveDescriptionFileAsync(quotationId, req.DescriptionFilePath);
            await _repo.ReplaceRiskRowsAsync(quoteId, quotationId, req.RiskRows);
            await _repo.ReplaceAddonsAsync(quoteId, quotationId, req.Addons);
            await _repo.ReplaceClaimRecordsAsync(quoteId, quotationId, req.ClaimRecords ?? []);

            return new MbdSaveResult(true, "Quotation saved successfully.", quoteId, quotationId, quoteNumber, warning);
        }
        catch (Exception ex)
        {
            return new MbdSaveResult(false, ex.Message, 0, 0);
        }
    }

    public async Task<MbdSaveResult> UpdateQuotationAsync(SaveMbdQuotationRequest req, long loginId)
    {
        try
        {
            if (req.QuotationId <= 0 || req.QuoteId <= 0)
                return new MbdSaveResult(false, "Valid QuoteId and QuotationId required.", 0, 0);

            var error = await NormaliseAsync(req);
            if (error is not null) return new MbdSaveResult(false, error, 0, 0);

            var totals = CalculatePremium(req.RiskRows, req.Addons, req.DiscountPercent, req.ServiceTaxRate);

            await _repo.UpdateQuoteHeaderAsync(req.QuoteId, req, loginId);
            await _repo.UpdateQuotationAsync(req.QuotationId, req.QuoteId, req, totals);
            var warning = await SaveDescriptionFileAsync(req.QuotationId, req.DescriptionFilePath);
            await _repo.ReplaceRiskRowsAsync(req.QuoteId, req.QuotationId, req.RiskRows);
            await _repo.ReplaceAddonsAsync(req.QuoteId, req.QuotationId, req.Addons);
            await _repo.ReplaceClaimRecordsAsync(req.QuoteId, req.QuotationId, req.ClaimRecords ?? []);

            return new MbdSaveResult(true, "Quotation updated successfully.", req.QuoteId, req.QuotationId, Warning: warning);
        }
        catch (Exception ex)
        {
            return new MbdSaveResult(false, ex.Message, 0, 0);
        }
    }

    private async Task<string?> SaveDescriptionFileAsync(long quotationId, string? path)
        => await _repo.SaveDescriptionFileAsync(quotationId, path) || string.IsNullOrWhiteSpace(path)
            ? null
            : "The Excel file was not linked to the quotation: run Database/MBD/MBD_DescriptionFile.sql.";

    public Task MarkSlipGeneratedAsync(long quotationId) => _repo.MarkSlipGeneratedAsync(quotationId);
}
