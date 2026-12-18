using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security;
using System.Text;
using IAR.MVC10.Models.BSUSBLUS;

namespace IAR.MVC10.Services.BSUSBLUS;

/// <summary>One titled table. Widths are percentages (total 100). HasHeader = first row is a column header.</summary>
public sealed record SlipSection(string Title, int[] Widths, List<string[]> Rows, bool HasHeader = false);

/// <summary>Builds the slip once and renders it as xlsx, Word or PDF. No NuGet packages required.</summary>
public static class BsusBlusSlipDocument
{
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
    private static string Money(decimal v) => Math.Round(v, 0, MidpointRounding.AwayFromZero).ToString("N0", India);
    private static string Date(string? v) => DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";
    private static string Dash(string? v) => string.IsNullOrWhiteSpace(v) ? "-" : v.Trim();

    public static IReadOnlyList<SlipSection> Sections(BsusBlusQuotationViewModel m)
    {
        var blus = m.PolicyType == "BLUS";
        var code = blus ? "BLUS" : "BSUS";
        var list = new List<SlipSection>();
        void Add(string title, int[] widths, IEnumerable<string[]> rows, bool header = false)
        {
            var data = rows.ToList();
            if (data.Count > (header ? 1 : 0)) list.Add(new(title, widths, data, header));
        }
        IEnumerable<string[]> Numbered(IEnumerable<string> items) => items.Select((x, i) => new[] { (i + 1).ToString(), x });

        var addresses = string.Join("\n", m.Locations.Select(x => x.Address).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());
        var period = string.Join(" to ", new[] { Date(m.InceptionDate), Date(m.ExpiryDate) }.Where(x => x != ""));
        var rfq = new List<string[]>
        {
            new[] { "Quote Number", Dash(m.UniqueNumber) },
            new[] { "Name of Insured", Dash(m.InsuredName) },
            new[] { "Correspondence Address", Dash(m.InsuredAddress) },
            new[] { "Location Address", Dash(addresses == "" ? m.InsuredAddress : addresses) },
            new[] { "Occupancy", Dash(m.Occupancy) },
            new[] { "Policy Period", Dash(period) },
            new[] { "Previous Policy No.", Dash(m.PreviousPolicyNumber) },
            new[] { "Previous Policy Date", Dash(Date(m.PreviousPolicyDate)) }
        };
        if (!string.IsNullOrWhiteSpace(m.SubjectMatterInsured)) rfq.Add(["Subject Matter Insured", m.SubjectMatterInsured]);
        rfq.Add(["Coverage", Dash(m.Coverage)]);
        var locationSumInsured = m.Locations.Sum(x => x.TotalSumInsured);
        var totalSumInsured = locationSumInsured > 0 ? locationSumInsured : m.TotalSumInsured;
        rfq.Add(["Sum Insured (Bifurcation in Annexure 1)", Money(totalSumInsured)]);
        Add("RFQ - " + (blus ? "BHARAT LAGHU UDYAM SURAKSHA POLICY (BLUS)" : "BHARAT SOOKSHMA UDYAM SURAKSHA POLICY (BSUS)"), [30, 70], rfq);

        if (m.Locations.Count > 0)
        {
            var rows = new List<string[]> { new[] { "Sr.", "Location / Company", "Building", "Plant & Machinery", "Stock", "Furniture", "Other Contents", "Total Sum Insured", "Premium Payable" } };
            string[] Amounts(IEnumerable<BsusBlusLocationViewModel> x) =>
            [
                Money(x.Sum(l => l.BuildingAmount)), Money(x.Sum(l => l.PlantAndMachineryAmount)), Money(x.Sum(l => l.StockAndProcessAmount)),
                Money(x.Sum(l => l.FurnitureAmount)), Money(x.Sum(l => l.OtherContentsAmount)), Money(x.Sum(l => l.TotalSumInsured)), Money(x.Sum(l => l.PayablePremium))
            ];
            var i = 0;
            foreach (var l in m.Locations)
            {
                var name = new[] { l.InsuredName, l.ListedEntity, l.CompanyCode, m.InsuredName }.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
                rows.Add([(++i).ToString(), Dash(name), .. Amounts([l])]);
            }
            rows.Add(["", "TOTAL", .. Amounts(m.Locations)]);
            Add("ANNEXURE A - Location Wise Sum Insured (INR)", [5, 18, 11, 11, 11, 11, 11, 11, 11], rows, true);
        }

        foreach (var company in m.Claims.GroupBy(x => x.CompanyName))
            Add($"{code} CLAIM EXPERIENCE - {company.Key}", [25, 25, 25, 25],
                company.Select(x => new[] { x.Year, Money(x.PremiumBeforeGst), Money(x.IncurredClaims), x.ClaimsRatio.ToString("0.00") + "%" })
                    .Prepend(["Year", "Premium bef. GST", "Incurred Claims", "Claims Ratio"]), true);

        Add("STANDARD COVERAGES", [8, 92], Numbered(m.SlipStandardCoverages.Select(x => x.Name)));
        Add("ADDITIONAL COVERAGES", [65, 35], m.SlipAdditionalCoverages.Select(x => new[] { x.Name, x.Value }).Prepend(["Coverage", "Value"]), true);
        Add("CLAUSES", [8, 92], Numbered(m.Clauses));
        if (!string.IsNullOrWhiteSpace(m.SpecialConditions)) Add("SPECIAL CONDITIONS", [100], [[m.SpecialConditions]]);

        var notes = new List<string[]> { new[] { "Excess/Deductible", m.ExcessDeductible } };
        notes.AddRange(m.SlipConditions.Select((x, i) => new[] { i == 0 ? "Condition/Warranty/Exclusion" : "", $"{i + 1}. {x}" }));
        if (!string.IsNullOrWhiteSpace(m.Notes)) notes.Add(["Notes", m.Notes]);
        Add("NOTES", [30, 70], notes);
        return list;
    }

    // Amounts such as "12,50,000" are right aligned / stored as numbers
    private static bool IsAmount(string s) => decimal.TryParse(s, NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, India, out _) && (s.Contains(',') || s == "0" || s.Length < 4);

    // ---------------------------------------------------------------- Word
    public static byte[] Word(IReadOnlyList<SlipSection> sections)
    {
        static string H(string s) => WebUtility.HtmlEncode(s).Replace("\r", "").Replace("\n", "<br/>");
        var b = new StringBuilder("<html xmlns:o='urn:schemas-microsoft-com:office:office' xmlns:w='urn:schemas-microsoft-com:office:word'><head><meta charset='utf-8'><style>" +
            "@page S{size:841.9pt 595.3pt;mso-page-orientation:landscape;margin:36pt}div.S{page:S}body{font-family:Calibri,Arial;font-size:10pt}" +
            "table{width:100%;border-collapse:collapse;margin-bottom:12pt}td,th{border:1px solid #666;padding:4pt;vertical-align:top}th{background:#d9e2f3;text-align:left}" +
            "</style></head><body><div class='S'><h2 style='text-align:center'>Arron Insurance Brokers Pvt Ltd</h2>");
        foreach (var s in sections)
        {
            b.Append($"<table><tr><th colspan='{s.Widths.Length}' style='background:#1f4e79;color:#fff'>{H(s.Title)}</th></tr>");
            for (var r = 0; r < s.Rows.Count; r++)
            {
                var tag = s.HasHeader && r == 0 ? "th" : "td";
                b.Append("<tr>");
                for (var c = 0; c < s.Widths.Length; c++)
                    b.Append($"<{tag} width='{s.Widths[c]}%'{(c > 0 && IsAmount(s.Rows[r][c]) ? " align='right'" : "")}>{H(s.Rows[r][c])}</{tag}>");
                b.Append("</tr>");
            }
            b.Append("</table>");
        }
        b.Append("</div></body></html>");
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(b.ToString())];
    }

    // ---------------------------------------------------------------- Excel (.xlsx)
    public static byte[] Excel(IReadOnlyList<SlipSection> sections)
    {
        // 9 sheet columns, wide enough for the Annexure; smaller tables merge columns to fill the width
        int[] cols = [28, 30, 16, 18, 16, 16, 16, 18, 18];
        static string X(string s) => SecurityElement.Escape(new string(s.Where(c => c is '\t' or '\n' || c >= ' ').ToArray()));
        var rows = new StringBuilder();
        var merges = new List<string>();
        var row = 0;
        void Write(string[] values, int[] spans, int style, bool numbers)
        {
            row++;
            var cells = new StringBuilder();
            var col = 0;
            var lines = 1;
            for (var i = 0; i < values.Length; i++)
            {
                var width = cols.Skip(col).Take(spans[i]).Sum();
                lines = Math.Max(lines, values[i].Split('\n').Sum(x => 1 + x.Length / Math.Max(1, width - 2)));
                var amount = numbers && i > 0 && IsAmount(values[i]);
                for (var k = 0; k < spans[i]; k++)
                {
                    var at = $"{(char)('A' + col + k)}{row}";
                    if (k > 0) cells.Append($"<c r=\"{at}\" s=\"{style}\"/>");
                    else if (amount) cells.Append($"<c r=\"{at}\" s=\"4\"><v>{decimal.Parse(values[i], India).ToString(CultureInfo.InvariantCulture)}</v></c>");
                    else cells.Append($"<c r=\"{at}\" s=\"{style}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{X(values[i])}</t></is></c>");
                }
                if (spans[i] > 1) merges.Add($"{(char)('A' + col)}{row}:{(char)('A' + col + spans[i] - 1)}{row}");
                col += spans[i];
            }
            rows.Append($"<row r=\"{row}\" ht=\"{Math.Min(409, 16 * lines)}\" customHeight=\"1\">{cells}</row>");
        }
        Write(["Arron Insurance Brokers Pvt Ltd"], [9], 2, false);
        foreach (var s in sections)
        {
            row++;
            Write([s.Title], [9], 2, false);
            var spans = s.Widths.Length switch { 1 => new[] { 9 }, 2 => s.Widths[0] < 10 ? [1, 8] : s.Widths[0] > 50 ? [6, 3] : [1, 8], 4 => [1, 2, 3, 3], _ => Enumerable.Repeat(1, 9).ToArray() };
            for (var r = 0; r < s.Rows.Count; r++)
            {
                var header = s.HasHeader && r == 0;
                Write(s.Rows[r], spans, header ? 3 : 1, !header);
            }
        }

        const string ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", pkg = "http://schemas.openxmlformats.org/package/2006/relationships";
        var columns = string.Concat(cols.Select((w, i) => $"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{w}\" customWidth=\"1\"/>"));
        var mergeXml = $"<mergeCells count=\"{merges.Count}\">{string.Concat(merges.Select(x => $"<mergeCell ref=\"{x}\"/>"))}</mergeCells>";
        const string align = "<alignment vertical=\"top\" wrapText=\"1\"/>";
        var styles = $"<styleSheet xmlns=\"{ns}\"><numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"[&gt;=10000000]##\\,##\\,##\\,##0;[&gt;=100000]##\\,##\\,##0;##,##0\"/></numFmts><fonts count=\"3\"><font><sz val=\"10\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><color rgb=\"FFFFFFFF\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"10\"/><name val=\"Calibri\"/></font></fonts>" +
            "<fills count=\"4\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF1F4E79\"/></patternFill></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFD9E2F3\"/></patternFill></fill></fills>" +
            "<borders count=\"2\"><border/><border><left style=\"thin\"/><right style=\"thin\"/><top style=\"thin\"/><bottom style=\"thin\"/></border></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs><cellXfs count=\"5\"><xf/>" +
            $"<xf borderId=\"1\" applyAlignment=\"1\">{align}</xf><xf fontId=\"1\" fillId=\"2\" borderId=\"1\" applyAlignment=\"1\">{align}</xf><xf fontId=\"2\" fillId=\"3\" borderId=\"1\" applyAlignment=\"1\">{align}</xf>" +
            "<xf numFmtId=\"164\" borderId=\"1\" applyNumberFormat=\"1\" applyAlignment=\"1\"><alignment vertical=\"top\"/></xf></cellXfs></styleSheet>";

        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            void Part(string name, string xml)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                w.Write(xml);
            }
            Part("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
            Part("_rels/.rels", $"<Relationships xmlns=\"{pkg}\"><Relationship Id=\"rId1\" Type=\"{rel}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Part("xl/workbook.xml", $"<workbook xmlns=\"{ns}\" xmlns:r=\"{rel}\"><sheets><sheet name=\"Quote Slip\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Part("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{pkg}\"><Relationship Id=\"rId1\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"{rel}/styles\" Target=\"styles.xml\"/></Relationships>");
            Part("xl/styles.xml", styles);
            Part("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{ns}\"><sheetPr><pageSetUpPr fitToPage=\"1\"/></sheetPr><sheetFormatPr defaultRowHeight=\"15\"/><cols>{columns}</cols><sheetData>{rows}</sheetData>{mergeXml}<pageMargins left=\"0.3\" right=\"0.3\" top=\"0.4\" bottom=\"0.4\" header=\"0.2\" footer=\"0.2\"/><pageSetup paperSize=\"9\" orientation=\"landscape\" fitToHeight=\"0\"/></worksheet>");
        }
        return stream.ToArray();
    }

    // ---------------------------------------------------------------- PDF (A4 landscape, Helvetica)
    public static byte[] Pdf(IReadOnlyList<SlipSection> sections)
    {
        const double pageW = 842, pageH = 595, margin = 30, size = 8, line = 10.5;
        const double width = pageW - 2 * margin;
        var pages = new List<StringBuilder>();
        var page = new StringBuilder();
        double y = 0;
        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        void NewPage() { page = new StringBuilder("0.5 w\n"); pages.Add(page); y = pageH - margin; }
        static string Esc(string s)
        {
            s = s.Replace("₹", "Rs.").Replace('’', '\'').Replace('‘', '\'').Replace('“', '"').Replace('”', '"').Replace('–', '-').Replace('—', '-').Replace('\t', ' ');
            return new string(s.Select(c => c > 255 || c < ' ' ? '?' : c).ToArray()).Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        }
        // Approximate Helvetica width, slightly generous so text never leaves its cell
        static double CharW(char c) => "il.,;:'|!".Contains(c) ? .28 : "fjrt()-/ []I".Contains(c) ? .36 : "mwMW@%".Contains(c) ? .9 : char.IsUpper(c) ? .72 : .56;
        static List<string> Wrap(string text, double max)
        {
            var result = new List<string>();
            foreach (var paragraph in text.Replace("\r", "").Split('\n'))
            {
                var current = ""; double used = 0;
                foreach (var word in paragraph.Split(' '))
                {
                    var w = word.Sum(CharW) * size;
                    if (current != "" && used + CharW(' ') * size + w > max) { result.Add(current); current = ""; used = 0; }
                    if (current != "") { current += " "; used += CharW(' ') * size; }
                    foreach (var c in word)
                    {
                        if (used + CharW(c) * size > max && current != "") { result.Add(current); current = ""; used = 0; }
                        current += c; used += CharW(c) * size;
                    }
                }
                result.Add(current);
            }
            return result;
        }
        void Text(double x, double top, string s, bool bold, string color = "0 g")
            => page.Append($"{color} BT /{(bold ? "F2" : "F1")} {N(size)} Tf {N(x)} {N(top)} Td ({Esc(s)}) Tj ET\n");
        void Box(double x, double h, double w, string? fill)
        {
            if (fill != null) page.Append($"{fill} {N(x)} {N(y - h)} {N(w)} {N(h)} re f\n");
            page.Append($"0.4 G {N(x)} {N(y - h)} {N(w)} {N(h)} re S\n");
        }
        void Title(string title)
        {
            Box(margin, 17, width, "0.12 0.31 0.47 rg");
            Text(margin + 4, y - 11.5, title, true, "1 g");
            y -= 17;
        }

        NewPage();
        Title("Arron Insurance Brokers Pvt Ltd");
        foreach (var s in sections)
        {
            y -= 8;
            if (y < margin + 60) NewPage();
            Title(s.Title);
            var widths = s.Widths.Select(p => width * p / 100.0).ToArray();
            List<List<string>> Lines(string[] row) => row.Select((v, i) => Wrap(v, widths[i] - 8)).ToList();
            void Draw(List<List<string>> cells, int from, int count, bool header)
            {
                var h = count * line + 5;
                var x = margin;
                for (var c = 0; c < cells.Count; c++)
                {
                    Box(x, h, widths[c], header ? "0.85 0.89 0.95 rg" : null);
                    for (var i = 0; i < count && from + i < cells[c].Count; i++)
                        Text(x + 4, y - 10 - i * line, cells[c][from + i], header);
                    x += widths[c];
                }
                y -= h;
            }
            for (var r = 0; r < s.Rows.Count; r++)
            {
                var cells = Lines(s.Rows[r]);
                var total = cells.Max(c => c.Count);
                // A row taller than the page is split across pages
                for (var from = 0; from < total;)
                {
                    var fit = (int)((y - margin - 5) / line);
                    if (fit < Math.Min(total - from, 3))
                    {
                        NewPage();
                        if (s.HasHeader && r > 0) { var head = Lines(s.Rows[0]); Draw(head, 0, head.Max(c => c.Count), true); }
                        continue;
                    }
                    var count = Math.Min(fit, total - from);
                    Draw(cells, from, count, s.HasHeader && r == 0);
                    from += count;
                }
            }
        }

        var latin = Encoding.Latin1;
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(" ", pages.Select((_, i) => $"{5 + i * 2} 0 R"))}] >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"
        };
        for (var i = 0; i < pages.Count; i++)
        {
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(pageW)} {N(pageH)}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {6 + i * 2} 0 R >>");
            var content = pages[i].ToString();
            objects.Add($"<< /Length {latin.GetByteCount(content)} >>\nstream\n{content}endstream");
        }
        var output = new MemoryStream();
        void Put(string s) => output.Write(latin.GetBytes(s));
        Put("%PDF-1.4\n");
        var offsets = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(output.Position);
            Put($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = output.Position;
        Put($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) Put($"{o:D10} 00000 n \n");
        Put($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF");
        return output.ToArray();
    }
}
