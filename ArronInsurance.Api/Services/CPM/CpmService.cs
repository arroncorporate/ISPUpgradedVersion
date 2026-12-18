using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.Repositories;
using ClosedXML.Excel;

namespace ArronInsurance.Api.Services;

public interface ICpmService
{
    // lookups
    Task<IReadOnlyList<CpmRiskDescriptionDto>> GetRiskDescriptionsAsync();
    Task<IReadOnlyList<CpmAddonDto>> GetAddonsAsync();
    Task<IReadOnlyList<CpmClauseDto>> GetClausesAsync();
    Task<IReadOnlyList<CpmExcessDto>> GetExcessAsync();
    Task<IReadOnlyList<CpmInsuranceCompanyDto>> GetInsuranceCompaniesAsync();
    Task<IReadOnlyList<CpmStateDto>> GetStatesAsync();          // ← NEW
    Task<IReadOnlyList<CpmDistrictDto>> GetDistrictsAsync(int stateId); // ← NEW
    Task<CpmZoneRateDto> GetZoneRatesAsync(int stateId, int districtId, DateTime inceptionDate);

    // Excel template / upload
    byte[] BuildRateTemplate(IReadOnlyList<CpmRiskDescriptionDto> risks);
    Task<CpmUploadResultDto> ParseRiskUploadAsync(Stream excelStream);

    // CRUD
    Task<IReadOnlyList<CpmQuoteHeaderDto>> GetQuotesAsync(int locationId);
    Task<CpmQuotationDetailDto?> GetQuotationAsync(long quotationId);
    Task<CpmSaveResult> SaveQuotationAsync(SaveCpmQuotationRequest req, int locationId, long loginId);
    Task<CpmSaveResult> UpdateQuotationAsync(SaveCpmQuotationRequest req, long loginId);

    // Slip actions
    Task MarkSlipGeneratedAsync(long quotationId);
    Task MarkPlacementGeneratedAsync(long quotationId);
}

public sealed class CpmService : ICpmService
{
    private readonly ICpmRepository _repo;
    public CpmService(ICpmRepository repo) => _repo = repo;

    // ── lookups ──────────────────────────────────────────────────────────

    public Task<IReadOnlyList<CpmRiskDescriptionDto>> GetRiskDescriptionsAsync() => _repo.GetRiskDescriptionsAsync();
    public Task<IReadOnlyList<CpmAddonDto>> GetAddonsAsync() => _repo.GetAddonsAsync();
    public Task<IReadOnlyList<CpmClauseDto>> GetClausesAsync() => _repo.GetClausesAsync();
    public Task<IReadOnlyList<CpmExcessDto>> GetExcessAsync() => _repo.GetExcessAsync();
    public Task<IReadOnlyList<CpmInsuranceCompanyDto>> GetInsuranceCompaniesAsync() => _repo.GetInsuranceCompaniesAsync();
    public Task<IReadOnlyList<CpmStateDto>> GetStatesAsync() => _repo.GetStatesAsync();
    public Task<IReadOnlyList<CpmDistrictDto>> GetDistrictsAsync(int stateId) => _repo.GetDistrictsAsync(stateId);

    public async Task<CpmZoneRateDto> GetZoneRatesAsync(int stateId, int districtId, DateTime inceptionDate)
    {
        string zone = await _repo.GetZoneAsync(stateId, districtId);
        decimal eqRate = await _repo.GetEarthquakeRateAsync(zone, inceptionDate);
        decimal stfiRate = await _repo.GetStfiRateAsync(inceptionDate);
        decimal gstRate = await _repo.GetServiceTaxRateAsync(inceptionDate);
        return new CpmZoneRateDto(zone, eqRate, stfiRate, gstRate);
    }

    // ── Excel template ────────────────────────────────────────────────────

    /// <summary>
    /// Builds the Excel rate template the user fills in and re-uploads.
    ///
    /// Sheet layout (mirrors the old ASPX risk-description grid):
    ///   Col A  Sr No          (auto-numbered, locked)
    ///   Col B  Risk Description  (from CPM_Rate_master, locked)
    ///   Col C  Risk Code         (from CPM_Rate_master, locked)
    ///   Col D  Risk Group        (from CPM_Rate_master, locked)
    ///   Col E  Machine Description  (USER fills this in)
    ///   Col F  Sum Insured         (USER fills this in)
    ///   Col G  Rate               (from CPM_Rate_master, locked — matches old getBasicRate())
    ///   Col H  Premium            (formula = F * G / 100, locked — recalculated on upload)
    ///
    /// Columns A-D and G-H are styled grey to signal they are locked/auto.
    /// Column E-F are white/editable.
    /// </summary>
    public byte[] BuildRateTemplate(IReadOnlyList<CpmRiskDescriptionDto> risks)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("CPM Risks");

        // ── Styles ────────────────────────────────────────────────────────────
        var headerFill = XLColor.FromHtml("#0739b8");
        var lockedFill = XLColor.FromHtml("#f3f4f6");
        var editFill = XLColor.White;
        var headerFont = XLColor.White;
        var borderColor = XLColor.FromHtml("#cbd5e1");

        // ── Header row ────────────────────────────────────────────────────────
        // Columns A–D: locked master data
        // Columns E–H: user fills (Machine Description, Location, Year, Quantity)
        // Column I: Sum Insured (user fills)
        // Column J: Rate (locked)
        // Column K: Premium (formula, locked)
        string[] headers =
        [
            "Sr No", "Risk Description", "Risk Code", "Risk Group",
            "Machine Description", "Location", "Year", "Quantity",
            "Sum Insured", "Rate (%)", "Premium"
        ];

        for (int col = 1; col <= headers.Length; col++)
        {
            var cell = ws.Cell(1, col);
            cell.Value = headers[col - 1];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = headerFont;
            cell.Style.Fill.BackgroundColor = headerFill;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = borderColor;
        }

        // Freeze header row
        ws.SheetView.FreezeRows(1);

        // ── Data rows ─────────────────────────────────────────────────────────
        for (int i = 0; i < risks.Count; i++)
        {
            int row = i + 2;
            var r = risks[i];

            // A: Sr No (locked)
            ws.Cell(row, 1).Value = i + 1;
            StyleLocked(ws.Cell(row, 1), lockedFill, borderColor);

            // B: Risk Description (locked)
            ws.Cell(row, 2).Value = r.Description;
            StyleLocked(ws.Cell(row, 2), lockedFill, borderColor);

            // C: Risk Code (locked)
            ws.Cell(row, 3).Value = r.RiskCode;
            StyleLocked(ws.Cell(row, 3), lockedFill, borderColor);

            // D: Risk Group (locked)
            ws.Cell(row, 4).Value = r.RiskGroup;
            StyleLocked(ws.Cell(row, 4), lockedFill, borderColor);

            // E: Machine Description (USER edits — white)
            ws.Cell(row, 5).Value = "";
            StyleEditable(ws.Cell(row, 5), editFill, borderColor);

            // F: Location (USER edits — white, VARCHAR)
            ws.Cell(row, 6).Value = "";
            StyleEditable(ws.Cell(row, 6), editFill, borderColor);

            // G: Year (USER edits — white, INT)
            ws.Cell(row, 7).Value = 0;
            ws.Cell(row, 7).Style.NumberFormat.Format = "0";
            StyleEditable(ws.Cell(row, 7), editFill, borderColor);

            // H: Quantity (USER edits — white, INT)
            ws.Cell(row, 8).Value = 0;
            ws.Cell(row, 8).Style.NumberFormat.Format = "0";
            StyleEditable(ws.Cell(row, 8), editFill, borderColor);

            // I: Sum Insured (USER edits — white, number format)
            ws.Cell(row, 9).Value = 0;
            ws.Cell(row, 9).Style.NumberFormat.Format = "#,##0.00";
            StyleEditable(ws.Cell(row, 9), editFill, borderColor);

            // J: Rate (locked — from master, same value used by old getBasicRate())
            ws.Cell(row, 10).Value = r.Rate;
            ws.Cell(row, 10).Style.NumberFormat.Format = "0.0000";
            StyleLocked(ws.Cell(row, 10), lockedFill, borderColor);

            // K: Premium = SumInsured * Rate / 100 (formula, recalculated on upload too)
            ws.Cell(row, 11).FormulaA1 = $"=IF(I{row}=0,0,I{row}*J{row}/100)";
            ws.Cell(row, 11).Style.NumberFormat.Format = "#,##0.00";
            StyleLocked(ws.Cell(row, 11), lockedFill, borderColor);
        }

        // ── Column widths ─────────────────────────────────────────────────────
        ws.Column(1).Width = 7;    // Sr No
        ws.Column(2).Width = 45;   // Risk Description
        ws.Column(3).Width = 14;   // Risk Code
        ws.Column(4).Width = 18;   // Risk Group
        ws.Column(5).Width = 35;   // Machine Description  ← user fills
        ws.Column(6).Width = 25;   // Location             ← user fills
        ws.Column(7).Width = 10;   // Year                 ← user fills
        ws.Column(8).Width = 12;   // Quantity             ← user fills
        ws.Column(9).Width = 16;   // Sum Insured          ← user fills
        ws.Column(10).Width = 12;  // Rate
        ws.Column(11).Width = 16;  // Premium

        // ── Instructions sheet ────────────────────────────────────────────────
        var info = wb.Worksheets.Add("Instructions");
        info.Cell("A1").Value = "CPM Rate Template — Instructions";
        info.Cell("A1").Style.Font.Bold = true;
        info.Cell("A1").Style.Font.FontSize = 14;
        info.Cell("A3").Value = "1. Grey cells are pre-filled and locked — do NOT edit them.";
        info.Cell("A4").Value = "2. Fill in 'Machine Description' (column E) for each applicable row.";
        info.Cell("A5").Value = "3. Fill in 'Location' (column F) — site/location of the equipment.";
        info.Cell("A6").Value = "4. Fill in 'Year' (column G) — year of manufacture (integer).";
        info.Cell("A7").Value = "5. Fill in 'Quantity' (column H) — number of units (integer).";
        info.Cell("A8").Value = "6. Fill in 'Sum Insured' (column I) — numerals only, no commas.";
        info.Cell("A9").Value = "7. The Premium (column K) is calculated automatically.";
        info.Cell("A10").Value = "8. Leave Sum Insured = 0 for rows you do not want to include.";
        info.Cell("A11").Value = "9. Save the file as .xlsx and upload it back using the 'Upload Risks' button.";
        info.Column("A").Width = 80;

        // ── Save to byte array ────────────────────────────────────────────────
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ── Style helpers ─────────────────────────────────────────────────────────

    private static void StyleLocked(IXLCell cell, XLColor fill, XLColor border)
    {
        cell.Style.Fill.BackgroundColor = fill;
        cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        cell.Style.Border.OutsideBorderColor = border;
        cell.Style.Font.FontColor = XLColor.FromHtml("#374151");
    }

    private static void StyleEditable(IXLCell cell, XLColor fill, XLColor border)
    {
        cell.Style.Fill.BackgroundColor = fill;
        cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        cell.Style.Border.OutsideBorderColor = border;
        cell.Style.Font.FontColor = XLColor.Black;
    }


    // ── Excel upload ──────────────────────────────────────────────────────

    /// <summary>
    /// Parses an uploaded Excel file (user has filled Sum Insured & Machine Description).
    /// Returns only rows where Sum Insured > 0.
    /// Premium is recalculated server-side: Premium = SumInsured * Rate / 100.
    /// </summary>
    public Task<CpmUploadResultDto> ParseRiskUploadAsync(Stream excelStream)
    {
        using var wb = new XLWorkbook(excelStream);
        var ws = wb.Worksheets.First();

        var rows = new List<CpmRiskRowDto>();
        int srNo = 1;

        foreach (var row in ws.RowsUsed().Skip(1)) // skip header
        {
            // Column layout (1-based):
            // A=1 Sr No | B=2 Risk Description | C=3 Risk Code | D=4 Risk Group
            // E=5 Machine Description | F=6 Location | G=7 Year | H=8 Quantity
            // I=9 Sum Insured | J=10 Rate | K=11 Premium (formula — recalc server-side)
            var sumInsuredCell = row.Cell(9);
            if (!decimal.TryParse(sumInsuredCell.GetValue<string>(), out decimal sumInsured) || sumInsured <= 0)
                continue;

            if (!decimal.TryParse(row.Cell(10).GetValue<string>(), out decimal rate))
                continue;

            var premium = Math.Round(sumInsured * rate / 100, 0);

            int.TryParse(row.Cell(7).GetValue<string>(), out int year);
            int.TryParse(row.Cell(8).GetValue<string>(), out int quantity);

            rows.Add(new CpmRiskRowDto
            {
                SrNo = srNo++,
                RiskDescription = row.Cell(2).GetValue<string>().Trim(),
                RiskCode = row.Cell(3).GetValue<string>().Trim(),
                RiskGroup = row.Cell(4).GetValue<string>().Trim(),
                MachineDescription = row.Cell(5).GetValue<string>().Trim(),
                Location = row.Cell(6).GetValue<string>().Trim(),
                Year = year,
                Quantity = quantity,
                SumInsured = sumInsured,
                Rate = rate,
                Premium = premium
            });
        }

        var result = new CpmUploadResultDto
        {
            Rows = rows,
            Subtotal = rows.Sum(r => r.Premium)
        };

        return Task.FromResult(result);
    }

    // ── CRUD ──────────────────────────────────────────────────────────────

    public Task<IReadOnlyList<CpmQuoteHeaderDto>> GetQuotesAsync(int locationId) =>
        _repo.GetQuotesAsync(locationId);

    public Task<CpmQuotationDetailDto?> GetQuotationAsync(long quotationId) =>
        _repo.GetQuotationAsync(quotationId);

    public async Task<CpmSaveResult> SaveQuotationAsync(SaveCpmQuotationRequest req, int locationId, long loginId)
    {
        try
        {
            long quoteId;
            string quoteNumber = "";

            if (req.QuoteId > 0)
            {
                quoteId = req.QuoteId;
                await _repo.UpdateQuoteHeaderAsync(quoteId, req, loginId);
            }
            else
            {
                // ── Issue 4: Generate QuoteNumber before insert ───────────
                // Format: Year + Entity Name + Company Code + "CPM" + 4 random digits (as CAR)
                quoteNumber = await _repo.GenerateUniqueQuoteNumberAsync(req.EntityName, req.EntityCode);
                req.QuoteNumber = quoteNumber;   // embed in request so InsertQuoteHeader can pass it to SP

                quoteId = await _repo.InsertQuoteHeaderAsync(req, locationId, loginId);

                // If the SP doesn't accept @QuoteNumber yet, fall back to a direct UPDATE
                if (!string.IsNullOrEmpty(quoteNumber))
                    await _repo.UpdateQuoteHeaderQuoteNumberAsync(quoteId, quoteNumber);
            }

            long quotationId = await _repo.InsertQuotationAsync(quoteId, req, locationId, status: true);

            // ── FK GUARD ─────────────────────────────────────────────────────
            // InsertQuotationAsync calls sp_InsertAll_CPM_Quotation_master via
            // ExecuteScalarAsync<long>.  If the SP does not end with
            // SELECT SCOPE_IDENTITY() it returns 0, and InsertRiskRowsAsync(0,…)
            // immediately fires the FK constraint on CPM_Quotation_RiskRows.
            //
            // Fix: throw here before touching any child table so the error
            // message is clear and no partial data is written.
            if (quotationId <= 0)
                throw new InvalidOperationException(
                    "sp_InsertAll_CPM_Quotation_master did not return the new " +
                    "CPM_QuotationId. Add 'SELECT SCOPE_IDENTITY();' as the last " +
                    "statement in that stored procedure.");

            await SaveAddonsAndRisksAsync(quotationId, req);

            // ── Issue 2: Save claim experience records ────────────────────
            await SaveClaimRecordsAsync(quotationId, quoteId, req);

            return new CpmSaveResult(true, "Quotation saved successfully.", quoteId, quotationId, quoteNumber);
        }
        catch (Exception ex)
        {
            return new CpmSaveResult(false, ex.Message, 0, 0);
        }
    }

    public async Task<CpmSaveResult> UpdateQuotationAsync(SaveCpmQuotationRequest req, long loginId)
    {
        try
        {
            if (req.QuotationId <= 0 || req.QuoteId <= 0)
                return new CpmSaveResult(false, "Valid QuoteId and QuotationId required.", 0, 0);

            await _repo.UpdateQuoteHeaderAsync(req.QuoteId, req, loginId);
            await _repo.UpdateQuotationAsync(req.QuotationId, req.QuoteId, req, generateSlipStatus: false);
            await SaveAddonsAndRisksAsync(req.QuotationId, req);

            // ── Issue 2: Save claim experience records ────────────────────
            await SaveClaimRecordsAsync(req.QuotationId, req.QuoteId, req);

            return new CpmSaveResult(true, "Quotation updated successfully.", req.QuoteId, req.QuotationId);
        }
        catch (Exception ex)
        {
            return new CpmSaveResult(false, ex.Message, 0, 0);
        }
    }

    // ── Slip actions ──────────────────────────────────────────────────────

    public Task MarkSlipGeneratedAsync(long quotationId)
        => _repo.MarkSlipGeneratedAsync(quotationId);

    public Task MarkPlacementGeneratedAsync(long quotationId)
        => _repo.MarkPlacementGeneratedAsync(quotationId);

    private async Task SaveAddonsAndRisksAsync(long quotationId, SaveCpmQuotationRequest req)
    {
        // addons
        await _repo.DeleteQuotationAddonsAsync(quotationId);
        foreach (var addon in req.Addons)
            await _repo.InsertQuotationAddonAsync(quotationId, addon);

        // risk rows (new normalised table)
        await _repo.DeleteRiskRowsAsync(quotationId);
        await _repo.InsertRiskRowsAsync(quotationId, req.RiskRows);
    }

    // ── Issue 2: Save claim records ───────────────────────────────────────
    private async Task SaveClaimRecordsAsync(long quotationId, long quoteId, SaveCpmQuotationRequest req)
    {
        // Delete existing rows for this quotation and re-insert
        await _repo.DeleteClaimRecordsAsync(quotationId);

        foreach (var rec in req.ClaimRecords ?? [])
        {
            foreach (var row in rec.Rows ?? [])
            {
                // Skip empty rows (all zeros and no remarks)
                if (row.PremBefGst == 0 && row.ClaimsPaid == 0 && row.Outstanding == 0
                    && string.IsNullOrWhiteSpace(row.Remarks))
                    continue;

                await _repo.InsertClaimRowAsync(quotationId, quoteId,
                    rec.CompanyName, rec.LineOfBusiness, row);
            }
        }
    }
}