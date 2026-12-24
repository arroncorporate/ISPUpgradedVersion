using System.Data;
using System.Globalization;
using Dapper;
using IAR.MVC10.Models.Utilities;
using Microsoft.Data.SqlClient;

namespace IAR.MVC10.Repositories.Utilities;

public sealed class UtilitiesIndustrialPrintPolicyRepository : IUtilitiesIndustrialPrintPolicyRepository
{

    private readonly IConfiguration _configuration;
    private const string DbSchema = "C358413_imguru";

    public UtilitiesIndustrialPrintPolicyRepository(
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

        var row = (await db.QueryAsync(
            new CommandDefinition($"EXEC [{DbSchema}].[sp_get_Utilities_Industrial_Quotation_forPrint] @p0, @p1",
                new { p0 = quoteId, p1 = quotationId }, commandTimeout: 90, cancellationToken: ct))).FirstOrDefault();
        if (row is null) return null;

        var data = ToDictionary(row);
        string insuredName = S(data, "util_InsuredName");
        var model = new UtilitiesIndustrialPrintPolicyViewModel
        {
            QuoteId = quoteId,
            QuotationId = quotationId,
            ProductId = productId,
            UniqueNumber = S(data, "UniqueNumber", "util_UniqueNumber", "Unique_Number"),
            ProductName = productId > 0 ? $"Utilities - Industrial" : "Utilities - Industrial",
            InsuredName = insuredName,
            InsuredAddress = S(data, "util_Address"),
            PolicyPeriod = $"{Date(data, "util_InceptionDate")} to {Date(data, "util_ExpirtyDate")}",
            Occupancy = S(data, "util_Occupancy"),
            PreviousPolicyNumber = S(data, "util_previous_policy"),
            PreviousPolicyDate = Date(data, "util_previous_policy_Date"),
            LocationAddress = S(data, "util_locationAddress"),
            OtherDetails = S(data, "OtherDetail"),
            SubjectMatterInsured = S(data, "Subject_Matter_Insured"),
            Coverage = S(data, "Coverage"),
            SpecialConditions = S(data, "SpecialConditions"),
            Notes = S(data, "Notes"),
            TotalSumInsured = D(data, "util_TotalSumInsured"),
            BuildingAmount = D(data, "util_Building_amount"),
            BuildingDescription = S(data, "util_Building_desc"),
            OtherContentsAmount = D(data, "util_OtherContents_amount"),
            OtherContentsDescription = S(data, "util_OtherContents"),
            BasicPremium = D(data, "util_AfterDiscount_premium", "util_Risk_premium"),
            EarthquakePremium = D(data, "util_Earthquake_Premium"),
            StfiPremium = D(data, "util_Stfi_premium"),
            FlopPremium = D(data, "util_flop_premium"),
            NetPremium = D(data, "util_NetPremium"),
            GrossPremium = D(data, "util_GrossPremium"),
            GstRate = D(data, "util_ServiceTax_rate", fallback: 18m),
            GstAmount = D(data, "util_ServiceTax"),
            PayablePremium = D(data, "util_PayablePremium")
        };

        // Same client-master lookup used by Utilities_Industrial_print_policy.aspx.cs.
        if (locationId > 0 && !string.IsNullOrWhiteSpace(insuredName))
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

        // Same stored procedures referenced by the legacy print page.
        var addons = await db.QueryAsync(new CommandDefinition(
            $"EXEC [{DbSchema}].[sp_get_Utilities_Industrial_Quotation_Addons_forPrint] @p0",
            new { p0 = quotationId }, commandTimeout: 60, cancellationToken: ct));
        model.Addons = addons.Select(x =>
        {
            var d = ToDictionary(x);
            return new UtilitiesPrintPolicyAddonViewModel
            {
                Name = S(d, "fire_AddonName", "util_AddonName", "AddonName"),
                Value = S(d, "util_Addon", "util_Addon_Value", "AddonValue")
            };
        }).ToList();

        //var extras = await db.QueryAsync(new CommandDefinition(
        //    $"EXEC [{DbSchema}].[sp_getAll_IAR_Quotation_Extra_Description_master_byQuoteId] @p0",
        //    new { p0 = quoteId }, commandTimeout: 60, cancellationToken: ct));
        //model.ExtraDescriptions = extras.Select(x => S(ToDictionary(x), "IAR_ExtraDesc"))
        //    .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();

        // Location-wise values are read from the same table used by the Utilities calculator.
        var locations = await db.QueryAsync(new CommandDefinition(
            $"SELECT * FROM [{DbSchema}].[Utilities_Industrial_Insured_Details_Location_Wise] WHERE util_QuoteId=@quoteId AND util_QuotationId=@quotationId ORDER BY util_Location_Wise_ID",
            new { quoteId, quotationId }, commandTimeout: 60, cancellationToken: ct));
        model.Locations = locations.Select(ToDictionary).ToList();
        if (model.TotalSumInsured == 0m)
        {
            model.TotalSumInsured = model.Locations.Sum(x => D(x, "util_TotalSumInsured", "TotalSumInsured"));
        }

        // Deductibles: same table as Non-Industrial, saved by the Utilities calculator.
        model.Deductibles = (await db.QueryAsync<UtilitiesPrintPolicyDeductibleViewModel>(new CommandDefinition(
            $"SELECT ISNULL(Deductible,'') AS Deductible, ISNULL(Deductible_Value,'') AS DeductibleValue FROM [{DbSchema}].[Fire_Deductible_Data] WHERE QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module ORDER BY DeductibleID",
            new { quoteId, quotationId, module = "Utilities" }, commandTimeout: 60, cancellationToken: ct))).ToList();

        // Claim experience: use QuotationId as the primary key. Older saved rows
        // may have only QuoteId populated, so fall back to QuoteId when no rows exist.
        // Support both identifiers because legacy Utilities claim rows may be keyed
        // by QuoteId while newer rows are keyed by QuotationId.
        var claimRows = (await db.QueryAsync(
            new CommandDefinition(
                $@"SELECT Utilities_Claim_Exp_Id, QuoteId, QuotationId,
                          Company_Name, [Year], Line_of_Business, Premium_bef_GST,
                          Claim_Paid, Claim_Outstanding, Incurred_Claims,
                          Claims_Ratio, Remarks
                   FROM [{DbSchema}].[Utilities_Claim_Exp]
                   WHERE QuotationId = @quotationId OR QuoteId = @quoteId
                   ORDER BY Company_Name, [Year], Utilities_Claim_Exp_Id",
                new { quoteId, quotationId }, commandTimeout: 60, cancellationToken: ct))).ToList();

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

        // util_Clauses stores selected clause IDs (for example "21,22,23,24").
        // Resolve those IDs to descriptions from the clause master table.
        string clauses = S(data, "util_Clauses");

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
            var resolved = await ResolveClauseNamesAsync(db, clauseTokens, ct);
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

        //var metadata = await db.QueryAsync(new CommandDefinition(
        //    $@"SELECT TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME
        //       FROM [{DbSchema}].INFORMATION_SCHEMA.COLUMNS
        //       WHERE TABLE_NAME LIKE '%Clause%'
        //         AND (COLUMN_NAME LIKE '%Id%' OR COLUMN_NAME LIKE '%Name%'
        //              OR COLUMN_NAME LIKE '%Desc%' OR COLUMN_NAME LIKE '%Value%')
        //       ORDER BY CASE WHEN TABLE_NAME LIKE '%Utilities%' THEN 0
        //                     WHEN TABLE_NAME LIKE '%Fire%' THEN 1 ELSE 2 END,
        //                TABLE_NAME, ORDINAL_POSITION",
        //    cancellationToken: ct)); arron


        var metadata = await db.QueryAsync(new CommandDefinition(
            @"SELECT TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME
      FROM INFORMATION_SCHEMA.COLUMNS
      WHERE TABLE_SCHEMA = @schema
        AND TABLE_NAME LIKE '%Clause%'
        AND (
            COLUMN_NAME LIKE '%Id%'
            OR COLUMN_NAME LIKE '%Name%'
            OR COLUMN_NAME LIKE '%Desc%'
            OR COLUMN_NAME LIKE '%Value%'
        )
      ORDER BY
        CASE
            WHEN TABLE_NAME LIKE '%Utilities%' THEN 0
            WHEN TABLE_NAME LIKE '%Fire%' THEN 1
            ELSE 2
        END,
        TABLE_NAME,
        ORDINAL_POSITION",
            new { schema = DbSchema },
            commandTimeout: 30,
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
            catch (SqlException)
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
