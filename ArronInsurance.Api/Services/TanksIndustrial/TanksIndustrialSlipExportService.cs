using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using IAR.MVC10.Models.TanksIndustrial;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using DrawingColor = System.Drawing.Color;
using iTextSharp.text;
using PdfFont = iTextSharp.text.Font;
using iTextSharp.text.pdf;

namespace IAR.MVC10.Services.TanksIndustrial;

/// <summary>Excel, Word and PDF quotation-slip exports for Tanks Industrial / Tankfarm.</summary>
public static class TanksIndustrialSlipExportService
{
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
    private static readonly DrawingColor Blue = DrawingColor.FromArgb(6, 56, 189);
    private static readonly DrawingColor HeaderBlue = DrawingColor.FromArgb(201, 216, 240);
    private static readonly DrawingColor PaleBlue = DrawingColor.FromArgb(237, 243, 252);

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
    private static string Money(decimal value) => value.ToString("#,##,##0.00", India);

    // tanks_Clauses stores selected clause IDs. Resolve those IDs to the master clause names.
    private static List<string> ClauseNames(TanksIndustrialQuotationViewModel model)
    {
        var lookup = (model.StandardClauses ?? new List<TanksIndustrialLookupItem>())
            .Where(x => !string.IsNullOrWhiteSpace(x.Value) && !string.IsNullOrWhiteSpace(x.Text))
            .GroupBy(x => x.Value.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Text.Trim(), StringComparer.OrdinalIgnoreCase);

        var result = new List<string>();
        var tokens = (model.ClausesCsv ?? string.Empty).Split(
            new[] { ',', ';', '|'}, StringSplitOptions.RemoveEmptyEntries);
        foreach (var raw in tokens)
        {
            var token = raw.Trim();
            if (token.Length == 0) continue;
            var name = lookup.TryGetValue(token, out var description) ? description : token;
            if (!result.Contains(name, StringComparer.OrdinalIgnoreCase)) result.Add(name);
        }
        return result;
    }

    private sealed record ClaimLine(string Year, decimal Premium, decimal Incurred, decimal Ratio, bool IsTotal = false);
    private sealed record ClaimGroup(string Company, List<ClaimLine> Rows);

    private static decimal Incurred(TanksIndustrialClaimViewModel claim) =>
        claim.IncurredClaims != 0 ? claim.IncurredClaims : claim.ClaimPaid + claim.ClaimOutstanding;

    private static List<ClaimGroup> ClaimGroups(TanksIndustrialQuotationViewModel model)
    {
        return (model.Claims ?? new List<TanksIndustrialClaimViewModel>())
            .GroupBy(x => string.IsNullOrWhiteSpace(x.CompanyName) ? "Unspecified Company" : x.CompanyName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(company =>
            {
                var rows = company
                    .GroupBy(x => string.IsNullOrWhiteSpace(x.Year) ? "Not specified" : x.Year.Trim(), StringComparer.OrdinalIgnoreCase)
                    .Select(year =>
                    {
                        var premium = year.Sum(x => x.PremiumBeforeGst);
                        var incurred = year.Sum(Incurred);
                        var ratio = premium > 0 ? incurred / premium * 100m : year.Sum(x => x.ClaimsRatio);
                        return new ClaimLine(year.Key, premium, incurred, ratio);
                    })
                    .OrderBy(x => x.Year, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var totalPremium = rows.Sum(x => x.Premium);
                var totalIncurred = rows.Sum(x => x.Incurred);
                rows.Add(new ClaimLine("TOTAL", totalPremium, totalIncurred,
                    totalPremium > 0 ? totalIncurred / totalPremium * 100m : 0m, true));
                return new ClaimGroup(company.Key, rows);
            }).ToList();
    }

    private static List<ClaimLine> ConsolidatedClaims(TanksIndustrialQuotationViewModel model)
    {
        var rows = (model.Claims ?? new List<TanksIndustrialClaimViewModel>())
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Year) ? "Not specified" : x.Year.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(year =>
            {
                var premium = year.Sum(x => x.PremiumBeforeGst);
                var incurred = year.Sum(Incurred);
                return new ClaimLine(year.Key, premium, incurred, premium > 0 ? incurred / premium * 100m : 0m);
            })
            .OrderBy(x => x.Year, StringComparer.OrdinalIgnoreCase).ToList();
        var totalPremium = rows.Sum(x => x.Premium);
        var totalIncurred = rows.Sum(x => x.Incurred);
        if (rows.Count > 0)
            rows.Add(new ClaimLine("TOTAL", totalPremium, totalIncurred,
                totalPremium > 0 ? totalIncurred / totalPremium * 100m : 0m, true));
        return rows;
    }

    // The location table column tanks_Insured_Name is mapped to InsuredName on the location model.
    private static string LocationName(TanksIndustrialLocationViewModel location)
    {
        if (!string.IsNullOrWhiteSpace(location.InsuredName)) return location.InsuredName.Trim();
        if (!string.IsNullOrWhiteSpace(location.ListedEntity)) return location.ListedEntity.Trim();
        return location.CompanyCode ?? string.Empty;
    }

    private static decimal LocationOtherContents(TanksIndustrialLocationViewModel location) =>
        location.PlantAndMachineryAmount + location.StockAndProcessAmount +
        location.FurnitureAmount + location.OtherContentsAmount;

    private static string WordHtml(TanksIndustrialQuotationViewModel model)
    {
        var html = new StringBuilder();
        html.Append(@"<html xmlns:o='urn:schemas-microsoft-com:office:office' xmlns:w='urn:schemas-microsoft-com:office:word' xmlns='http://www.w3.org/TR/REC-html40'><head><meta charset='utf-8'/><style>
@page { size: A4; margin: 16mm 14mm; }
body{font-family:Arial,Helvetica,sans-serif;color:#10184f;font-size:11px}
h2{color:#0638bd;font-size:16px;margin:18px 0 7px;border-bottom:2px solid #0638bd;padding-bottom:4px}
h3{font-size:12px;margin:12px 0 4px;color:#10184f}
table{width:100%;border-collapse:collapse;font-size:10px;margin:6px 0 14px}
th{background:#0638bd;color:#fff;border:1px solid #111;padding:6px;text-align:center}
td{border:1px solid #111;padding:6px;vertical-align:top}
.num{text-align:right}.total{font-weight:bold;background:#edf3fc}.label{font-weight:bold;width:30%}
</style></head><body>");

        html.Append("<h2>1. RFQ - TANKFARM / GAS HOLDERS</h2><table>");
        var fields = new (string Label, string Value)[]
        {
            ("Quote Number", model.UniqueNumber),
            ("Name of Insured", model.InsuredName),
            ("Correspondence Address", model.InsuredAddress),
            ("Occupancy", model.Occupancy),
            ("Previous Policy No.", model.PreviousPolicyNumber),
            ("Previous Policy Date", model.PreviousPolicyDate),
            ("Policy Period", model.InceptionDate + " to " + model.ExpiryDate),
            ("Subject Matter Insured", model.SubjectMatterInsured),
            ("Coverage", model.Coverage),
            ("Sum Insured (Bifurcation in Annexure 1)", model.TotalSumInsured.ToString("N0", India))
        };
        var serial = 1;
        foreach (var field in fields)
        {
            if (string.IsNullOrWhiteSpace(field.Value) && field.Label != "Quote Number" && field.Label != "Name of Insured") continue;
            var isSumInsured = field.Label == "Sum Insured (Bifurcation in Annexure 1)";
            html.Append("<tr><td style='width:5%;text-align:center'>").Append(serial++).Append("</td><td class='label'>")
                .Append(E(field.Label)).Append("</td><td>").Append(E(isSumInsured ? "Values in INR" : string.IsNullOrWhiteSpace(field.Value) ? "—" : field.Value)).Append("</td></tr>");
            if (isSumInsured)
                html.Append("<tr><td></td><td></td><td class='num'>").Append(E(field.Value)).Append("</td></tr>");
        }
        html.Append("</table>");

        html.Append("<h2>2. ANNEXURE A</h2><table><tr><th>Sr.</th><th>Location / Company Name</th><th>Building Amount (₹)</th><th>Other Contents (₹)</th><th>Total Sum Insured (₹)</th><th>Premium Payable (₹)</th></tr>");
        decimal buildingTotal = 0, contentsTotal = 0, sumTotal = 0, premiumTotal = 0;
        var index = 1;
        foreach (var location in model.Locations ?? new List<TanksIndustrialLocationViewModel>())
        {
            var contents = LocationOtherContents(location);
            buildingTotal += location.BuildingAmount; contentsTotal += contents;
            sumTotal += location.TotalSumInsured; premiumTotal += location.PayablePremium;
            html.Append("<tr><td>").Append(index++).Append("</td><td>").Append(E(LocationName(location)))
                .Append("</td><td class='num'>").Append(Money(location.BuildingAmount))
                .Append("</td><td class='num'>").Append(Money(contents))
                .Append("</td><td class='num'>").Append(Money(location.TotalSumInsured))
                .Append("</td><td class='num'>").Append(Money(location.PayablePremium)).Append("</td></tr>");
        }
        html.Append("<tr class='total'><td colspan='2'>TOTAL</td><td class='num'>").Append(Money(buildingTotal))
            .Append("</td><td class='num'>").Append(Money(contentsTotal)).Append("</td><td class='num'>")
            .Append(Money(sumTotal)).Append("</td><td class='num'>").Append(Money(premiumTotal)).Append("</td></tr></table>");

        html.Append("<h2>3. TANKFARM CLAIM EXPERIENCE</h2>");
        var groups = ClaimGroups(model);
        if (groups.Count == 0) html.Append("<p>No claim experience available.</p>");
        foreach (var group in groups)
        {
            html.Append("<h3>").Append(E(group.Company)).Append("</h3><table><tr><th>Year</th><th>Premium bef. GST (₹)</th><th>Incurred Claims (₹)</th><th>Claims Ratio</th></tr>");
            foreach (var row in group.Rows)
                html.Append("<tr").Append(row.IsTotal ? " class='total'" : "").Append("><td>").Append(E(row.Year))
                    .Append("</td><td class='num'>").Append(Money(row.Premium)).Append("</td><td class='num'>")
                    .Append(Money(row.Incurred)).Append("</td><td class='num'>").Append(row.Ratio.ToString("N2", India)).Append("%</td></tr>");
            html.Append("</table>");
        }
        var consolidated = ConsolidatedClaims(model);
        if (consolidated.Count > 0)
        {
            html.Append("<h3>TOTAL (CONSOLIDATED)</h3><table><tr><th>Year</th><th>Premium bef. GST (₹)</th><th>Incurred Claims (₹)</th><th>Claims Ratio</th></tr>");
            foreach (var row in consolidated)
                html.Append("<tr").Append(row.IsTotal ? " class='total'" : "").Append("><td>").Append(E(row.Year))
                    .Append("</td><td class='num'>").Append(Money(row.Premium)).Append("</td><td class='num'>")
                    .Append(Money(row.Incurred)).Append("</td><td class='num'>").Append(row.Ratio.ToString("N2", India)).Append("%</td></tr>");
            html.Append("</table>");
        }

        html.Append("<h2>4. ADD ON COVERS</h2><table><tr><th>Add On Cover</th><th>Values / Limit</th></tr>");
        var selectedAddons = (model.Addons ?? new List<TanksIndustrialAddonViewModel>()).Where(x => x.Selected).ToList();
        foreach (var addon in selectedAddons)
            html.Append("<tr><td>").Append(E(addon.AddonName)).Append("</td><td>").Append(E(addon.Value)).Append("</td></tr>");
        if (selectedAddons.Count == 0) html.Append("<tr><td colspan='2'>No add-on covers selected.</td></tr>");
        html.Append("</table><h2>5. CLAUSES</h2><ul>");
        var clauses = ClauseNames(model);
        foreach (var clause in clauses) html.Append("<li>").Append(E(clause)).Append("</li>");
        if (clauses.Count == 0) html.Append("<li>No clauses selected.</li>");
        html.Append("</ul>");
        if (!string.IsNullOrWhiteSpace(model.SpecialConditions))
            html.Append("<h2>6. SPECIAL CONDITIONS</h2><p>").Append(E(model.SpecialConditions).Replace("\r\n", "<br/>").Replace("\n", "<br/>" )).Append("</p>");
        html.Append("<h2>7. DEDUCTIBLES</h2><table><tr><th>DEDUCTIBLE</th><th>DEDUCTIBLE VALUE</th></tr>");
        var deductibles = (model.Deductibles ?? new List<TanksIndustrialDeductibleViewModel>())
            .Where(x => !string.IsNullOrWhiteSpace(x.Deductible) || !string.IsNullOrWhiteSpace(x.DeductibleValue)).ToList();
        foreach (var deductible in deductibles)
            html.Append("<tr><td>").Append(E(deductible.Deductible)).Append("</td><td>").Append(E(deductible.DeductibleValue)).Append("</td></tr>");
        if (deductibles.Count == 0) html.Append("<tr><td colspan='2'>No deductibles saved.</td></tr>");
        html.Append("</table>");
        if (!string.IsNullOrWhiteSpace(model.Notes))
            html.Append("<h2>8. NOTES</h2><p>").Append(E(model.Notes).Replace("\r\n", "<br/>").Replace("\n", "<br/>" )).Append("</p>");
        html.Append("</body></html>");
        return html.ToString();
    }

    public static byte[] BuildWord(TanksIndustrialQuotationViewModel model) =>
        Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(WordHtml(model))).ToArray();

    public static byte[] BuildPdf(TanksIndustrialQuotationViewModel model)
    {
        using var stream = new MemoryStream();
        using var document = new Document(PageSize.A4, 30, 30, 30, 35);
        PdfWriter.GetInstance(document, stream);
        document.Open();

        var black = BaseColor.BLACK;
        var blue = new BaseColor(6, 56, 189);
        var pale = new BaseColor(224, 235, 250);
        var normal = FontFactory.GetFont(FontFactory.HELVETICA, 8.5f, PdfFont.NORMAL, black);
        var bold = FontFactory.GetFont(FontFactory.HELVETICA_BOLD, 8.5f, PdfFont.BOLD, black);
        var whiteBold = FontFactory.GetFont(FontFactory.HELVETICA_BOLD, 8.5f, PdfFont.BOLD, BaseColor.WHITE);

        void Heading(string text)
        {
            var paragraph = new Paragraph(text, FontFactory.GetFont(FontFactory.HELVETICA_BOLD, 13f, PdfFont.BOLD, blue))
                { SpacingBefore = 10, SpacingAfter = 5 };
            document.Add(paragraph);
        }
        PdfPTable MakeTable(float[] widths)
        {
            var table = new PdfPTable(widths) { WidthPercentage = 100, SpacingAfter = 10 };
            table.SplitLate = false; table.SplitRows = true;
            return table;
        }
        void Cell(PdfPTable table, string? value, PdfFont font, BaseColor? background = null,
            int alignment = Element.ALIGN_LEFT, int colspan = 1)
        {
            table.AddCell(new PdfPCell(new Phrase(value ?? string.Empty, font))
            {
                Padding = 5, HorizontalAlignment = alignment, VerticalAlignment = Element.ALIGN_MIDDLE,
                Colspan = colspan, BackgroundColor = background ?? BaseColor.WHITE, BorderColor = black
            });
        }
        void Header(PdfPTable table, params string[] values)
        {
            foreach (var value in values) Cell(table, value, whiteBold, blue, Element.ALIGN_CENTER);
        }

        //document.Add(new Paragraph("ARRON INSURANCE BROKERS PVT LTD",
        //    FontFactory.GetFont(FontFactory.HELVETICA_BOLD, 15f, PdfFont.BOLD, blue))
        //    { Alignment = Element.ALIGN_CENTER, SpacingAfter = 3 });
        //document.Add(new Paragraph("TANKFARM / GAS HOLDERS QUOTATION SLIP",
        //    FontFactory.GetFont(FontFactory.HELVETICA_BOLD, 11f, PdfFont.BOLD, black))
        //    { Alignment = Element.ALIGN_CENTER, SpacingAfter = 8 });

        Heading("1. RFQ - TANKFARM / GAS HOLDERS");
        var rfq = MakeTable(new[] { 0.5f, 2.2f, 5.3f });
        var rfqFields = new (string Label, string Value)[]
        {
            ("Quote Number", model.UniqueNumber), ("Name of Insured", model.InsuredName),
            ("Correspondence Address", model.InsuredAddress), ("Occupancy", model.Occupancy),
            ("Previous Policy No.", model.PreviousPolicyNumber), ("Previous Policy Date", model.PreviousPolicyDate),
            ("Policy Period", model.InceptionDate + " to " + model.ExpiryDate),
            ("Subject Matter Insured", model.SubjectMatterInsured), ("Coverage", model.Coverage),
            ("Sum Insured (Bifurcation in Annexure 1)", model.TotalSumInsured.ToString("N0", India))
        };
        var serial = 1;
        foreach (var field in rfqFields)
        {
            if (string.IsNullOrWhiteSpace(field.Value) && field.Label != "Quote Number" && field.Label != "Name of Insured") continue;
            Cell(rfq, (serial++).ToString(), normal, pale, Element.ALIGN_CENTER);
            var isSumInsured = field.Label == "Sum Insured (Bifurcation in Annexure 1)";
            Cell(rfq, field.Label, bold, pale);
            Cell(rfq, isSumInsured ? "Values in INR" : string.IsNullOrWhiteSpace(field.Value) ? "—" : field.Value, normal);
            if (isSumInsured)
            {
                Cell(rfq, "", normal, pale, Element.ALIGN_CENTER);
                Cell(rfq, "", bold, pale);
                Cell(rfq, field.Value, bold, null, Element.ALIGN_RIGHT);
            }
        }
        document.Add(rfq);

        Heading("2. ANNEXURE A");
        var annex = MakeTable(new[] { 0.45f, 2.5f, 1.35f, 1.35f, 1.35f, 1.35f });
        Header(annex, "Sr.", "Location / Company Name", "Building Amount (₹)", "Other Contents (₹)", "Total Sum Insured (₹)", "Premium Payable (₹)");
        decimal buildingTotal = 0, contentsTotal = 0, sumTotal = 0, premiumTotal = 0;
        var locationIndex = 1;
        foreach (var location in model.Locations ?? new List<TanksIndustrialLocationViewModel>())
        {
            var contents = LocationOtherContents(location);
            buildingTotal += location.BuildingAmount; contentsTotal += contents;
            sumTotal += location.TotalSumInsured; premiumTotal += location.PayablePremium;
            Cell(annex, (locationIndex++).ToString(), normal);
            Cell(annex, LocationName(location), normal);
            Cell(annex, Money(location.BuildingAmount), normal, null, Element.ALIGN_RIGHT);
            Cell(annex, Money(contents), normal, null, Element.ALIGN_RIGHT);
            Cell(annex, Money(location.TotalSumInsured), normal, null, Element.ALIGN_RIGHT);
            Cell(annex, Money(location.PayablePremium), normal, null, Element.ALIGN_RIGHT);
        }
        Cell(annex, "TOTAL", bold, pale, Element.ALIGN_LEFT, 2);
        Cell(annex, Money(buildingTotal), bold, pale, Element.ALIGN_RIGHT);
        Cell(annex, Money(contentsTotal), bold, pale, Element.ALIGN_RIGHT);
        Cell(annex, Money(sumTotal), bold, pale, Element.ALIGN_RIGHT);
        Cell(annex, Money(premiumTotal), bold, pale, Element.ALIGN_RIGHT);
        document.Add(annex);

        Heading("3. TANKFARM CLAIM EXPERIENCE");
        var claimGroups = ClaimGroups(model);
        foreach (var group in claimGroups)
        {
            document.Add(new Paragraph(group.Company, bold) { SpacingBefore = 4, SpacingAfter = 3 });
            var claims = MakeTable(new[] { 1.5f, 2.3f, 2.3f, 1.4f });
            Header(claims, "Year", "Premium bef. GST (₹)", "Incurred Claims (₹)", "Claims Ratio");
            foreach (var row in group.Rows)
            {
                var font = row.IsTotal ? bold : normal; var bg = row.IsTotal ? pale : null;
                Cell(claims, row.Year, font, bg);
                Cell(claims, Money(row.Premium), font, bg, Element.ALIGN_RIGHT);
                Cell(claims, Money(row.Incurred), font, bg, Element.ALIGN_RIGHT);
                Cell(claims, row.Ratio.ToString("N2", India) + "%", font, bg, Element.ALIGN_RIGHT);
            }
            document.Add(claims);
        }
        if (claimGroups.Count == 0) document.Add(new Paragraph("No claim experience available.", normal));
        var consolidated = ConsolidatedClaims(model);
        if (consolidated.Count > 0)
        {
            document.Add(new Paragraph("TOTAL (CONSOLIDATED)", bold) { SpacingBefore = 4, SpacingAfter = 3 });
            var claims = MakeTable(new[] { 1.5f, 2.3f, 2.3f, 1.4f });
            Header(claims, "Year", "Premium bef. GST (₹)", "Incurred Claims (₹)", "Claims Ratio");
            foreach (var row in consolidated)
            {
                var font = row.IsTotal ? bold : normal; var bg = row.IsTotal ? pale : null;
                Cell(claims, row.Year, font, bg);
                Cell(claims, Money(row.Premium), font, bg, Element.ALIGN_RIGHT);
                Cell(claims, Money(row.Incurred), font, bg, Element.ALIGN_RIGHT);
                Cell(claims, row.Ratio.ToString("N2", India) + "%", font, bg, Element.ALIGN_RIGHT);
            }
            document.Add(claims);
        }

        Heading("4. ADD ON COVERS");
        var addons = MakeTable(new[] { 4f, 4f });
        Header(addons, "Add On Cover", "Values / Limit");
        var selectedAddons = (model.Addons ?? new List<TanksIndustrialAddonViewModel>()).Where(x => x.Selected).ToList();
        foreach (var addon in selectedAddons) { Cell(addons, addon.AddonName, normal); Cell(addons, addon.Value, normal); }
        if (selectedAddons.Count == 0) Cell(addons, "No add-on covers selected.", normal, null, Element.ALIGN_LEFT, 2);
        document.Add(addons);

        Heading("5. CLAUSES");
        var clausesList = ClauseNames(model);
        foreach (var clause in clausesList) document.Add(new Paragraph("• " + clause, normal));
        if (clausesList.Count == 0) document.Add(new Paragraph("No clauses selected.", normal));
        if (!string.IsNullOrWhiteSpace(model.SpecialConditions)) { Heading("6. SPECIAL CONDITIONS"); document.Add(new Paragraph(model.SpecialConditions, normal)); }
        Heading("7. DEDUCTIBLES");
        var deductibles = (model.Deductibles ?? new List<TanksIndustrialDeductibleViewModel>())
            .Where(x => !string.IsNullOrWhiteSpace(x.Deductible) || !string.IsNullOrWhiteSpace(x.DeductibleValue)).ToList();
        var deductibleTable = MakeTable(new[] { 3.5f, 4.5f });
        Header(deductibleTable, "DEDUCTIBLE", "DEDUCTIBLE VALUE");
        foreach (var deductible in deductibles)
        {
            Cell(deductibleTable, deductible.Deductible, normal);
            Cell(deductibleTable, deductible.DeductibleValue, normal);
        }
        if (deductibles.Count == 0) Cell(deductibleTable, "No deductibles saved.", normal, null, Element.ALIGN_LEFT, 2);
        document.Add(deductibleTable);
        if (!string.IsNullOrWhiteSpace(model.Notes)) { Heading("8. NOTES"); document.Add(new Paragraph(model.Notes, normal)); }

        document.Close();
        return stream.ToArray();
    }

    public static byte[] BuildExcel(TanksIndustrialQuotationViewModel model)
    {
        ExcelPackage.License.SetNonCommercialPersonal("Arron Insurance");
        using var package = new ExcelPackage();

        // Sheet 1 follows the uploaded Storage/Utilities RFQ layout: S.No. / Particulars / Description.
        var rfq = package.Workbook.Worksheets.Add("RFQ");
        rfq.View.ShowGridLines = false;
        rfq.Cells.Style.Font.Name = "Arial"; rfq.Cells.Style.Font.Size = 10;
        rfq.Column(1).Width = 9; rfq.Column(2).Width = 42; rfq.Column(3).Width = 65;
        var row = 1;
        rfq.Cells[row, 1, row, 3].Merge = true;
        rfq.Cells[row, 1].Value = "REQUEST FOR QUOTE - TANKFARM / GAS HOLDERS";
        ExcelBox(rfq.Cells[row, 1, row, 3], HeaderBlue, true, ExcelHorizontalAlignment.Center); rfq.Row(row).Height = 25; row++;
        rfq.Cells[row, 1].Value = "S.No."; rfq.Cells[row, 2].Value = "Particulars"; rfq.Cells[row, 3].Value = "Description";
        ExcelBox(rfq.Cells[row, 1, row, 3], HeaderBlue, true, ExcelHorizontalAlignment.Left); row++;

        var fields = new (string Label, string Value)[]
        {
            ("Quote Number", model.UniqueNumber), ("Name of Insured:", model.InsuredName),
            ("Correspondence Address", model.InsuredAddress), ("Occupancy", model.Occupancy),
            ("Previous Policy No.", model.PreviousPolicyNumber), ("Previous Policy Date", model.PreviousPolicyDate),
            ("Policy Period", model.InceptionDate + " to " + model.ExpiryDate),
            ("Subject Matter Insured", model.SubjectMatterInsured), ("Coverage", model.Coverage),
            ("Sum Insured (Bifurcation in Annexure 1)", model.TotalSumInsured.ToString("N0", India))
        };
        var serialNo = 1;
        foreach (var field in fields)
        {
            if (string.IsNullOrWhiteSpace(field.Value) && field.Label != "Quote Number" && field.Label != "Name of Insured:") continue;
            rfq.Cells[row, 1].Value = serialNo++; rfq.Cells[row, 2].Value = field.Label;
            var isSumInsured = field.Label == "Sum Insured (Bifurcation in Annexure 1)";
            rfq.Cells[row, 3].Value = isSumInsured ? "Values in INR" : field.Value ?? string.Empty;
            ExcelBox(rfq.Cells[row, 1, row, 3], null, false, ExcelHorizontalAlignment.Left);
            rfq.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            rfq.Cells[row, 1, row, 2].Style.Font.Bold = true;
            rfq.Cells[row, 3].Style.WrapText = true;
            rfq.Cells[row, 1, row, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            row++;
            if (isSumInsured)
            {
                rfq.Cells[row, 3].Value = field.Value;
                ExcelBox(rfq.Cells[row, 1, row, 3], null, true, ExcelHorizontalAlignment.Right);
                rfq.Cells[row, 3].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
                row++;
            }
        }

        var selectedAddons = (model.Addons ?? new List<TanksIndustrialAddonViewModel>()).Where(x => x.Selected).ToList();
        if (selectedAddons.Count > 0)
        {
            rfq.Cells[row, 1].Value = serialNo++; rfq.Cells[row, 2].Value = "ADD ON COVER:"; rfq.Cells[row, 3].Value = "Values";
            ExcelBox(rfq.Cells[row, 1, row, 3], HeaderBlue, true, ExcelHorizontalAlignment.Left); row++;
            foreach (var addon in selectedAddons)
            {
                rfq.Cells[row, 2].Value = addon.AddonName; rfq.Cells[row, 3].Value = addon.Value;
                ExcelBox(rfq.Cells[row, 1, row, 3], null, false, ExcelHorizontalAlignment.Left);
                rfq.Cells[row, 2, row, 3].Style.WrapText = true;
                rfq.Cells[row, 1, row, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
                rfq.Row(row).CustomHeight = false; row++;
            }
        }

        var clauses = ClauseNames(model);
        if (clauses.Count > 0)
        {
            rfq.Cells[row, 1].Value = serialNo++; rfq.Cells[row, 2, row, 3].Merge = true; rfq.Cells[row, 2].Value = "Clauses";
            ExcelBox(rfq.Cells[row, 1, row, 3], HeaderBlue, true, ExcelHorizontalAlignment.Left); row++;
            foreach (var clause in clauses)
            {
                rfq.Cells[row, 2, row, 3].Merge = true; rfq.Cells[row, 2].Value = clause;
                ExcelBox(rfq.Cells[row, 1, row, 3], null, false, ExcelHorizontalAlignment.Left);
                rfq.Cells[row, 2].Style.WrapText = true;
                rfq.Cells[row, 1, row, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
                rfq.Row(row).Height = Math.Max(21, 15 * (1 + clause.Length / 95)); row++;
            }
        }
        foreach (var item in new[] { ("Special Conditions", model.SpecialConditions) })
        {
            if (string.IsNullOrWhiteSpace(item.Item2)) continue;
            rfq.Cells[row, 1].Value = serialNo++; rfq.Cells[row, 2, row, 3].Merge = true; rfq.Cells[row, 2].Value = item.Item1;
            ExcelBox(rfq.Cells[row, 1, row, 3], HeaderBlue, true, ExcelHorizontalAlignment.Left); row++;
            rfq.Cells[row, 2, row, 3].Merge = true; rfq.Cells[row, 2].Value = item.Item2;
            ExcelBox(rfq.Cells[row, 1, row, 3], null, false, ExcelHorizontalAlignment.Left);
            rfq.Cells[row, 2].Style.WrapText = true; rfq.Cells[row, 1, row, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            rfq.Row(row).Height = Math.Max(21, 15 * (1 + item.Item2.Length / 95 + item.Item2.Count(ch => ch == '\n'))); row++;
        }
        rfq.Cells[row, 1].Value = serialNo++; rfq.Cells[row, 2].Value = "DEDUCTIBLES"; rfq.Cells[row, 3].Value = "DEDUCTIBLE VALUE";
        ExcelBox(rfq.Cells[row, 1, row, 3], HeaderBlue, true, ExcelHorizontalAlignment.Left); row++;
        var deductibles = (model.Deductibles ?? new List<TanksIndustrialDeductibleViewModel>())
            .Where(x => !string.IsNullOrWhiteSpace(x.Deductible) || !string.IsNullOrWhiteSpace(x.DeductibleValue)).ToList();
        foreach (var deductible in deductibles)
        {
            rfq.Cells[row, 2].Value = deductible.Deductible; rfq.Cells[row, 3].Value = deductible.DeductibleValue;
            ExcelBox(rfq.Cells[row, 1, row, 3], null, false, ExcelHorizontalAlignment.Left);
            rfq.Cells[row, 2, row, 3].Style.WrapText = true;
            rfq.Cells[row, 1, row, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            rfq.Row(row).Height = Math.Max(21, 15 * (1 + Math.Max(deductible.Deductible?.Length ?? 0, deductible.DeductibleValue?.Length ?? 0) / 95)); row++;
        }
        if (deductibles.Count == 0)
        {
            rfq.Cells[row, 2, row, 3].Merge = true; rfq.Cells[row, 2].Value = "No deductibles saved.";
            ExcelBox(rfq.Cells[row, 1, row, 3], null, false, ExcelHorizontalAlignment.Left); row++;
        }
        if (!string.IsNullOrWhiteSpace(model.Notes))
        {
            rfq.Cells[row, 1].Value = serialNo++; rfq.Cells[row, 2, row, 3].Merge = true; rfq.Cells[row, 2].Value = "Notes";
            ExcelBox(rfq.Cells[row, 1, row, 3], HeaderBlue, true, ExcelHorizontalAlignment.Left); row++;
            rfq.Cells[row, 2, row, 3].Merge = true; rfq.Cells[row, 2].Value = model.Notes;
            ExcelBox(rfq.Cells[row, 1, row, 3], null, false, ExcelHorizontalAlignment.Left);
            rfq.Cells[row, 2].Style.WrapText = true; rfq.Cells[row, 1, row, 3].Style.VerticalAlignment = ExcelVerticalAlignment.Top;
            rfq.Row(row).Height = Math.Max(21, 15 * (1 + model.Notes.Length / 95 + model.Notes.Count(ch => ch == '\n'))); row++;
        }
        rfq.PrinterSettings.Orientation = eOrientation.Portrait;
        rfq.PrinterSettings.FitToPage = true; rfq.PrinterSettings.FitToWidth = 1; rfq.PrinterSettings.FitToHeight = 0;
        rfq.PrinterSettings.PrintArea = rfq.Cells[1, 1, row - 1, 3];

        // Sheet 2: Match the uploaded Utilities/Storage Annexure A layout.
        // Keep each insured/location amount in its own column instead of combining contents.
        var annex = package.Workbook.Worksheets.Add("Annexure A");
        annex.View.ShowGridLines = false;
        annex.Cells.Style.Font.Name = "Arial";
        annex.Cells.Style.Font.Size = 10;

        // Only show the columns required in the Tanks Industrial Annexure A sheet.
        var annexWidths = new[] { 9d, 36d, 20d, 23d, 18d, 22d };
        for (var col = 0; col < annexWidths.Length; col++)
            annex.Column(col + 1).Width = annexWidths[col];

        var ar = 1;
        annex.Cells[ar, 1, ar, 6].Merge = true;
        annex.Cells[ar, 1].Value = "ANNEXURE A - Location Wise Sum Insured Bifurcation";
        ExcelBox(annex.Cells[ar, 1, ar, 6], HeaderBlue, true, ExcelHorizontalAlignment.Center);
        annex.Cells[ar, 1, ar, 6].Style.Font.Color.SetColor(DrawingColor.Black);
        annex.Row(ar).Height = 25;
        ar++;

        var annexHeaders = new[]
        {
            "Sr. No.", "Company Name", "Building Amount (₹)", "Plant & Machinery (₹)",
            "Others (₹)", "Total Sum Insured (₹)"
        };
        for (var col = 0; col < annexHeaders.Length; col++)
            annex.Cells[ar, col + 1].Value = annexHeaders[col];

        // Match RFQ sheet styling: white/no fill, bold black text and thin black borders.
        ExcelBox(annex.Cells[ar, 1, ar, 6], null, true, ExcelHorizontalAlignment.Center);
        annex.Cells[ar, 1, ar, 6].Style.Font.Color.SetColor(DrawingColor.Black);
        annex.Row(ar).Height = 32;
        ar++;

        decimal buildingTotal = 0, plantTotal = 0, otherTotal = 0, sumTotal = 0;
        var locationNo = 1;

        foreach (var location in model.Locations ?? new List<TanksIndustrialLocationViewModel>())
        {
            annex.Cells[ar, 1].Value = locationNo++;
            annex.Cells[ar, 2].Value = LocationName(location);
            annex.Cells[ar, 3].Value = location.BuildingAmount;
            annex.Cells[ar, 4].Value = location.PlantAndMachineryAmount;
            annex.Cells[ar, 5].Value = location.OtherContentsAmount;
            annex.Cells[ar, 6].Value = location.TotalSumInsured;

            ExcelBox(annex.Cells[ar, 1, ar, 6], null, false, ExcelHorizontalAlignment.Right);
            annex.Cells[ar, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            annex.Cells[ar, 2].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
            annex.Cells[ar, 2].Style.WrapText = true;
            annex.Cells[ar, 3, ar, 6].Style.Numberformat.Format = "#,##,##0.00";

            buildingTotal += location.BuildingAmount;
            plantTotal += location.PlantAndMachineryAmount;
            otherTotal += location.OtherContentsAmount;
            // Keep the original full TotalSumInsured value; hiding Stock and Furniture
            // columns must not change the insured total or existing calculation.
            sumTotal += location.TotalSumInsured;
            ar++;
        }

        annex.Cells[ar, 1, ar, 2].Merge = true;
        annex.Cells[ar, 1].Value = "TOTAL";
        annex.Cells[ar, 3].Value = buildingTotal;
        annex.Cells[ar, 4].Value = plantTotal;
        annex.Cells[ar, 5].Value = otherTotal;
        annex.Cells[ar, 6].Value = sumTotal;
        ExcelBox(annex.Cells[ar, 1, ar, 6], HeaderBlue, true, ExcelHorizontalAlignment.Right);
        annex.Cells[ar, 1, ar, 6].Style.Font.Color.SetColor(DrawingColor.Black);
        annex.Cells[ar, 3, ar, 6].Style.Numberformat.Format = "#,##,##0.00";
        annex.Row(ar).Height = 22;

        annex.PrinterSettings.Orientation = eOrientation.Landscape;
        annex.PrinterSettings.FitToPage = true;
        annex.PrinterSettings.FitToWidth = 1;
        annex.PrinterSettings.FitToHeight = 0;
        annex.PrinterSettings.PrintArea = annex.Cells[1, 1, ar, 6];

        // Sheet 3: Match the uploaded company-wise Claim Experience layout.
        // Each company heading and its claim table use the same four-column grid.
        var claimGroups = ClaimGroups(model);
        var claims = package.Workbook.Worksheets.Add("Claim Experience");
        claims.View.ShowGridLines = false;
        claims.Cells.Style.Font.Name = "Arial";
        claims.Cells.Style.Font.Size = 10;
        claims.Column(1).Width = 24;
        claims.Column(2).Width = 22;
        claims.Column(3).Width = 22;
        claims.Column(4).Width = 16;

        var cr = 1;
        void AddClaimGroupHeading(string heading)
        {
            claims.Cells[cr, 1, cr, 4].Merge = true;
            claims.Cells[cr, 1].Value = heading;
            ExcelBox(claims.Cells[cr, 1, cr, 4], HeaderBlue, true, ExcelHorizontalAlignment.Left);
            claims.Cells[cr, 1, cr, 4].Style.Font.Color.SetColor(DrawingColor.Black);
            claims.Row(cr).Height = 23;
            cr++;
        }

        void AddClaimTableHeader()
        {
            var headers = new[] { "Year", "Premium bef. GST", "Incurred Claims", "Claims Ratio" };
            for (var c = 0; c < headers.Length; c++)
                claims.Cells[cr, c + 1].Value = headers[c];

            // Match RFQ table headings: no dark fill, bold black text and thin black borders.
            ExcelBox(claims.Cells[cr, 1, cr, 4], null, true, ExcelHorizontalAlignment.Center);
            claims.Cells[cr, 1, cr, 4].Style.Font.Color.SetColor(DrawingColor.Black);
            claims.Row(cr).Height = 24;
            cr++;
        }

        void AddClaimRows(IEnumerable<ClaimLine> lines)
        {
            foreach (var line in lines)
            {
                claims.Cells[cr, 1].Value = line.Year;
                claims.Cells[cr, 2].Value = line.Premium;
                claims.Cells[cr, 3].Value = line.Incurred;
                claims.Cells[cr, 4].Value = line.Ratio / 100m;

                ExcelBox(claims.Cells[cr, 1, cr, 4],
                    line.IsTotal ? HeaderBlue : null, line.IsTotal, ExcelHorizontalAlignment.Right);
                claims.Cells[cr, 1, cr, 4].Style.Font.Color.SetColor(DrawingColor.Black);
                claims.Cells[cr, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                claims.Cells[cr, 2, cr, 3].Style.Numberformat.Format = "#,##,##0.00";
                claims.Cells[cr, 4].Style.Numberformat.Format = "0.00%";
                cr++;
            }
        }

        foreach (var group in claimGroups)
        {
            AddClaimGroupHeading(group.Company);
            AddClaimTableHeader();
            AddClaimRows(group.Rows);
            cr++; // one blank row between company-wise claim tables
        }

        // Retain the existing consolidated claim summary, using the same reference layout.
        var consolidated = ConsolidatedClaims(model);
        if (consolidated.Count > 0)
        {
            AddClaimGroupHeading("TOTAL (CONSOLIDATED)");
            AddClaimTableHeader();
            AddClaimRows(consolidated);
        }

        if (claimGroups.Count == 0 && consolidated.Count == 0)
        {
            claims.Cells[1, 1, 1, 4].Merge = true;
            claims.Cells[1, 1].Value = "No claim experience available.";
            ExcelBox(claims.Cells[1, 1, 1, 4], null, false, ExcelHorizontalAlignment.Left);
            cr = 2;
        }

        claims.PrinterSettings.Orientation = eOrientation.Landscape;
        claims.PrinterSettings.FitToPage = true;
        claims.PrinterSettings.FitToWidth = 1;
        claims.PrinterSettings.FitToHeight = 0;
        claims.PrinterSettings.PrintArea = claims.Cells[1, 1, Math.Max(1, cr - 1), 4];

        package.Workbook.Properties.Title = "TANKFARM / GAS HOLDERS QUOTATION SLIP";
        package.Workbook.Properties.Subject = "RFQ, Annexure A and Tankfarm Claim Experience";
        return package.GetAsByteArray();
    }

    private static void ExcelBox(ExcelRange range, DrawingColor? fill, bool bold, ExcelHorizontalAlignment alignment)
    {
        range.Style.Font.Name = "Arial"; range.Style.Font.Bold = bold;
        range.Style.HorizontalAlignment = alignment; range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
        range.Style.WrapText = true;
        if (fill.HasValue)
        {
            range.Style.Fill.PatternType = ExcelFillStyle.Solid;
            range.Style.Fill.BackgroundColor.SetColor(fill.Value);
        }
        var border = range.Style.Border;
        border.Top.Style = border.Bottom.Style = border.Left.Style = border.Right.Style = ExcelBorderStyle.Thin;
        border.Top.Color.SetColor(DrawingColor.Black); border.Bottom.Color.SetColor(DrawingColor.Black);
        border.Left.Color.SetColor(DrawingColor.Black); border.Right.Color.SetColor(DrawingColor.Black);
    }
}
