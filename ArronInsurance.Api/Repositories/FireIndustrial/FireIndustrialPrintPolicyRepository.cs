using System.Data;
using System.Globalization;
using Dapper;
using IAR.MVC10.Models.Utilities;
using Microsoft.Data.SqlClient;

namespace IAR.MVC10.Repositories.FireIndustrial;

public sealed class FireIndustrialPrintPolicyRepository : IFireIndustrialPrintPolicyRepository
{

    private readonly IConfiguration _configuration;
    private const string DbSchema = "C358413_imguru";

    public FireIndustrialPrintPolicyRepository(
        IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private SqlConnection CreateConnection()
    {
        var connectionString =
            _configuration.GetConnectionString("InsuranceDb")
            ?? _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Connection string 'InsuranceDb' or 'DefaultConnection' is missing from appsettings.json.");

        return new SqlConnection(connectionString);
    }

    public async Task<UtilitiesIndustrialPrintPolicyViewModel?> GetAsync(long quoteId, long quotationId, int productId, int locationId, CancellationToken ct)
    {
        await using var db = CreateConnection();
        await db.OpenAsync(ct);

        object? row = null;
        try
        {
            row = (await db.QueryAsync(
                new CommandDefinition($"EXEC [{DbSchema}].[sp_get_Fire_Industrial_Quotation_forPrint] @p0, @p1",
                    new { p0 = quoteId, p1 = quotationId }, commandTimeout: 90, cancellationToken: ct))).FirstOrDefault();
        }
        catch (Exception)
        {
            // If the legacy print SP is unavailable or has a different parameter
            // signature, use the same Fire Industrial tables written by SaveAsync.
        }

        // The saved header/detail tables are the source of truth; the legacy print SP only fills columns they lack.
        var data = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var detail = (await db.QueryAsync(new CommandDefinition(
            $@"SELECT TOP (1) * FROM [{DbSchema}].[Fire_Industrial_Quotation_master]
               WHERE fk_fire_QuoteId=@quoteId AND fire_QuotationId=@quotationId",
            new { quoteId, quotationId }, commandTimeout: 60, cancellationToken: ct))).FirstOrDefault();
        if (detail is null && row is null) return null;

        var header = (await db.QueryAsync(new CommandDefinition(
            $@"SELECT TOP (1) * FROM [{DbSchema}].[Fire_Industrial_QuotationHeader_Master]
               WHERE fire_QuoteId=@quoteId",
            new { quoteId }, commandTimeout: 60, cancellationToken: ct))).FirstOrDefault();

        if (header is not null)
            foreach (var pair in ToDictionary((object)header))
                data[pair.Key] = pair.Value;
        if (detail is not null)
            foreach (var pair in ToDictionary((object)detail))
                data[pair.Key] = pair.Value;
        if (row is not null)
            foreach (var pair in ToDictionary(row))
                if (!data.TryGetValue(pair.Key, out var existing) || existing is null || (existing is string es && es.Length == 0))
                    data[pair.Key] = pair.Value;
        string insuredName = S(data, "fire_InsuredName");
        var model = new UtilitiesIndustrialPrintPolicyViewModel
        {
            QuoteId = quoteId,
            QuotationId = quotationId,
            ProductId = productId,
            UniqueNumber = S(data, "UniqueNumber", "util_UniqueNumber", "Unique_Number"),
            ProductName = "FIRE INDUSTRIAL",
            InsuredName = insuredName,
            InsuredAddress = S(data, "fire_Address"),
            PolicyPeriod = $"{Date(data, "fire_InceptionDate")} to {Date(data, "fire_ExpirtyDate")}",
            Occupancy = S(data, "fire_Occupancy"),
            PreviousPolicyNumber = S(data, "fire_previous_policy"),
            PreviousPolicyDate = Date(data, "fire_previous_policy_Date"),
            LocationAddress = S(data, "fire_locationAddress", "Address"),
            OtherDetails = S(data, "OtherDetail", "fire_OtherDetail"),
            SubjectMatterInsured = S(data, "Subject_Matter_Insured"),
            Coverage = S(data, "Coverage"),
            SpecialConditions = S(data, "SpecialConditions"),
            Notes = S(data, "Notes"),
            TotalSumInsured = D(data, "fire_TotalSumInsured"),
            BuildingAmount = D(data, "fire_Building_amount"),
            BuildingDescription = S(data, "fire_Building_desc"),
            PlantAndMachineryAmount = D(data, "fire_PlantAndMachinery_amount"),
            PlantAndMachineryDescription = S(data, "fire_PlantAndMachinery_desc"),
            StockAndProcessAmount = D(data, "fire_StockAndPocess_amount"),
            StockAndProcessDescription = S(data, "fire_StockAndPocess_desc"),
            FurnitureAmount = D(data, "fire_Furniture_amount"),
            FurnitureDescription = S(data, "fire_Furniture_desc"),
            OtherContentsAmount = D(data, "fire_OtherContents_amount"),
            OtherContentsDescription = S(data, "fire_OtherContents"),
            BasicPremium = D(data, "fire_AfterDiscount_premium", "fire_Risk_premium"),
            EarthquakePremium = D(data, "fire_Earthquake_Premium"),
            StfiPremium = D(data, "fire_Stfi_premium"),
            FlopPremium = D(data, "fire_flop_premium"),
            NetPremium = D(data, "fire_NetPremium"),
            GrossPremium = D(data, "fire_GrossPremium"),
            GstRate = D(data, "fire_ServiceTax_rate", fallback: 18m),
            GstAmount = D(data, "fire_ServiceTax"),
            PayablePremium = D(data, "fire_PayablePremium")
        };

        // Same client-master lookup used by Utilities_Industrial_print_policy.aspx.cs.
        if (locationId > 0 && !string.IsNullOrWhiteSpace(insuredName))
        {
            try
            {
                var clients = await db.QueryAsync(new CommandDefinition(
                    $"EXEC [{DbSchema}].[SP_Get_Premium_Registration_Master_ClientDetail_ByLocation] @p0, @p1",
                    new { p0 = locationId, p1 = insuredName }, commandTimeout: 60, cancellationToken: ct));
                model.ClientDetails = clients.Select(ToDictionary).ToList();
                if (model.ClientDetails.Count > 0)
                {
                    var client = model.ClientDetails[0];
                    model.InsuredName = First(client, "ClientName", "Client_Name") ?? model.InsuredName;
                    model.InsuredAddress = First(client, "ClientAddress", "Client_Address") ?? model.InsuredAddress;
                    model.GstNumber = First(client, "ClientGSTNo", "GSTNo", "ClientGST") ?? "";
                }
            }
            catch (Exception)
            {
                // The print slip can still be generated from the saved quotation
                // when the optional client-master lookup is unavailable.
            }
        }

        // Add-ons saved with the quotation (Fire_Industrial_Quotation_Addon_master); names come from the add-on master.
        try
        {
            var savedAddons = (await db.QueryAsync(new CommandDefinition(
                $"SELECT * FROM [{DbSchema}].[Fire_Industrial_Quotation_Addon_master] WHERE fire_Quotationid=@quotationId ORDER BY fire_QuoteAddonId",
                new { quotationId }, commandTimeout: 60, cancellationToken: ct))).Select(x => ToDictionary((object)x)).ToList();
            if (savedAddons.Count > 0)
            {
                var addonNames = new Dictionary<long, string>();
                try
                {
                    foreach (var a in await db.QueryAsync(new CommandDefinition(
                        $"EXEC [{DbSchema}].[sp_getAll_Fire_Addon_Master]", commandTimeout: 60, cancellationToken: ct)))
                    {
                        var ad = ToDictionary((object)a);
                        if (long.TryParse(S(ad, "fire_AddonId"), out var aid)) addonNames[aid] = S(ad, "fire_AddonName");
                    }
                }
                catch (Exception) { /* names fall back to the id below */ }
                model.Addons = savedAddons.Select(d =>
                {
                    long.TryParse(S(d, "fire_AddonId"), out var aid);
                    var value = S(d, "fire_Addon_Value");
                    if (string.IsNullOrWhiteSpace(value) && D(d, "fire_Addon_Amount") != 0m)
                        value = D(d, "fire_Addon_Amount").ToString("0.##", CultureInfo.InvariantCulture);
                    return new UtilitiesPrintPolicyAddonViewModel
                    {
                        Name = addonNames.TryGetValue(aid, out var nm) && !string.IsNullOrWhiteSpace(nm) ? nm : $"Add-on {aid}",
                        Value = value
                    };
                }).ToList();
            }
            else
            {
                var legacy = await db.QueryAsync(new CommandDefinition(
                    $"EXEC [{DbSchema}].[sp_get_Fire_Industrial_Quotation_Addons_forPrint] @p0",
                    new { p0 = quotationId }, commandTimeout: 60, cancellationToken: ct));
                model.Addons = legacy.Select(x =>
                {
                    var d = ToDictionary((object)x);
                    return new UtilitiesPrintPolicyAddonViewModel
                    {
                        Name = S(d, "fire_AddonName", "fire_Addon_Name", "util_AddonName", "AddonName"),
                        Value = S(d, "fire_Addon_Value", "fire_Addon", "fire_Addon_Desc_Amt", "util_Addon", "util_Addon_Value", "AddonValue")
                    };
                }).ToList();
            }
        }
        catch (Exception)
        {
            // Add-on data is optional for rendering the rest of the slip.
            model.Addons = [];
        }

        // Deductibles saved on the Premium Calc page (Fire_Deductible_Data, Module_Name = Fire_Industrial).
        try
        {
            var dedRows = await db.QueryAsync(new CommandDefinition(
                $@"SELECT DeductibleID, ISNULL(Deductible,'') AS Deductible, ISNULL(Deductible_Value,'') AS Deductible_Value
                   FROM [{DbSchema}].[Fire_Deductible_Data]
                   WHERE QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name='Fire_Industrial'
                   ORDER BY DeductibleID",
                new { quoteId, quotationId }, commandTimeout: 60, cancellationToken: ct));
            model.Deductibles = dedRows.Select(x =>
            {
                var d = ToDictionary((object)x);
                return new UtilitiesPrintPolicyDeductibleViewModel { Deductible = S(d, "Deductible").Trim(), DeductibleValue = S(d, "Deductible_Value").Trim() };
            }).Where(x => x.Deductible.Length > 0 || x.DeductibleValue.Length > 0).ToList();
        }
        catch (Exception)
        {
            // Deductibles are optional for rendering the rest of the slip.
            model.Deductibles = [];
        }

        //var extras = await db.QueryAsync(new CommandDefinition(
        //    $"EXEC [{DbSchema}].[sp_getAll_IAR_Quotation_Extra_Description_master_byQuoteId] @p0",
        //    new { p0 = quoteId }, commandTimeout: 60, cancellationToken: ct));
        //model.ExtraDescriptions = extras.Select(x => S(ToDictionary(x), "IAR_ExtraDesc"))
        //    .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();

        // Location-wise values are read from the same table used by the Utilities calculator.
        try
        {
            var locations = await db.QueryAsync(new CommandDefinition(
                $@"SELECT * FROM [{DbSchema}].[Fire_Industrial_Quotation_master_location_wise]
                   WHERE fire_QuotationId=@quotationId
                   ORDER BY fire_Location_Wise_ID",
                new { quoteId, quotationId }, commandTimeout: 60, cancellationToken: ct));
            model.Locations = locations.Select(ToDictionary).ToList();
        }
        catch (Exception)
        {
            // Location annexure is optional; keep the main quotation values.
            model.Locations = [];
        }

        // Claim experience: use QuotationId as the primary key. Older saved rows
        // may have only QuoteId populated, so fall back to QuoteId when no rows exist.
        // Support both identifiers because legacy Utilities claim rows may be keyed
        // by QuoteId while newer rows are keyed by QuotationId.
        List<dynamic> claimRows = [];
        try
        {
            claimRows = (await db.QueryAsync(
                new CommandDefinition(
                    $@"SELECT Fire_Industrial_Claim_Exp_Id, QuoteId, QuotationId,
                              Company_Name, [Year], Line_of_Business, Premium_bef_GST,
                              Claim_Paid, Claim_Outstanding, Incurred_Claims,
                              Claims_Ratio, Remarks
                       FROM [{DbSchema}].[Fire_Industrial_Claim_Exp]
                       WHERE QuotationId = @quotationId OR QuoteId = @quoteId
                       ORDER BY Company_Name, [Year], Fire_Industrial_Claim_Exp_Id",
                    new { quoteId, quotationId }, commandTimeout: 60, cancellationToken: ct))).ToList();
        }
        catch (Exception)
        {
            // Keep the slip available if an older claim table has a different
            // optional column layout.
            claimRows = [];
        }

        foreach (var group in claimRows
            .GroupBy(x => S(ToDictionary((object)x), "Company_Name"))
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var company = new UtilitiesPrintPolicyClaimCompanyViewModel
            {
                CompanyName = group.Key
            };

            decimal totalPremium = 0m;
            decimal totalPaid = 0m;
            decimal totalOutstanding = 0m;
            decimal totalIncurred = 0m;

            foreach (var item in group)
            {
                var claim = ToDictionary((object)item);
                decimal premium = D(claim, "Premium_bef_GST");
                decimal paid = D(claim, "Claim_Paid");
                decimal outstanding = D(claim, "Claim_Outstanding");
                decimal incurred = D(claim, "Incurred_Claims");
                if (incurred == 0m && (paid != 0m || outstanding != 0m))
                    incurred = paid + outstanding;

                totalPremium += premium;
                totalPaid += paid;
                totalOutstanding += outstanding;
                totalIncurred += incurred;

                company.Rows.Add(new UtilitiesPrintPolicyClaimRowViewModel
                {
                    Year = S(claim, "Year"),
                    Premium = premium,
                    ClaimPaid = paid,
                    ClaimOutstanding = outstanding,
                    Incurred = incurred,
                    Ratio = Get(claim, "Claims_Ratio") is not null
                        ? D(claim, "Claims_Ratio")
                        : premium > 0m ? Math.Round(incurred / premium * 100m, 2) : 0m,
                    Remarks = S(claim, "Remarks")
                });
            }

            company.Rows.Add(new UtilitiesPrintPolicyClaimRowViewModel
            {
                Year = "TOTAL",
                Premium = totalPremium,
                ClaimPaid = totalPaid,
                ClaimOutstanding = totalOutstanding,
                Incurred = totalIncurred,
                Ratio = totalPremium > 0m
                    ? Math.Round(totalIncurred / totalPremium * 100m, 2)
                    : 0m,
                IsTotal = true
            });

            model.ClaimCompanies.Add(company);
        }

        if (claimRows.Count > 0)
        {
            var consolidated = new UtilitiesPrintPolicyClaimCompanyViewModel
            {
                CompanyName = "TOTAL (Consolidated)"
            };

            foreach (var yearGroup in claimRows
                .GroupBy(x => S(ToDictionary((object)x), "Year"))
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                decimal premium = 0m, paid = 0m, outstanding = 0m, incurred = 0m;
                foreach (var item in yearGroup)
                {
                    var claim = ToDictionary((object)item);
                    var rowPaid = D(claim, "Claim_Paid");
                    var rowOutstanding = D(claim, "Claim_Outstanding");
                    var rowIncurred = D(claim, "Incurred_Claims");
                    if (rowIncurred == 0m && (rowPaid != 0m || rowOutstanding != 0m))
                        rowIncurred = rowPaid + rowOutstanding;
                    premium += D(claim, "Premium_bef_GST");
                    paid += rowPaid;
                    outstanding += rowOutstanding;
                    incurred += rowIncurred;
                }

                consolidated.Rows.Add(new UtilitiesPrintPolicyClaimRowViewModel
                {
                    Year = yearGroup.Key,
                    Premium = premium,
                    ClaimPaid = paid,
                    ClaimOutstanding = outstanding,
                    Incurred = incurred,
                    Ratio = premium > 0m ? Math.Round(incurred / premium * 100m, 2) : 0m
                });
            }

            var allClaims = claimRows.Select(x => ToDictionary((object)x)).ToList();
            decimal allPremium = allClaims.Sum(x => D(x, "Premium_bef_GST"));
            decimal allPaid = allClaims.Sum(x => D(x, "Claim_Paid"));
            decimal allOutstanding = allClaims.Sum(x => D(x, "Claim_Outstanding"));
            decimal allIncurred = allClaims.Sum(x =>
            {
                var incurred = D(x, "Incurred_Claims");
                return incurred == 0m ? D(x, "Claim_Paid") + D(x, "Claim_Outstanding") : incurred;
            });

            consolidated.Rows.Add(new UtilitiesPrintPolicyClaimRowViewModel
            {
                Year = "TOTAL",
                Premium = allPremium,
                ClaimPaid = allPaid,
                ClaimOutstanding = allOutstanding,
                Incurred = allIncurred,
                Ratio = allPremium > 0m ? Math.Round(allIncurred / allPremium * 100m, 2) : 0m,
                IsTotal = true
            });
            model.ClaimCompanies.Add(consolidated);
        }

        // fire_Clauses stores selected clause IDs (for example "21,22,23,24").
        // Resolve those IDs to descriptions from the clause master table.
        string clauses = S(data, "fire_Clauses");

        var clauseTokens = clauses
            .Split(
                new[] { ',', ';', '|', '\n', '\r' },
                StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries
            )
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (clauseTokens.Count > 0)
        {
            Dictionary<string, string> resolved;
            try { resolved = await ResolveClauseNamesAsync(db, clauseTokens, ct); }
            catch (Exception) { resolved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }
            foreach (var token in clauseTokens)
            {
                model.Clauses.Add(new UtilitiesPrintPolicyLineViewModel
                {
                    Name = resolved.TryGetValue(token, out var displayName) ? displayName : token,
                    Value = ""
                });
            }
        }

        return model;
    }

    //private static Dictionary<string, object?> ToDictionary(object row)
    //{
    //    if (row is IDictionary<string, object?> generic) return new(generic, StringComparer.OrdinalIgnoreCase);
    //    if (row is IDictionary<string, object> dictionary) return dictionary.ToDictionary(x => x.Key, x => (object?)x.Value, StringComparer.OrdinalIgnoreCase);
    //    return row.GetType().GetProperties().ToDictionary(p => p.Name, p => p.GetValue(row), StringComparer.OrdinalIgnoreCase);
    //}



    private async Task<Dictionary<string, string>> ResolveClauseNamesAsync(
        SqlConnection db, IReadOnlyCollection<string> clauseTokens, CancellationToken ct)
    {
        var resolved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var ids = clauseTokens.Where(x => long.TryParse(x, out _)).ToArray();
        if (ids.Length == 0) return resolved;

        try
        {
            foreach (var c in await db.QueryAsync(new CommandDefinition(
                $"EXEC [{DbSchema}].[sp_getAll_fire_Clauses_master]", commandTimeout: 60, cancellationToken: ct)))
            {
                var cd = ToDictionary((object)c);
                var cid = S(cd, "fire_ClauseId"); var cname = S(cd, "fire_ClauseName");
                if (ids.Contains(cid) && !string.IsNullOrWhiteSpace(cname)) resolved[cid] = cname.Trim();
            }
            if (ids.All(id => resolved.ContainsKey(id))) return resolved;
        }
        catch (Exception) { /* fall back to the table search below */ }

        var metadata = await db.QueryAsync(new CommandDefinition(
            $@"SELECT TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME
               FROM [{DbSchema}].INFORMATION_SCHEMA.COLUMNS
               WHERE TABLE_NAME LIKE '%Clause%'
                 AND (COLUMN_NAME LIKE '%Id%' OR COLUMN_NAME LIKE '%Name%'
                      OR COLUMN_NAME LIKE '%Desc%' OR COLUMN_NAME LIKE '%Value%')
               ORDER BY CASE WHEN TABLE_NAME LIKE '%Utilities%' THEN 0
                             WHEN TABLE_NAME LIKE '%Fire%' THEN 1 ELSE 2 END,
                        TABLE_NAME, ORDINAL_POSITION",
            cancellationToken: ct));

        var metadataRows = metadata.Select(x => ToDictionary((object)x))
            .Select(d => new
            {
                Schema = S(d, "TABLE_SCHEMA"),
                Table = S(d, "TABLE_NAME"),
                Column = S(d, "COLUMN_NAME")
            }).ToList();

        var candidates = metadataRows
            .GroupBy(x => (x.Schema, x.Table))
            .Select(g => new
            {
                TABLE_SCHEMA = g.Key.Schema,
                TABLE_NAME = g.Key.Table,
                IdColumn = g.Select(x => x.Column).FirstOrDefault(c =>
                    c.Contains("Clause", StringComparison.OrdinalIgnoreCase) &&
                    c.Contains("Id", StringComparison.OrdinalIgnoreCase))
                    ?? g.Select(x => x.Column).FirstOrDefault(c =>
                        c.Equals("Id", StringComparison.OrdinalIgnoreCase)),
                NameColumn = g.Select(x => x.Column).FirstOrDefault(c =>
                    c.Contains("Name", StringComparison.OrdinalIgnoreCase))
                    ?? g.Select(x => x.Column).FirstOrDefault(c =>
                        c.Contains("Desc", StringComparison.OrdinalIgnoreCase))
                    ?? g.Select(x => x.Column).FirstOrDefault(c =>
                        c.Contains("Value", StringComparison.OrdinalIgnoreCase))
                    ?? g.Select(x => x.Column).FirstOrDefault(c =>
                        c.Equals("Description", StringComparison.OrdinalIgnoreCase))
                    ?? g.Select(x => x.Column).FirstOrDefault(c =>
                        c.Contains("Clause", StringComparison.OrdinalIgnoreCase) &&
                        !c.Contains("Id", StringComparison.OrdinalIgnoreCase))
            })
            .Where(x => !string.IsNullOrWhiteSpace(x.IdColumn) &&
                        !string.IsNullOrWhiteSpace(x.NameColumn))
            .ToList();

        foreach (var candidate in candidates)
        {
            static string Q(string value) => "[" + value.Replace("]", "]]") + "]";
            var sql = $@"SELECT CONVERT(nvarchar(200), {Q(candidate.IdColumn!)}) AS ClauseId,
                                CONVERT(nvarchar(max), {Q(candidate.NameColumn!)}) AS ClauseName
                         FROM {Q(candidate.TABLE_SCHEMA)}.{Q(candidate.TABLE_NAME)}
                         WHERE CONVERT(nvarchar(200), {Q(candidate.IdColumn!)}) IN @ids";
            try
            {
                var rows = await db.QueryAsync(new CommandDefinition(
                    sql, new { ids }, commandTimeout: 30, cancellationToken: ct));
                foreach (var row in rows)
                {
                    var item = ToDictionary((object)row);
                    var clauseId = S(item, "ClauseId");
                    var clauseName = S(item, "ClauseName");
                    if (!string.IsNullOrWhiteSpace(clauseId) &&
                        !string.IsNullOrWhiteSpace(clauseName))
                        resolved[clauseId] = clauseName.Trim();
                }

                if (ids.All(id => resolved.ContainsKey(id))) break;
            }
            catch (Exception)
            {
                // Continue when a similarly named table is not a compatible master.
            }
        }

        return resolved;
    }

    private static Dictionary<string, object?> ToDictionary(object row)
    {
        var result = new Dictionary<string, object?>(
            StringComparer.OrdinalIgnoreCase);

        if (row is IDictionary<string, object> dictionary)
        {
            foreach (var item in dictionary)
            {
                if (!result.ContainsKey(item.Key))
                {
                    result.Add(item.Key, item.Value);
                }
            }

            return result;
        }

        if (row is IDictionary<string, object?> nullableDictionary)
        {
            foreach (var item in nullableDictionary)
            {
                if (!result.ContainsKey(item.Key))
                {
                    result.Add(item.Key, item.Value);
                }
            }

            return result;
        }

        foreach (var property in row.GetType().GetProperties())
        {
            if (!result.ContainsKey(property.Name))
            {
                result.Add(property.Name, property.GetValue(row));
            }
        }

        return result;
    }

    private static object? Get(Dictionary<string, object?> d, params string[] names)
    { foreach (var n in names) if (d.TryGetValue(n, out var v) && v is not null && v != DBNull.Value) return v; return null; }
    private static string S(Dictionary<string, object?> d, params string[] names) => Convert.ToString(Get(d, names), CultureInfo.InvariantCulture) ?? "";
    private static string? First(Dictionary<string, object?> d, params string[] names) { var v = Get(d, names); return v is null ? null : Convert.ToString(v, CultureInfo.InvariantCulture); }
    private static decimal D(Dictionary<string, object?> d, string name, string? alternate = null, decimal fallback = 0m)
    { var v = Get(d, name, alternate ?? ""); return v is null ? fallback : decimal.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out var n) ? n : fallback; }
    private static string Date(Dictionary<string, object?> d, string name)
    { var v = Get(d, name); return v is DateTime dt && dt.Year > 1800 ? dt.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : DateTime.TryParse(Convert.ToString(v), out var parsed) && parsed.Year > 1800 ? parsed.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "N/A"; }
}
