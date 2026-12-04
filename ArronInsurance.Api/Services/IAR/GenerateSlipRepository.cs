using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using IAR.MVC10.Models.IAR;
using Microsoft.Data.SqlClient;

namespace IAR.MVC10.Services.IAR;

public sealed class GenerateSlipRepository : IGenerateSlipRepository
{
    private readonly IConfiguration _configuration;

    public GenerateSlipRepository(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private SqlConnection Connection =>
        new(
            _configuration.GetConnectionString("InsuranceDb")
            ?? _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Connection string 'InsuranceDb' or 'DefaultConnection' is required."));

    public async Task<IReadOnlyList<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>> SearchEmailRecipientsAsync(
        string searchTerm, CancellationToken ct)
    {
        searchTerm = (searchTerm ?? string.Empty).Trim();
        if (searchTerm.Length < 2)
            return Array.Empty<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>();

        await using var db = Connection;
        await db.OpenAsync(ct);

        var rows = await db.QueryAsync<dynamic>(new CommandDefinition(
            "dbo.SP_Search_EmailMaster",
            new { SearchTerm = searchTerm },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct));

        var result = new List<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>();
        foreach (var row in rows)
        {
            var d = AsDictionary(row);
            var email = GetString(d, "EmailAddress");
            if (string.IsNullOrWhiteSpace(email)) continue;
            result.Add(new ArronInsurance.Api.Models.Common.EmailRecipientViewModel(
                email, GetString(d, "GroupName"), GetString(d, "DisplayName")));
        }
        return result;
    }

    public async Task<GenerateSlipViewModel?> GetAsync(
        long quoteId,
        long quotationId,
        int productId,
        CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        var q = await db.QueryFirstOrDefaultAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[sp_get_IAR_Quotation_byQuotationId]",
                new { quoteId, quotationId },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        if (q == null)
            return null;

        var row = AsDictionary(q);

        var model = new GenerateSlipViewModel
        {
            QuoteId = quoteId,
            QuotationId = quotationId,
            ProductId = productId,
            UniqueNumber = GetString(row, "UniqueNumber"),
            InsuredName = GetString(row, "IAR_InsuredName"),
            Address = GetString(row, "IAR_Address"),
            PolicyType = GetString(row, "IAR_PolicyType", "IAR / Mega policy"),
            SubjectMatter = GetString(row, "Subject_Matter_Insured"),
            Coverage = GetString(row, "Coverage"),
            SumInsured = FormatAmount(GetDecimal(row, "IAR_TotalSumInsured")),
            PolicyPeriod = FormatDateRange(
                GetDate(row, "PropPol_InceptionDate"),
                GetDate(row, "PropPol_ExpiryDate")),
            SpecialConditions = GetString(row, "SpecialConditions"),
            Notes = GetString(row, "IAR_Notes")
        };

        if (string.IsNullOrWhiteSpace(model.UniqueNumber))
            model.UniqueNumber = await GetExistingUniqueNumberAsync(db, quoteId, ct);

        // Location-wise occupancy: same behavior as the Web Forms page.
        var locationRows = (await db.QueryAsync<dynamic>(
            new CommandDefinition(
                @"SELECT
                    IAR_Location_Wise_ID,
                    IAR_Listed_Entity,
                    Address,
                    IAR_Occupancy,
                    IAR_Building_amount,
                    IAR_PlantAndMachinery_amount,
                    IAR_StockAndPocess_amount,
                    IAR_Furniture_amount,
                    IAR_OtherContents_amount
                  FROM [C358413_imguru].[IAR_Insured_Details_Location_Wise]
                  WHERE IAR_QuotationId = @quotationId
                  ORDER BY IAR_Location_Wise_ID",
                new { quotationId },
                cancellationToken: ct))).ToList();

        var occupancies = locationRows
    .Select(x => GetString(AsDictionary((object)x), "IAR_Occupancy"))
    .Where(x => !string.IsNullOrWhiteSpace(x))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToList();

        model.Occupancy = occupancies.Count > 0
            ? string.Join(Environment.NewLine, occupancies)
            : GetString(row, "IAR_Occupancy");

        int sr = 1;
        foreach (var x in locationRows)
        {
            var r = AsDictionary(x);
            decimal building = GetDecimal(r, "IAR_Building_amount");
            decimal pnm = GetDecimal(r, "IAR_PlantAndMachinery_amount");
            decimal stock = GetDecimal(r, "IAR_StockAndPocess_amount");
            decimal furniture = GetDecimal(r, "IAR_Furniture_amount");
            decimal other = GetDecimal(r, "IAR_OtherContents_amount");
            decimal total = building + pnm + stock + furniture + other;

            model.Locations.Add(new LocationRowViewModel
            {
                SrNo = sr++,
                CompanyName = GetString(
                    r,
                    "IAR_Listed_Entity",
                    GetString(r, "IAR_Location_Wise_ID")),
                Address = GetString(r, "Address"),
                Building = building,
                PlantAndMachinery = pnm,
                Stock = stock,
                Furniture = furniture,
                Other = other,
                Total = total
            });

            model.TotalBuilding += building;
            model.TotalPlantAndMachinery += pnm;
            model.TotalStock += stock;
            model.TotalFurniture += furniture;
            model.TotalOther += other;
            model.GrandTotal += total;
        }

        // Claim experience.
        var claims = (await db.QueryAsync<dynamic>(
            new CommandDefinition(
                @"SELECT Company_Name, Year, Premium_bef_GST, Incurred_Claims
                  FROM [C358413_imguru].[IAR_Claim_Exp]
                  WHERE QuotationId = @quotationId
                  ORDER BY Company_Name, Year",
                new { quotationId },
                cancellationToken: ct))).ToList();

        foreach (var group in claims
            .GroupBy(x => GetString(AsDictionary(x), "Company_Name"))
            .OrderBy(g => g.Key))
        {
            var company = new ClaimCompanyViewModel
            {
                CompanyName = group.Key
            };

            //decimal totalPremium = group.Sum(x =>
            //    GetDecimal(AsDictionary(x), "Premium_bef_GST"));
            decimal totalPremium = group.Sum(x =>
                (decimal)GetDecimal(
                    AsDictionary(x),
                    "Premium_bef_GST"));

            decimal totalIncurred = group.Sum(x =>
                (decimal)GetDecimal(
                    AsDictionary(x),
                    "Incurred_Claims"));

            decimal totalRatio = totalPremium > 0
                ? Math.Round((totalIncurred / totalPremium) * 100m, 2)
                : 0m;

            foreach (var x in group)
            {
                var r = AsDictionary(x);
                decimal premium = GetDecimal(r, "Premium_bef_GST");
                decimal incurred = GetDecimal(r, "Incurred_Claims");

                company.Rows.Add(new ClaimRowViewModel
                {
                    Year = GetString(r, "Year"),
                    Premium = premium,
                    Incurred = incurred,
                    Ratio = premium > 0
                        ? Math.Round(incurred / premium * 100m, 2)
                        : 0m
                });
            }

            company.Rows.Add(new ClaimRowViewModel
            {
                Year = "TOTAL",
                Premium = totalPremium,
                Incurred = totalIncurred,
                Ratio = totalRatio,
                IsTotal = true
            });

            model.ClaimCompanies.Add(company);
        }

        if (claims.Count > 0)
        {
            // =========================================================
            // CONSOLIDATED TOTAL CALCULATION
            // =========================================================
            decimal consolidatedPremium = 0m;
            decimal consolidatedIncurred = 0m;

            foreach (var x in claims)
            {
                var dict = AsDictionary(x);

                consolidatedPremium += GetDecimal(
                    dict,
                    "Premium_bef_GST");

                consolidatedIncurred += GetDecimal(
                    dict,
                    "Incurred_Claims");
            }

            decimal consolidatedRatio = consolidatedPremium > 0
                ? Math.Round(
                    (consolidatedIncurred / consolidatedPremium) * 100m,
                    2)
                : 0m;


            // =========================================================
            // CREATE CONSOLIDATED COMPANY
            // =========================================================
            var consolidated = new ClaimCompanyViewModel
            {
                CompanyName = "TOTAL (Consolidated)"
            };


            // =========================================================
            // YEAR-WISE CONSOLIDATED CALCULATION
            // =========================================================
            foreach (var yearGroup in claims
                .GroupBy(x => GetString(
                    AsDictionary(x),
                    "Year"))
                .OrderBy(g => g.Key))
            {
                decimal premium = 0m;
                decimal incurred = 0m;

                foreach (var x in yearGroup)
                {
                    var dict = AsDictionary(x);

                    premium += GetDecimal(
                        dict,
                        "Premium_bef_GST");

                    incurred += GetDecimal(
                        dict,
                        "Incurred_Claims");
                }

                decimal ratio = premium > 0
                    ? Math.Round(
                        (incurred / premium) * 100m,
                        2)
                    : 0m;


                // =====================================================
                // ADD YEAR-WISE ROW
                // =====================================================
                consolidated.Rows.Add(new ClaimRowViewModel
                {
                    Year = yearGroup.Key,
                    Premium = premium,
                    Incurred = incurred,
                    Ratio = ratio
                });
            }


            // =========================================================
            // ADD FINAL TOTAL ROW
            // =========================================================
            consolidated.Rows.Add(new ClaimRowViewModel
            {
                Year = "TOTAL",
                Premium = consolidatedPremium,
                Incurred = consolidatedIncurred,
                Ratio = consolidatedRatio,
                IsTotal = true
            });


            // =========================================================
            // ADD CONSOLIDATED COMPANY TO MODEL
            // =========================================================
            model.ClaimCompanies.Add(consolidated);
        }
        // Add-ons.
        var addons = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[sp_get_IAR_Quotation_Addons_byQuotationId]",
                new { quotationId },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        var addonMaster = (await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[sp_getAll_Fire_Addon_Master]",
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct))).ToList();

        var addonLookup = addonMaster
    .Select(x => (object)x)
    .ToDictionary(
        x => GetString(AsDictionary(x), "fire_AddonId"),
        x => GetString(AsDictionary(x), "fire_AddonName"),
        StringComparer.OrdinalIgnoreCase);

        foreach (var addon in addons)
        {
            var a = AsDictionary(addon);
            string id = GetString(a, "IAR_AddonId");
            if (!addonLookup.TryGetValue(id, out var name))
                continue;

            model.Addons.Add(new AddonViewModel
            {
                AddonName = name,
                AddonValue = GetString(a, "IAR_Addon_Value")
            });
        }

        // Clauses: saved quotation IDs are comma separated.
        string savedClauseIds = GetString(row, "IAR_Clauses");
        var selectedIds = new HashSet<string>(
            savedClauseIds.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim()),
            StringComparer.OrdinalIgnoreCase);

        var clauses = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[sp_getAll_fire_Clauses_master]",
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        foreach (var clause in clauses)
        {
            var c = AsDictionary(clause);
            string id = GetString(c, "fire_ClauseId");
            if (selectedIds.Contains(id))
                model.Clauses.Add(GetString(c, "fire_ClauseName"));
        }

        // Deductibles saved from PremiumCalc (Fire_Deductible_Data).
        var deductibles = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                @"SELECT Deductible, Deductible_Value
                  FROM [C358413_imguru].[Fire_Deductible_Data]
                  WHERE QuoteID = @quoteId
                    AND QuotationID = @quotationId
                    AND Module_Name = 'IAR'
                  ORDER BY DeductibleID;",
                new { quoteId, quotationId },
                cancellationToken: ct));

        foreach (var d in deductibles)
        {
            var dd = AsDictionary(d);
            string name = GetString(dd, "Deductible").Trim();
            string value = GetString(dd, "Deductible_Value").Trim();
            if (name.Length == 0 && value.Length == 0)
                continue;

            model.Deductibles.Add(new DeductibleViewModel
            {
                Deductible = name,
                DeductibleValue = value
            });
        }

        return model;
    }

    private static async Task<string> GetExistingUniqueNumberAsync(SqlConnection db, long quoteId, CancellationToken ct)
    {
        if (quoteId <= 0) return string.Empty;
        const string sql = @"
SELECT TOP (1) QUOTENAME(s.name) + '.' + QUOTENAME(t.name) AS TableName,
       QUOTENAME(c.name) AS QuoteColumn
FROM sys.tables t
INNER JOIN sys.schemas s ON s.schema_id=t.schema_id
INNER JOIN sys.columns u ON u.object_id=t.object_id AND u.name='UniqueNumber'
INNER JOIN sys.columns c ON c.object_id=t.object_id
WHERE t.name LIKE '%IAR%QuotationHeader%'
  AND c.name IN ('PK_QuoteID','PK_QuoteId','QuoteID','QuoteId')
ORDER BY CASE WHEN t.name='IAR_QuotationHeader_Master' THEN 0 ELSE 1 END, t.name;";
        var metadata=await db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(sql,cancellationToken:ct));
        if(metadata==null) return string.Empty;
        var d=(IDictionary<string,object>)metadata;
        var table=Convert.ToString(d["TableName"])??"";
        var col=Convert.ToString(d["QuoteColumn"])??"";
        if(string.IsNullOrWhiteSpace(table)||string.IsNullOrWhiteSpace(col)) return string.Empty;
        return await db.ExecuteScalarAsync<string?>(new CommandDefinition($"SELECT TOP (1) UniqueNumber FROM {table} WHERE {col}=@QuoteId;",new{QuoteId=quoteId},cancellationToken:ct))??string.Empty;
    }

    private static IDictionary<string, object> AsDictionary(object value)
    {
        return (IDictionary<string, object>)value;
    }

    private static string GetString(
        IDictionary<string, object> row,
        string name,
        string fallback = "")
    {
        if (!row.TryGetValue(name, out var value) || value == null || value == DBNull.Value)
            return fallback;

        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? fallback;
    }

    private static decimal GetDecimal(
        IDictionary<string, object> row,
        string name)
    {
        if (!row.TryGetValue(name, out var value) || value == null || value == DBNull.Value)
            return 0m;

        decimal.TryParse(
            Convert.ToString(value, CultureInfo.InvariantCulture),
            NumberStyles.Any,
            CultureInfo.InvariantCulture,
            out var result);

        return result;
    }

    private static DateTime? GetDate(
        IDictionary<string, object> row,
        string name)
    {
        if (!row.TryGetValue(name, out var value) || value == null || value == DBNull.Value)
            return null;

        return DateTime.TryParse(
            Convert.ToString(value, CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var date)
            ? date
            : null;
    }

    private static string FormatAmount(decimal value)
    {
        return Math.Round(value, 0).ToString("N0", new CultureInfo("hi-IN"));
    }

    private static string FormatDateRange(DateTime? from, DateTime? to)
    {
        if (!from.HasValue || !to.HasValue)
            return "";

        return $"{from.Value:dd-MMM-yyyy} to {to.Value:dd-MMM-yyyy} (Both Days Inclusive)";
    }
}
