using System.Globalization;
using System.Net;
using System.Text;
using IAR.MVC10.Models.BSUSBLUS;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using DrawingColor = System.Drawing.Color;
using iTextSharp.text;
using iTextSharp.text.pdf;
using PdfFont = iTextSharp.text.Font;

namespace IAR.MVC10.Services.BSUSBLUS;

public static class BsusBlusSlipExportDesign
{
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
    private static readonly DrawingColor Blue = DrawingColor.FromArgb(6, 56, 189);
    private static readonly DrawingColor PaleBlue = DrawingColor.FromArgb(201, 216, 240);
    private static string Money(decimal value) => value.ToString("N0", India);
    private static string Safe(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();
    private static bool IsBlus(BsusBlusQuotationViewModel model) =>
        string.Equals(model.PolicyType, "BLUS", StringComparison.OrdinalIgnoreCase) || model.ProductId == 64;
    private static string ProductLabel(BsusBlusQuotationViewModel model) => IsBlus(model)
        ? "BHARAT LAGHU UDYAM SURAKSHA POLICY (BLUS)"
        : "BHARAT SOOKSHMA UDYAM SURAKSHA POLICY (BSUS)";
    private static decimal SumInsured(BsusBlusQuotationViewModel model)
    {
        var locationTotal = model.Locations.Sum(x => x.TotalSumInsured);
        return locationTotal > 0 ? locationTotal : model.TotalSumInsured;
    }

    public static byte[] BuildExcel(BsusBlusQuotationViewModel model)
    {
        ExcelPackage.License.SetNonCommercialPersonal("Arron Insurance");
        using var package = new ExcelPackage();
        var productCode = IsBlus(model) ? "BLUS" : "BSUS";
        var rfq = package.Workbook.Worksheets.Add($"RFQ-{productCode}");
        Setup(rfq);
        rfq.Column(1).Width = 8;
        rfq.Column(2).Width = 38;
        rfq.Column(3).Width = 60;
        var row = 1;
        Title(rfq, row++, 3, "REQUEST FOR QUOTE - " + ProductLabel(model));
        Header(rfq, row, false, "S.No.", "Particulars", "Description");
        rfq.Cells[row, 1, row, 3].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
        row++;
        var policyPeriod = string.Join(" to ", new[] { FormatDate(model.InceptionDate), FormatDate(model.ExpiryDate) }.Where(x => x.Length > 0));
        var locationAddress = string.Join("\n", model.Locations.Select(x => x.Address).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());
        var fields = new (string Label, string Value)[]
        {
            ("Quote Number", model.UniqueNumber),
            ("Name of Insured", model.InsuredName),
            ("Correspondence Address", model.InsuredAddress),
            //("Location Address", string.IsNullOrWhiteSpace(locationAddress) ? model.InsuredAddress : locationAddress),
            ("Occupancy", model.Occupancy),
            ("Policy Period", policyPeriod),
            ("Previous Policy No.", model.PreviousPolicyNumber),
            ("Previous Policy Date", FormatDate(model.PreviousPolicyDate)),
            ("Subject Matter Insured", model.SubjectMatterInsured),
            ("Coverage", model.Coverage)
        };
        var serial = 1;
        foreach (var field in fields)
        {
            if (string.IsNullOrWhiteSpace(field.Value) && field.Label is not ("Quote Number" or "Name of Insured")) continue;
            DataRow(rfq, row++, serial++, field.Label, Safe(field.Value));
        }
        DataRow(rfq, row++, serial++, "Sum Insured (Bifurcation in Annexure 1)", "Values in INR");
        DataRow(rfq, row++, "", "", Money(SumInsured(model)));

        if (model.SlipStandardCoverages.Count > 0)
        {
            Section(rfq, row++, "STANDARD COVERAGES", serial++);
            foreach (var coverage in model.SlipStandardCoverages) CoverageRow(rfq, row++, serial++, coverage.Name);
        }
        if (model.SlipAdditionalCoverages.Count > 0)
        {
            AddonHeaderRow(rfq, row++, serial++);
            foreach (var coverage in model.SlipAdditionalCoverages) DataRow(rfq, row++, "", coverage.Name, coverage.Value);
        }
        if (model.Clauses.Count > 0)
        {
            Section(rfq, row++, "Clauses", serial++);
            foreach (var clause in model.Clauses) ClauseRow(rfq, row++, clause);
        }
        if (!string.IsNullOrWhiteSpace(model.SpecialConditions))
        {
            Section(rfq, row++, "Special Conditions", serial++);
            ClauseRow(rfq, row++, model.SpecialConditions);
        }
        if (!string.IsNullOrWhiteSpace(model.ExcessDeductible) || model.SlipConditions.Count > 0 || !string.IsNullOrWhiteSpace(model.Notes))
        {
            Section(rfq, row++, "NOTES", serial++);
            if (!string.IsNullOrWhiteSpace(model.ExcessDeductible)) DataRow(rfq, row++, "", "Excess/Deductible", model.ExcessDeductible);
            foreach (var (condition, index) in model.SlipConditions.Select((value, index) => (value, index)))
                DataRow(rfq, row++, "", index == 0 ? "Condition/Warranty/Exclusion" : "", $"{index + 1}. {condition}");
            if (!string.IsNullOrWhiteSpace(model.Notes)) DataRow(rfq, row++, "", "Notes", model.Notes);
        }
        if (model.ExtraDescriptions.Count > 0)
        {
            Section(rfq, row++, "EXTRA DESCRIPTIONS", serial++);
            foreach (var item in model.ExtraDescriptions) DataRow(rfq, row++, "", item.Description, Money(item.Amount));
        }
        Finish(rfq);

        var annex = package.Workbook.Worksheets.Add("Annexure A");
        Setup(annex);
        var annexHeaders = new[] { "Sr. No.", "Company Name", "Building (₹)", "Plant & Machinery (₹)", "Stock (₹)", "Furniture (₹)", "Other Contents (₹)", "Total Sum Insured (₹)", "Premium Payable (₹)" };
        var annexWidths = new[] { 8d, 34d, 18d, 21d, 18d, 17d, 20d, 22d, 20d };
        for (var col = 0; col < annexWidths.Length; col++) annex.Column(col + 1).Width = annexWidths[col];
        Title(annex, 1, annexHeaders.Length, "ANNEXURE A - LOCATION WISE SUM INSURED BIFURCATION");
        Header(annex, 2, annexHeaders);
        var arow = 3;
        var totals = new decimal[7];
        if (model.Locations.Count > 0)
        {
            for (var index = 0; index < model.Locations.Count; index++)
            {
                var location = model.Locations[index];
                var name = new[] { location.InsuredName, location.ListedEntity, location.CompanyCode, model.InsuredName }.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
                var amounts = LocationAmounts(location);
                for (var col = 0; col < amounts.Length; col++) totals[col] += amounts[col];
                AnnexDataRow(annex, arow++, index + 1, Safe(name), amounts);
            }
        }
        else
        {
            decimal[] amounts = [model.BuildingAmount, model.PlantAndMachineryAmount, model.StockAndProcessAmount, model.FurnitureAmount, model.OtherContentsAmount, model.TotalSumInsured, model.PayablePremium];
            Array.Copy(amounts, totals, amounts.Length);
            AnnexDataRow(annex, arow++, 1, Safe(model.InsuredName), amounts);
        }
        annex.Cells[arow, 1, arow, 2].Merge = true;
        annex.Cells[arow, 1].Value = "TOTAL";
        for (var col = 0; col < totals.Length; col++) annex.Cells[arow, col + 3].Value = totals[col];
        Total(annex.Cells[arow, 1, arow, annexHeaders.Length]);
        annex.Cells[arow, 3, arow, annexHeaders.Length].Style.Numberformat.Format = "#,##0.00";
        Finish(annex);

        var claims = package.Workbook.Worksheets.Add("Claim Experience");
        Setup(claims);
        claims.Column(1).Width = 18;
        claims.Column(2).Width = 24;
        claims.Column(3).Width = 24;
        claims.Column(4).Width = 18;
        var claimRow = 1;
        var claimGroups = model.Claims.GroupBy(x => x.CompanyName).ToList();
        var consolidatedByYear = new Dictionary<string, (decimal Premium, decimal Incurred)>();
        if (claimGroups.Count == 0)
        {
            claims.Cells[claimRow, 1, claimRow, 4].Merge = true;
            claims.Cells[claimRow, 1].Value = "No claim experience available for this quotation.";
            Box(claims.Cells[claimRow, 1, claimRow, 4]);
        }
        foreach (var company in claimGroups)
        {
            Title(claims, claimRow++, 4, Safe(company.Key), ExcelHorizontalAlignment.Left);
            Header(claims, claimRow++, "Year", "Premium bef. GST", "Incurred Claims", "Claims Ratio");
            foreach (var yearGroup in company.GroupBy(x => x.Year).OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                var premium = yearGroup.Sum(x => x.PremiumBeforeGst);
                var incurred = yearGroup.Sum(x => x.IncurredClaims);
                var ratio = premium == 0 ? 0 : incurred / premium;
                claims.Cells[claimRow, 1].Value = yearGroup.Key;
                claims.Cells[claimRow, 2].Value = premium;
                claims.Cells[claimRow, 3].Value = incurred;
                claims.Cells[claimRow, 4].Value = ratio;
                Box(claims.Cells[claimRow, 1, claimRow, 4]);
                claims.Cells[claimRow, 2, claimRow, 3].Style.Numberformat.Format = "#,##0.000";
                claims.Cells[claimRow, 4].Style.Numberformat.Format = "0.00%";
                claims.Cells[claimRow, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                claims.Cells[claimRow, 2, claimRow, 4].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
                if (!consolidatedByYear.TryGetValue(yearGroup.Key, out var current)) current = (0m, 0m);
                consolidatedByYear[yearGroup.Key] = (current.Premium + premium, current.Incurred + incurred);
                claimRow++;
            }
            var companyPremium = company.Sum(x => x.PremiumBeforeGst);
            var companyIncurred = company.Sum(x => x.IncurredClaims);
            WriteClaimTotal(claims, claimRow++, companyPremium, companyIncurred);
            claimRow++;
        }
        if (claimGroups.Count > 1)
        {
            Title(claims, claimRow++, 4, "TOTAL (Consolidated)", ExcelHorizontalAlignment.Left);
            Header(claims, claimRow++, "Year", "Premium bef. GST", "Incurred Claims", "Claims Ratio");
            foreach (var (year, amounts) in consolidatedByYear.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                claims.Cells[claimRow, 1].Value = year;
                claims.Cells[claimRow, 2].Value = amounts.Premium;
                claims.Cells[claimRow, 3].Value = amounts.Incurred;
                claims.Cells[claimRow, 4].Value = amounts.Premium == 0 ? 0 : amounts.Incurred / amounts.Premium;
                Box(claims.Cells[claimRow, 1, claimRow, 4]);
                claims.Cells[claimRow, 2, claimRow, 3].Style.Numberformat.Format = "#,##0.000";
                claims.Cells[claimRow, 4].Style.Numberformat.Format = "0.00%";
                claims.Cells[claimRow, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                claims.Cells[claimRow, 2, claimRow, 4].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
                claimRow++;
            }
            WriteClaimTotal(claims, claimRow, consolidatedByYear.Values.Sum(x => x.Premium), consolidatedByYear.Values.Sum(x => x.Incurred));
        }
        Finish(claims);
        package.Workbook.Properties.Title = ProductLabel(model) + " Quotation Slip";
        package.Workbook.Properties.Subject = "RFQ, Annexure A and Claim Experience";
        return package.GetAsByteArray();
    }

    public static byte[] BuildWord(BsusBlusQuotationViewModel model) => Encoding.UTF8.GetBytes(BuildWordHtml(model));

    public static string BuildWordHtml(BsusBlusQuotationViewModel model)
    {
        static string Html(string? value) => WebUtility.HtmlEncode(value ?? "").Replace("\r", "").Replace("\n", "<br/>");
        var b = new StringBuilder("<html xmlns:o='urn:schemas-microsoft-com:office:office' xmlns:w='urn:schemas-microsoft-com:office:word'><head><meta charset='utf-8'/><style>" +
            "@page{size:A4 landscape;margin:14mm}body{font-family:Arial,Helvetica,sans-serif;color:#10184f;font-size:11px}" +
            "h1{text-align:center;color:#0638bd;font-size:16px;margin:6px}h2{color:#0638bd;font-size:14px;margin:18px 0 7px;border-bottom:2px solid #0638bd;padding-bottom:4px}" +
            "h3{font-size:12px;margin:12px 0 4px;color:#10184f}table{width:100%;border-collapse:collapse;font-size:10px;margin:6px 0 14px}" +
            "th{background:#0638bd;color:#fff;border:1px solid #111;padding:6px;text-align:center}td{border:1px solid #111;padding:6px;vertical-align:top}" +
            ".num{text-align:right}.total{font-weight:bold;background:#edf3fc}.label{font-weight:bold;width:30%}</style></head><body>");
        b.Append("<h2>1. RFQ - ").Append(Html(ProductLabel(model))).Append("</h2><table><tr><th>S.No.</th><th>Particulars</th><th>Description</th></tr>");
        var address = string.Join("\n", model.Locations.Select(x => x.Address).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());
        var period = string.Join(" to ", new[] { FormatDate(model.InceptionDate), FormatDate(model.ExpiryDate) }.Where(x => x.Length > 0));
        var fields = new List<(string, string)>
        {
            ("Quote Number", model.UniqueNumber), ("Name of Insured", model.InsuredName),
            ("Correspondence Address", model.InsuredAddress), 
            ("Occupancy", model.Occupancy), ("Policy Period", period),
            ("Previous Policy No.", model.PreviousPolicyNumber), ("Previous Policy Date", FormatDate(model.PreviousPolicyDate)),
            ("Subject Matter Insured", model.SubjectMatterInsured), ("Coverage", model.Coverage),
            ("Sum Insured (Bifurcation in Annexure 1)", Money(SumInsured(model)))
        };
        var number = 1;
        foreach (var field in fields)
        {
            if (string.IsNullOrWhiteSpace(field.Item2) && field.Item1 is not ("Quote Number" or "Name of Insured")) continue;
            b.Append("<tr><td style='text-align:center'>").Append(number++).Append("</td><td class='label'>").Append(Html(field.Item1)).Append("</td><td>").Append(Html(field.Item2)).Append("</td></tr>");
        }
        b.Append("</table><h2>2. ANNEXURE A - LOCATION WISE SUM INSURED BIFURCATION</h2><table><tr>");
        foreach (var heading in new[] { "Sr. No.", "Location / Company Name", "Building (₹)", "Plant & Machinery (₹)", "Stock (₹)", "Furniture (₹)", "Other Contents (₹)", "Total Sum Insured (₹)", "Premium Payable (₹)" }) b.Append("<th>").Append(Html(heading)).Append("</th>");
        b.Append("</tr>");
        var totals = new decimal[7];
        if (model.Locations.Count > 0)
        {
            for (var index = 0; index < model.Locations.Count; index++)
            {
                var location = model.Locations[index];
                var name = new[] { location.InsuredName, location.ListedEntity, location.CompanyCode, model.InsuredName }.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
                AppendWordAnnexRow(b, index + 1, Safe(name), LocationAmounts(location), totals, Html);
            }
        }
        else
        {
            var amounts = new[] { model.BuildingAmount, model.PlantAndMachineryAmount, model.StockAndProcessAmount, model.FurnitureAmount, model.OtherContentsAmount, model.TotalSumInsured, model.PayablePremium };
            AppendWordAnnexRow(b, 1, Safe(model.InsuredName), amounts, totals, Html);
        }
        b.Append("<tr class='total'><td colspan='2'>TOTAL</td>");
        foreach (var amount in totals) b.Append("<td class='num'>").Append(Money(amount)).Append("</td>");
        b.Append("</tr></table><h2>3. ").Append(Html(ProductLabel(model))).Append(" CLAIM EXPERIENCE</h2>");
        var groups = model.Claims.GroupBy(x => x.CompanyName).ToList();
        if (groups.Count == 0) b.Append("<p>No claim experience available for this quotation.</p>");
        foreach (var company in groups)
        {
            b.Append("<h3>").Append(Html(company.Key)).Append("</h3><table><tr><th>Year</th><th>Premium bef. GST (₹)</th><th>Incurred Claims (₹)</th><th>Claims Ratio</th></tr>");
            foreach (var claim in company)
                b.Append("<tr><td>").Append(Html(claim.Year)).Append("</td><td class='num'>").Append(Money(claim.PremiumBeforeGst)).Append("</td><td class='num'>").Append(Money(claim.IncurredClaims)).Append("</td><td class='num'>").Append(claim.ClaimsRatio.ToString("N2", India)).Append("%</td></tr>");
            b.Append("</table>");
        }
        if (model.SlipStandardCoverages.Count > 0)
        {
            b.Append("<h2>4. STANDARD COVERAGES</h2><table><tr><th>S.No.</th><th>Coverage</th></tr>");
            for (var i = 0; i < model.SlipStandardCoverages.Count; i++) b.Append("<tr><td>").Append(i + 1).Append("</td><td>").Append(Html(model.SlipStandardCoverages[i].Name)).Append("</td></tr>");
            b.Append("</table>");
        }
        if (model.SlipAdditionalCoverages.Count > 0)
        {
            b.Append("<h2>5. ADDITIONAL COVERAGES</h2><table><tr><th>Coverage</th><th>Value</th></tr>");
            foreach (var coverage in model.SlipAdditionalCoverages) b.Append("<tr><td>").Append(Html(coverage.Name)).Append("</td><td>").Append(Html(coverage.Value)).Append("</td></tr>");
            b.Append("</table>");
        }
        if (model.Clauses.Count > 0)
        {
            b.Append("<h2>6. CLAUSES</h2><table><tr><th>S.No.</th><th>Clause</th></tr>");
            for (var i = 0; i < model.Clauses.Count; i++) b.Append("<tr><td>").Append(i + 1).Append("</td><td>").Append(Html(model.Clauses[i])).Append("</td></tr>");
            b.Append("</table>");
        }
        if (!string.IsNullOrWhiteSpace(model.SpecialConditions)) b.Append("<h2>7. SPECIAL CONDITIONS</h2><p>").Append(Html(model.SpecialConditions)).Append("</p>");
        if (!string.IsNullOrWhiteSpace(model.ExcessDeductible) || model.SlipConditions.Count > 0 || !string.IsNullOrWhiteSpace(model.Notes))
        {
            b.Append("<h2>8. NOTES</h2><table>");
            if (!string.IsNullOrWhiteSpace(model.ExcessDeductible)) b.Append("<tr><td class='label'>Excess/Deductible</td><td>").Append(Html(model.ExcessDeductible)).Append("</td></tr>");
            foreach (var (condition, index) in model.SlipConditions.Select((value, index) => (value, index)))
                b.Append("<tr><td class='label'>").Append(index == 0 ? "Condition/Warranty/Exclusion" : "").Append("</td><td>").Append(index + 1).Append(". ").Append(Html(condition)).Append("</td></tr>");
            if (!string.IsNullOrWhiteSpace(model.Notes)) b.Append("<tr><td class='label'>Notes</td><td>").Append(Html(model.Notes)).Append("</td></tr>");
            b.Append("</table>");
        }
        if (model.ExtraDescriptions.Count > 0)
        {
            b.Append("<h2>9. EXTRA DESCRIPTIONS</h2><table><tr><th>Description</th><th>Amount (₹)</th></tr>");
            foreach (var item in model.ExtraDescriptions) b.Append("<tr><td>").Append(Html(item.Description)).Append("</td><td class='num'>").Append(Money(item.Amount)).Append("</td></tr>");
            b.Append("</table>");
        }
        b.Append("</body></html>");
        return b.ToString();
    }

    public static byte[] BuildPdf(BsusBlusQuotationViewModel model)
    {
        using var stream = new MemoryStream();
        using var document = new Document(PageSize.A4.Rotate(), 30, 30, 30, 35);
        PdfWriter.GetInstance(document, stream);
        document.Open();
        var blue = new BaseColor(6, 56, 189);
        var pale = new BaseColor(224, 235, 250);
        var normal = FontFactory.GetFont(FontFactory.HELVETICA, 8.5f, PdfFont.NORMAL, BaseColor.BLACK);
        var bold = FontFactory.GetFont(FontFactory.HELVETICA_BOLD, 8.5f, PdfFont.BOLD, BaseColor.BLACK);
        var white = FontFactory.GetFont(FontFactory.HELVETICA_BOLD, 8.5f, PdfFont.BOLD, BaseColor.WHITE);
        void Heading(string text)
        {
            var heading = new Paragraph(text, FontFactory.GetFont(FontFactory.HELVETICA_BOLD, 13f, PdfFont.BOLD, blue)) { SpacingBefore = 10, SpacingAfter = 5 };
            document.Add(heading);
        }
        PdfPTable Table(float[] widths)
        {
            var table = new PdfPTable(widths) { WidthPercentage = 100, SpacingAfter = 10, SplitLate = false };
            table.HeaderRows = 1;
            return table;
        }
        void Cell(PdfPTable table, string value, PdfFont font, BaseColor? background = null, int alignment = Element.ALIGN_LEFT, int span = 1)
        {
            table.AddCell(new PdfPCell(new Phrase(value ?? "", font)) { Padding = 5, HorizontalAlignment = alignment, VerticalAlignment = Element.ALIGN_MIDDLE, Colspan = span, BackgroundColor = background ?? BaseColor.WHITE, BorderColor = BaseColor.BLACK });
        }
        void Header(PdfPTable table, params string[] labels) { foreach (var label in labels) Cell(table, label, white, blue, Element.ALIGN_CENTER); }
        Heading("1. RFQ - " + ProductLabel(model));
        var address = string.Join("\n", model.Locations.Select(x => x.Address).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());
        var period = string.Join(" to ", new[] { FormatDate(model.InceptionDate), FormatDate(model.ExpiryDate) }.Where(x => x.Length > 0));
        var rfq = Table([0.6f, 2.2f, 5.2f]);
        Header(rfq, "S.No.", "Particulars", "Description");
        var fields = new List<(string, string)>
        {
            ("Quote Number", model.UniqueNumber), ("Name of Insured", model.InsuredName),
            ("Correspondence Address", model.InsuredAddress), ("Location Address", string.IsNullOrWhiteSpace(address) ? model.InsuredAddress : address),
            ("Occupancy", model.Occupancy), ("Policy Period", period),
            ("Previous Policy No.", model.PreviousPolicyNumber), ("Previous Policy Date", FormatDate(model.PreviousPolicyDate)),
            ("Subject Matter Insured", model.SubjectMatterInsured), ("Coverage", model.Coverage),
            ("Sum Insured (Bifurcation in Annexure 1)", Money(SumInsured(model)))
        };
        var number = 1;
        foreach (var field in fields)
        {
            if (string.IsNullOrWhiteSpace(field.Item2) && field.Item1 is not ("Quote Number" or "Name of Insured")) continue;
            Cell(rfq, (number++).ToString(), normal, pale, Element.ALIGN_CENTER);
            Cell(rfq, field.Item1, bold, pale);
            Cell(rfq, Safe(field.Item2), normal);
        }
        document.Add(rfq);

        Heading("2. ANNEXURE A - LOCATION WISE SUM INSURED BIFURCATION");
        var annex = Table([0.55f, 2.2f, 1.15f, 1.2f, 1.0f, 1.0f, 1.1f, 1.35f, 1.2f]);
        Header(annex, "Sr. No.", "Location / Company Name", "Building (₹)", "Plant & Machinery (₹)", "Stock (₹)", "Furniture (₹)", "Other Contents (₹)", "Total Sum Insured (₹)", "Premium Payable (₹)");
        var totals = new decimal[7];
        if (model.Locations.Count > 0)
        {
            for (var index = 0; index < model.Locations.Count; index++)
            {
                var location = model.Locations[index];
                var name = new[] { location.InsuredName, location.ListedEntity, location.CompanyCode, model.InsuredName }.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
                AddPdfAnnexRow(annex, index + 1, Safe(name), LocationAmounts(location), totals, Cell, normal);
            }
        }
        else
        {
            var amounts = new[] { model.BuildingAmount, model.PlantAndMachineryAmount, model.StockAndProcessAmount, model.FurnitureAmount, model.OtherContentsAmount, model.TotalSumInsured, model.PayablePremium };
            AddPdfAnnexRow(annex, 1, Safe(model.InsuredName), amounts, totals, Cell, normal);
        }
        Cell(annex, "TOTAL", bold, pale, Element.ALIGN_LEFT, 2);
        foreach (var amount in totals) Cell(annex, Money(amount), bold, pale, Element.ALIGN_RIGHT);
        document.Add(annex);

        Heading("3. " + ProductLabel(model) + " CLAIM EXPERIENCE");
        var groups = model.Claims.GroupBy(x => x.CompanyName).ToList();
        if (groups.Count == 0) document.Add(new Paragraph("No claim experience available for this quotation.", normal));
        foreach (var company in groups)
        {
            document.Add(new Paragraph(Safe(company.Key), bold) { SpacingBefore = 4, SpacingAfter = 3 });
            var table = Table([1.5f, 2.3f, 2.3f, 1.4f]);
            Header(table, "Year", "Premium bef. GST (₹)", "Incurred Claims (₹)", "Claims Ratio");
            foreach (var claim in company)
            {
                Cell(table, claim.Year, normal);
                Cell(table, Money(claim.PremiumBeforeGst), normal, null, Element.ALIGN_RIGHT);
                Cell(table, Money(claim.IncurredClaims), normal, null, Element.ALIGN_RIGHT);
                Cell(table, claim.ClaimsRatio.ToString("N2", India) + "%", normal, null, Element.ALIGN_RIGHT);
            }
            document.Add(table);
        }
        if (model.SlipStandardCoverages.Count > 0)
        {
            Heading("4. STANDARD COVERAGES");
            var table = Table([0.6f, 7.4f]); Header(table, "S.No.", "Coverage");
            for (var i = 0; i < model.SlipStandardCoverages.Count; i++) { Cell(table, (i + 1).ToString(), normal, null, Element.ALIGN_CENTER); Cell(table, model.SlipStandardCoverages[i].Name, normal); }
            document.Add(table);
        }
        if (model.SlipAdditionalCoverages.Count > 0)
        {
            Heading("5. ADDITIONAL COVERAGES");
            var table = Table([4f, 4f]); Header(table, "Coverage", "Value");
            foreach (var coverage in model.SlipAdditionalCoverages) { Cell(table, coverage.Name, normal); Cell(table, coverage.Value, normal); }
            document.Add(table);
        }
        if (model.Clauses.Count > 0)
        {
            Heading("6. CLAUSES");
            var table = Table([0.6f, 7.4f]); Header(table, "S.No.", "Clause");
            for (var i = 0; i < model.Clauses.Count; i++) { Cell(table, (i + 1).ToString(), normal, null, Element.ALIGN_CENTER); Cell(table, model.Clauses[i], normal); }
            document.Add(table);
        }
        if (!string.IsNullOrWhiteSpace(model.SpecialConditions)) { Heading("7. SPECIAL CONDITIONS"); document.Add(new Paragraph(model.SpecialConditions, normal)); }
        if (!string.IsNullOrWhiteSpace(model.ExcessDeductible) || model.SlipConditions.Count > 0 || !string.IsNullOrWhiteSpace(model.Notes))
        {
            Heading("8. NOTES");
            var table = Table([2.4f, 5.6f]);
            if (!string.IsNullOrWhiteSpace(model.ExcessDeductible)) { Cell(table, "Excess/Deductible", bold, pale); Cell(table, model.ExcessDeductible, normal); }
            foreach (var (condition, index) in model.SlipConditions.Select((value, index) => (value, index))) { Cell(table, index == 0 ? "Condition/Warranty/Exclusion" : "", bold, pale); Cell(table, $"{index + 1}. {condition}", normal); }
            if (!string.IsNullOrWhiteSpace(model.Notes)) { Cell(table, "Notes", bold, pale); Cell(table, model.Notes, normal); }
            document.Add(table);
        }
        if (model.ExtraDescriptions.Count > 0)
        {
            Heading("9. EXTRA DESCRIPTIONS");
            var table = Table([6f, 2f]); Header(table, "Description", "Amount (₹)");
            foreach (var item in model.ExtraDescriptions) { Cell(table, item.Description, normal); Cell(table, Money(item.Amount), normal, null, Element.ALIGN_RIGHT); }
            document.Add(table);
        }
        document.Close();
        return stream.ToArray();
    }

    private static decimal[] LocationAmounts(BsusBlusLocationViewModel location) =>
    [location.BuildingAmount, location.PlantAndMachineryAmount, location.StockAndProcessAmount, location.FurnitureAmount, location.OtherContentsAmount, location.TotalSumInsured, location.PayablePremium];

    private static void AppendWordAnnexRow(StringBuilder output, int serial, string name, decimal[] amounts, decimal[] totals, Func<string?, string> encode)
    {
        output.Append("<tr><td>").Append(serial).Append("</td><td>").Append(encode(name)).Append("</td>");
        foreach (var amount in amounts) { output.Append("<td class='num'>").Append(Money(amount)).Append("</td>"); }
        output.Append("</tr>");
        for (var i = 0; i < amounts.Length; i++) totals[i] += amounts[i];
    }

    private static void AddPdfAnnexRow(PdfPTable table, int serial, string name, decimal[] amounts, decimal[] totals,
        Action<PdfPTable, string, PdfFont, BaseColor?, int, int> addCell, PdfFont font)
    {
        addCell(table, serial.ToString(), font, null, Element.ALIGN_CENTER, 1);
        addCell(table, name, font, null, Element.ALIGN_LEFT, 1);
        foreach (var amount in amounts)
        {
            addCell(table, Money(amount), font, null, Element.ALIGN_RIGHT, 1);
        }
        for (var i = 0; i < amounts.Length; i++) totals[i] += amounts[i];
    }

    private static string FormatDate(string? value) => DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
        ? date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
        : "";

    private static void Setup(ExcelWorksheet worksheet)
    {
        worksheet.View.ShowGridLines = false;
        worksheet.Cells.Style.Font.Name = "Arial";
        worksheet.Cells.Style.Font.Size = 10;
        worksheet.Cells.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
        worksheet.PrinterSettings.Orientation = eOrientation.Landscape;
        worksheet.PrinterSettings.FitToPage = true;
        worksheet.PrinterSettings.FitToWidth = 1;
        worksheet.PrinterSettings.FitToHeight = 0;
    }

    private static void Title(ExcelWorksheet worksheet, int row, int columns, string title, ExcelHorizontalAlignment alignment = ExcelHorizontalAlignment.Center)
    {
        worksheet.Cells[row, 1, row, columns].Merge = true;
        worksheet.Cells[row, 1].Value = title;
        var range = worksheet.Cells[row, 1, row, columns];
        range.Style.Fill.PatternType = ExcelFillStyle.Solid;
        range.Style.Fill.BackgroundColor.SetColor(PaleBlue);
        range.Style.Font.Bold = true;
        range.Style.Font.Size = 12;
        range.Style.HorizontalAlignment = alignment;
        Box(range);
        worksheet.Row(row).Height = 24;
    }

    private static void Header(ExcelWorksheet worksheet, int row, params string[] values) => Header(worksheet, row, true, values);

    private static void Header(ExcelWorksheet worksheet, int row, bool fill, params string[] values)
    {
        for (var column = 1; column <= values.Length; column++) worksheet.Cells[row, column].Value = values[column - 1];
        var range = worksheet.Cells[row, 1, row, values.Length];
        range.Style.Font.Bold = true;
        range.Style.WrapText = true;
        range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        if (fill)
        {
            range.Style.Fill.PatternType = ExcelFillStyle.Solid;
            range.Style.Fill.BackgroundColor.SetColor(PaleBlue);
        }
        Box(range);
        worksheet.Row(row).Height = 30;
    }

    private static void Section(ExcelWorksheet worksheet, int row, string label, int serial)
    {
        worksheet.Cells[row, 1].Value = serial;
        worksheet.Cells[row, 2, row, 3].Merge = true;
        worksheet.Cells[row, 2].Value = label;
        var range = worksheet.Cells[row, 1, row, 3];
        range.Style.Fill.PatternType = ExcelFillStyle.Solid;
        range.Style.Fill.BackgroundColor.SetColor(PaleBlue);
        range.Style.Font.Bold = true;
        Box(range);
        worksheet.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
    }

    private static void ClauseRow(ExcelWorksheet worksheet, int row, string clause)
    {
        worksheet.Cells[row, 1].Value = "";
        worksheet.Cells[row, 2, row, 3].Merge = true;
        worksheet.Cells[row, 2].Value = clause;
        var range = worksheet.Cells[row, 1, row, 3];
        range.Style.WrapText = true;
        range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
        range.Style.VerticalAlignment = ExcelVerticalAlignment.Top;
        Box(range);
        worksheet.Row(row).Height = RowHeight(clause, 98);
    }

    private static void AddonHeaderRow(ExcelWorksheet worksheet, int row, int serial)
    {
        worksheet.Cells[row, 1].Value = serial;
        worksheet.Cells[row, 2].Value = "ADD ON COVER:";
        worksheet.Cells[row, 3].Value = "Values";
        var range = worksheet.Cells[row, 1, row, 3];
        range.Style.Fill.PatternType = ExcelFillStyle.Solid;
        range.Style.Fill.BackgroundColor.SetColor(PaleBlue);
        range.Style.Font.Bold = true;
        Box(range);
        worksheet.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
    }

    private static void DataRow(ExcelWorksheet worksheet, int row, object? serial, string label, string value)
    {
        worksheet.Cells[row, 1].Value = serial;
        worksheet.Cells[row, 2].Value = label;
        worksheet.Cells[row, 3].Value = value;
        var range = worksheet.Cells[row, 1, row, 3];
        Box(range);
        range.Style.WrapText = true;
        worksheet.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        worksheet.Cells[row, 2].Style.Font.Bold = true;
        worksheet.Row(row).Height = RowHeight(label, 38, value, 60);
    }

    private static void CoverageRow(ExcelWorksheet worksheet, int row, int serial, string name)
    {
        worksheet.Cells[row, 1].Value = serial;
        worksheet.Cells[row, 2, row, 3].Merge = true;
        worksheet.Cells[row, 2].Value = name;
        var range = worksheet.Cells[row, 1, row, 3];
        Box(range);
        range.Style.WrapText = true;
        worksheet.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        worksheet.Cells[row, 2].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
        worksheet.Row(row).Height = RowHeight(name, 95);
    }

    private static void WriteClaimTotal(ExcelWorksheet worksheet, int row, decimal premium, decimal incurred)
    {
        worksheet.Cells[row, 1].Value = "TOTAL";
        worksheet.Cells[row, 2].Value = premium;
        worksheet.Cells[row, 3].Value = incurred;
        worksheet.Cells[row, 4].Value = premium == 0 ? 0 : incurred / premium;
        Total(worksheet.Cells[row, 1, row, 4]);
        worksheet.Cells[row, 2, row, 3].Style.Numberformat.Format = "#,##0.000";
        worksheet.Cells[row, 4].Style.Numberformat.Format = "0.00%";
        worksheet.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        worksheet.Cells[row, 2, row, 4].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
    }

    private static double RowHeight(string first, int firstColumnWidth, string second = "", int secondColumnWidth = int.MaxValue)
        => Math.Max(18, 15 * Math.Max(WrappedLineCount(first, firstColumnWidth), WrappedLineCount(second, secondColumnWidth)));

    private static int WrappedLineCount(string? text, int charactersPerLine)
    {
        if (string.IsNullOrEmpty(text)) return 1;
        return text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
            .Sum(paragraph => Math.Max(1, (int)Math.Ceiling(paragraph.Length / (double)charactersPerLine)));
    }

    private static void AnnexDataRow(ExcelWorksheet worksheet, int row, int serial, string name, decimal[] amounts)
    {
        worksheet.Cells[row, 1].Value = serial;
        worksheet.Cells[row, 2].Value = name;
        for (var col = 0; col < amounts.Length; col++) worksheet.Cells[row, col + 3].Value = amounts[col];
        Box(worksheet.Cells[row, 1, row, 9]);
        worksheet.Cells[row, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
        worksheet.Cells[row, 2].Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
        worksheet.Cells[row, 3, row, 9].Style.Numberformat.Format = "#,##0.00";
    }

    private static void Total(ExcelRange range)
    {
        range.Style.Font.Bold = true;
        range.Style.Fill.PatternType = ExcelFillStyle.Solid;
        range.Style.Fill.BackgroundColor.SetColor(PaleBlue);
        Box(range);
    }

    private static void Box(ExcelRange range)
    {
        var border = range.Style.Border;
        border.Top.Style = border.Bottom.Style = border.Left.Style = border.Right.Style = ExcelBorderStyle.Thin;
        border.Top.Color.SetColor(DrawingColor.Black);
        border.Bottom.Color.SetColor(DrawingColor.Black);
        border.Left.Color.SetColor(DrawingColor.Black);
        border.Right.Color.SetColor(DrawingColor.Black);
    }

    private static void Finish(ExcelWorksheet worksheet)
    {
        if (worksheet.Dimension == null) return;
        worksheet.Cells[worksheet.Dimension.Address].Style.VerticalAlignment = ExcelVerticalAlignment.Center;
        worksheet.PrinterSettings.PrintArea = worksheet.Cells[worksheet.Dimension.Address];
    }
}
