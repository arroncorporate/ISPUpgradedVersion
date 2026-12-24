using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ArronInsurance.Api.Models.CAR;
using ArronInsurance.Api.Models.Common;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace ArronInsurance.Api.Repositories.CAR;

/// <summary>
/// FINAL version – all table names, column names, join keys and SP names
/// verified against the actual DB schema confirmed by the developer.
///
/// Key changes from previous versions:
///   • Detail SP  → SP_Get_CAR_Above_Risk_Desc_Detail_ByQouteID_QuotationID
///                  (this SP was created by the first migration and already exists)
///   • Addon join → CAR_Risk_Desc_Above_Addon_Master  (not CAR_Above_Addon_Master)
///                  join key: Addon.FK_AddonId = AdMas.CAR_AboveAddonId
///                  name col: AdMas.CAR_AddonName
///                  value col: Addon.Car_Addon_Value
///   • Clause join → CAR_Above_Risk_Clause_Master + CAR_Above_Clauses_master
///                   join key: Clause.FK_CAR_ClauseID = ClsMas.CAR_ClauseID
///                   name col: ClsMas.CAR_ClauseName
///                   value col: Clause.Car_Clause_Value
///   • No join to Ins_Company_Master (does not exist in this schema)
///   • Location table column TotalSI reads from CAR_ProjectCost (confirmed column name)
/// </summary>
public sealed class CARAboveGenerateSlipRepository : ICARAboveGenerateSlipRepository
{
    private readonly IConfiguration _configuration;

    public CARAboveGenerateSlipRepository(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private SqlConnection Connection => new(
        _configuration.GetConnectionString("InsuranceDb")
        ?? _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "Connection string 'InsuranceDb' or 'DefaultConnection' is required."));

    // =========================================================================
    // Email recipient auto-complete
    // =========================================================================

    public async Task<IReadOnlyList<EmailRecipientViewModel>> SearchEmailRecipientsAsync(
        string searchTerm, CancellationToken ct)
    {
        searchTerm = (searchTerm ?? string.Empty).Trim();
        if (searchTerm.Length < 2)
            return Array.Empty<EmailRecipientViewModel>();

        await using var db = Connection;
        await db.OpenAsync(ct);

        var rows = await db.QueryAsync<dynamic>(new CommandDefinition(
            "[dbo].SP_Search_EmailMaster",
            new { SearchTerm = searchTerm },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct));

        var result = new List<EmailRecipientViewModel>();
        foreach (var row in rows)
        {
            var d     = D(row);
            var email = S(d, "EmailAddress");
            if (!string.IsNullOrWhiteSpace(email))
                result.Add(new EmailRecipientViewModel(
                    email,
                    S(d, "GroupName"),
                    S(d, "DisplayName")));
        }
        return result;
    }

    // =========================================================================
    // Main data load
    // =========================================================================

    public async Task<CARAboveGenerateSlipViewModel?> GetAsync(
        long quoteId, long quotationId, int productId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        // ── 1. Header ─────────────────────────────────────────────────────────
        // SP confirmed: returns CAR_NameofInsured, CAR_Address, UniqueNumber,
        //               CAR_Notes, CAR_Listed_Entity, CAR_Co_Code
        var header = await db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Get_CAR_Above_Risk_Desc_Header_Master_ByID] @QuoteId",
            new { QuoteId = quoteId },
            commandType: CommandType.Text,
            cancellationToken: ct));

        if (header == null) return null;
        var hd = D(header);

        // ── 2. Detail ─────────────────────────────────────────────────────────
        // SP name confirmed: SP_Get_CAR_Above_Risk_Desc_Detail_ByQouteID_QuotationID
        // Columns confirmed from CAR_Above_Risk_Desc_Master:
        //   CAR_Policy_SDate, CAR_Policy_EDate, CAR_PolicyPeriod,
        //   CAR_Project_Description, ProjectDiscription_CAR, CAR_Project_Cost,
        //   CAR_EQ_Zone, CAR_CAR_Premium_Amt, CAR_STFI_Premium,
        //   CAR_EQ_Amt, CAR_Terrorism_Premium, CAR_Total_Premium,
        //   CAR_STax_Amt, CAR_Final_Premium
        var detail = await db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Get_CAR_Above_Risk_Desc_Detail_ByQouteID_QuotationID] @QuoteId, @QuotationId",
            new { QuoteId = quoteId, QuotationId = quotationId },
            commandType: CommandType.Text,
            cancellationToken: ct));

        if (detail == null) return null;
        var dd = D(detail);

        // ── 3. UniqueNumber ───────────────────────────────────────────────────
        var uniqueNumber = S(hd, "UniqueNumber");
        if (string.IsNullOrWhiteSpace(uniqueNumber))
            uniqueNumber = await GetUniqueNumberFallbackAsync(db, quoteId, ct);

        // ── 4. Build model ────────────────────────────────────────────────────
        var model = new CARAboveGenerateSlipViewModel
        {
            QuoteId      = quoteId,
            QuotationId  = quotationId,
            ProductId    = productId,
            UniqueNumber = uniqueNumber,

            // Header columns (confirmed)
            InsuredName = S(hd, "CAR_NameofInsured"),
            Address     = S(hd, "CAR_Address"),
            Notes       = S(hd, "CAR_Notes"),

            // Detail columns (confirmed)
            // ProjectDiscription_CAR is the primary field; fall back to CAR_Project_Description
            ProjectDescription = FirstNonEmpty(
                                     S(dd, "ProjectDiscription_CAR"),
                                     S(dd, "CAR_Project_Description")),

            ProjectCost   = Dec(dd, "CAR_Project_Cost"),
            PolicyPeriod  = FormatDateRange(Date(dd, "CAR_Policy_SDate"), Date(dd, "CAR_Policy_EDate")),
            ProjectPeriod = FormatMonths(S(dd, "CAR_PolicyPeriod")),
        };

        // ── 5. Location-wise rows ─────────────────────────────────────────────
        // Confirmed columns from CAR_Engineering_Insured_Details_Location_Wise:
        //   CAR_Location_Wise_ID, CAR_LocationNo,
        //   CAR_CompanyName, CAR_Occupancy,
        //   CAR_StateID, CAR_StateName,
        //   CAR_EQZone,
        //   CAR_ProjectCost   ← this is the Sum Insured per location
        //   CAR_BasicPremium, CAR_STFIPremium, CAR_EQPremium,
        //   CAR_TerrorismPremium, CAR_TotalPremium, CAR_GSTAmount, CAR_FinalPremium
        var locationRows = await db.QueryAsync<dynamic>(new CommandDefinition(@"
SELECT
    CAR_Location_Wise_ID,
    ISNULL(CAR_LocationNo,       1)   AS CAR_LocationNo,
    ISNULL(CAR_CompanyName,     '')   AS CAR_CompanyName,
    ISNULL(CAR_Occupancy,       '')   AS CAR_Occupancy,
    ISNULL(CAR_StateID,          0)   AS CAR_StateID,
    ISNULL(CAR_StateName,       '')   AS CAR_StateName,
    ISNULL(CAR_EQZone,          '')   AS CAR_EQZone,
    ISNULL(CAR_ProjectCost,      0)   AS CAR_ProjectCost,
    ISNULL(CAR_BasicPremium,     0)   AS CAR_BasicPremium,
    ISNULL(CAR_STFIPremium,      0)   AS CAR_STFIPremium,
    ISNULL(CAR_EQPremium,        0)   AS CAR_EQPremium,
    ISNULL(CAR_TerrorismPremium, 0)   AS CAR_TerrorismPremium,
    ISNULL(CAR_TotalPremium,     0)   AS CAR_TotalPremium,
    ISNULL(CAR_GSTAmount,        0)   AS CAR_GSTAmount,
    ISNULL(CAR_FinalPremium,     0)   AS CAR_FinalPremium
FROM [C358413_imguru].[CAR_Engineering_Insured_Details_Location_Wise]
WHERE CAR_QuoteID     = @QuoteId
  AND CAR_QuotationID = @QuotationId
ORDER BY CAR_LocationNo, CAR_Location_Wise_ID",
            new { QuoteId = quoteId, QuotationId = quotationId },
            cancellationToken: ct));

        int sr = 1;
        foreach (var row in locationRows)
        {
            var d = D(row);
            model.Locations.Add(new CARAboveGenerateSlipLocation
            {
                LocationNo   = sr++,
                CompanyName  = S(d,   "CAR_CompanyName"),
                Occupancy    = S(d,   "CAR_Occupancy"),
                StateId      = Int(d, "CAR_StateID"),
                StateName    = S(d,   "CAR_StateName"),
                EQZone       = S(d,   "CAR_EQZone"),
                TotalSI      = Dec(d, "CAR_ProjectCost"),       // confirmed column name
                BasicPremium = Dec(d, "CAR_BasicPremium"),
                StfiAmt      = Dec(d, "CAR_STFIPremium"),
                EqAmt        = Dec(d, "CAR_EQPremium"),
                TerrorismAmt = Dec(d, "CAR_TerrorismPremium"),
                TotalPremium = Dec(d, "CAR_TotalPremium"),
                GstAmt       = Dec(d, "CAR_GSTAmount"),
                FinalPremium = Dec(d, "CAR_FinalPremium"),
            });
        }

        // Fallback: no location rows → one synthetic row from detail aggregate
        if (model.Locations.Count == 0)
        {
            model.Locations.Add(new CARAboveGenerateSlipLocation
            {
                LocationNo   = 1,
                CompanyName  = model.InsuredName,
                Occupancy    = model.ProjectDescription,
                EQZone       = S(dd,   "CAR_EQ_Zone"),
                TotalSI      = Dec(dd, "CAR_Project_Cost"),
                BasicPremium = Dec(dd, "CAR_CAR_Premium_Amt"),
                StfiAmt      = Dec(dd, "CAR_STFI_Premium"),
                EqAmt        = Dec(dd, "CAR_EQ_Amt"),
                TerrorismAmt = Dec(dd, "CAR_Terrorism_Premium"),
                TotalPremium = Dec(dd, "CAR_Total_Premium"),
                GstAmt       = Dec(dd, "CAR_STax_Amt"),
                FinalPremium = Dec(dd, "CAR_Final_Premium"),
            });
        }

        // Resolve missing state names from shared SelectState SP
        var states = await GetStateNamesInternalAsync(db, ct);
        foreach (var loc in model.Locations)
            if (string.IsNullOrWhiteSpace(loc.StateName) && loc.StateId > 0)
                loc.StateName = states.TryGetValue(loc.StateId, out var sn) ? sn : "";

        // Occupancy header from distinct location occupancies
        model.Occupancy = string.Join(
            Environment.NewLine,
            model.Locations
                .Select(x => x.Occupancy)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase));

        // ── 6. Add-on covers ──────────────────────────────────────────────────
        // SP confirmed to join:
        //   CAR_Above_Risk_Desc_Addon_Master  → CAR_Risk_Desc_Above_Addon_Master
        //   join key: Addon.FK_AddonId = AdMas.CAR_AboveAddonId
        //   name col: AdMas.CAR_AddonName
        //   value col: Addon.Car_Addon_Value
        var addons = await db.QueryAsync<dynamic>(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Get_CAR_Above_Risk_Desc_Addon_Detail_ByQouteID_QuotationID] @FK_Above_QuoteID, @FK_Above_QuotationID",
            new { FK_Above_QuoteID = quoteId, FK_Above_QuotationID = quotationId },
            commandType: CommandType.Text,
            cancellationToken: ct));

        foreach (var row in addons)
        {
            var d    = D(row);
            var name = S(d, "CAR_AddonName");
            if (!string.IsNullOrWhiteSpace(name))
                model.Addons.Add(new CARAboveGenerateSlipAddon
                {
                    Name  = name,
                    Value = S(d, "Car_Addon_Value"),
                });
        }

        // ── 7. Clauses ────────────────────────────────────────────────────────
        // SP confirmed to join:
        //   CAR_Above_Risk_Clause_Master + CAR_Above_Clauses_master
        //   join key: Clause.FK_CAR_ClauseID = ClsMas.CAR_ClauseID
        //   name col: ClsMas.CAR_ClauseName
        //   value col: Clause.Car_Clause_Value
        var clauses = await db.QueryAsync<dynamic>(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Get_CAR_Above_Risk_Clause_Detail_ByQouteID_QuotationID] @FK_Above_QuoteID, @FK_Above_QuotationID",
            new { FK_Above_QuoteID = quoteId, FK_Above_QuotationID = quotationId },
            commandType: CommandType.Text,
            cancellationToken: ct));

        foreach (var row in clauses)
        {
            var d    = D(row);
            var name = S(d, "CAR_ClauseName");
            if (!string.IsNullOrWhiteSpace(name))
                model.Clauses.Add(new CARAboveGenerateSlipClause
                {
                    Name  = name,
                    Value = S(d, "Car_Clause_Value"),
                });
        }

        // ── 8. Special Conditions ─────────────────────────────────────────────
        var specials = await db.QueryAsync<string>(new CommandDefinition(@"
SELECT Special_Conditions
FROM   [dbo].[EAR_Special_Conditions_Data]
WHERE  Above_QuoteID     = @QuoteId
  AND  Above_QuotationID = @QuotationId
  AND  ModuleName        = 'CAR'
  AND  Special_Conditions IS NOT NULL
  AND  LTRIM(RTRIM(Special_Conditions)) <> ''",
            new { QuoteId = quoteId, QuotationId = quotationId },
            cancellationToken: ct));

        model.SpecialConditions = specials
            .Where(x => !string.IsNullOrWhiteSpace(x)).ToList();

        // ── 9. Exclusions ─────────────────────────────────────────────────────
        var exclusions = await db.QueryAsync<string>(new CommandDefinition(@"
SELECT Exclusions
FROM   [dbo].[Common_Exclusions_Data]
WHERE  QuoteID     = @QuoteId
  AND  QuotationID = @QuotationId
  AND  ModuleName  = 'CAR'
  AND  Exclusions  IS NOT NULL
  AND  LTRIM(RTRIM(Exclusions)) <> ''",
            new { QuoteId = quoteId, QuotationId = quotationId },
            cancellationToken: ct));

        model.Exclusions = exclusions
            .Where(x => !string.IsNullOrWhiteSpace(x)).ToList();

        // ── 10. Deductibles ───────────────────────────────────────────────────
        var deductibles = await db.QueryAsync<dynamic>(new CommandDefinition(@"
SELECT
    D.Deductible,
    ISNULL(NULLIF(LTRIM(RTRIM(D.DeductibleValue)), ''),
    ISNULL(NULLIF(LTRIM(RTRIM(M.Deductibles_Values)), ''), '')) AS DeductibleValue
FROM   [dbo].[EAR_Deductible_Data]      AS D
LEFT JOIN [dbo].[EAR_Above_Deductibles] AS M
    ON LTRIM(RTRIM(M.Deductibles)) = LTRIM(RTRIM(D.Deductible))
WHERE  D.Above_QuoteID     = @QuoteId
  AND  D.Above_QuotationID = @QuotationId
  AND  D.ModuleName        = 'CAR'
ORDER BY D.Above_DeductibleID",
            new { QuoteId = quoteId, QuotationId = quotationId },
            cancellationToken: ct));

        foreach (var row in deductibles)
        {
            var d = D(row);
            model.Deductibles.Add(new CARAboveGenerateSlipDeductible
            {
                Description = S(d, "Deductible"),
                // Same default the premium page shows when no value was entered.
                Value       = FirstNonEmpty(S(d, "DeductibleValue"), "As per Tariff"),
            });
        }

        // ── 11. Project breakdown ─────────────────────────────────────────────
        // Table: CAR_Engineering_Details_for_CAR_Policy (no location number column).
        // Each location's rows restart at SR_No 1, which marks the group boundary.
        var projectRows = await SafeQueryProjectsAsync(db, quoteId, quotationId, ct);

        var previousSr = int.MaxValue;
        foreach (var row in projectRows)
        {
            var d = D(row);
            var srNo = Int(d, "SR_No");
            if (srNo <= previousSr)
                model.Projects.Add(new CARAboveProjectGroup
                {
                    ProjectName = FirstNonEmpty(S(d, "Project"), "Project")
                });
            previousSr = srNo;

            model.Projects[^1].Rows.Add(new CARAboveProjectDetailRow
            {
                SrNo    = S(d,   "SR_No"),
                Heading = S(d,   "Heading"),
                Amount  = Dec(d, "Inputs_In_Cr"),
                Remarks = S(d,   "Remarks"),
            });
        }

        // Locations can share a project name; number them so the cards stay distinct.
        var repeated = model.Projects.GroupBy(x => x.ProjectName).Any(g => g.Count() > 1);
        for (var i = 0; i < model.Projects.Count; i++)
        {
            var project = model.Projects[i];
            if (repeated) project.ProjectName += $" (Location {i + 1})";
            project.TotalAmount = project.Rows.Sum(x => x.Amount);
            project.Rows.Add(new CARAboveProjectDetailRow
            {
                Heading = "Total Sum Insured",
                Amount  = project.TotalAmount,
                IsTotal = true,
            });
        }

        return model;
    }

    // =========================================================================
    // Mark generated
    // =========================================================================

    public async Task MarkGeneratedAsync(long quoteId, long quotationId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);
        try
        {
            await db.ExecuteAsync(new CommandDefinition(
                "EXEC [C358413_imguru].[SP_MarkCAR_Above_Quotation_Detail_Generated] @QuoteId, @QuotationId",
                new { QuoteId = quoteId, QuotationId = quotationId },
                commandType: CommandType.Text,
                cancellationToken: ct));
        }
        catch { /* non-fatal if SP not yet deployed */ }
    }

    // =========================================================================
    // State names
    // =========================================================================

    public async Task<IReadOnlyDictionary<int, string>> GetStateNamesAsync(CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);
        return await GetStateNamesInternalAsync(db, ct);
    }

    private static async Task<IReadOnlyDictionary<int, string>> GetStateNamesInternalAsync(
        SqlConnection db, CancellationToken ct)
    {
        try
        {
            var rows = await db.QueryAsync<dynamic>(new CommandDefinition(
                "EXEC [dbo].[SelectState]",
                commandType: CommandType.Text,
                cancellationToken: ct));

            var dict = new Dictionary<int, string>();
            foreach (var row in rows)
            {
                var d  = D(row);
                var id = Int(d, "PK_StateID");
                if (id > 0) dict[id] = S(d, "Statename");
            }
            return dict;
        }
        catch { return new Dictionary<int, string>(); }
    }

    // =========================================================================
    // UniqueNumber fallback
    // =========================================================================

    private static async Task<string> GetUniqueNumberFallbackAsync(
        SqlConnection db, long quoteId, CancellationToken ct)
    {
        // Direct lookup from the header table – fastest and most reliable
        try
        {
            var value = await db.ExecuteScalarAsync<string?>(new CommandDefinition(
                @"SELECT TOP (1) CAST(UniqueNumber AS nvarchar(100))
                  FROM [C358413_imguru].[CAR_Above_Risk_Desc_Header_Master]
                  WHERE PK_Above_QuoteID = @QuoteId
                    AND NULLIF(LTRIM(RTRIM(UniqueNumber)),'') IS NOT NULL",
                new { QuoteId = quoteId },
                cancellationToken: ct));

            if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
        }
        catch { /* fall through */ }

        return string.Empty;
    }

    // =========================================================================
    // Project rows – safe query
    // =========================================================================

    private static async Task<IEnumerable<dynamic>> SafeQueryProjectsAsync(
        SqlConnection db, long quoteId, long quotationId, CancellationToken ct)
    {
        try
        {
            return await db.QueryAsync<dynamic>(new CommandDefinition(@"
SELECT Project, SR_No, Heading, Inputs_In_Cr, Remarks
FROM   [C358413_imguru].[CAR_Engineering_Details_for_CAR_Policy]
WHERE  CAR_QuoteId     = @QuoteId
  AND  CAR_QuotationId = @QuotationId
  AND  SR_No IS NOT NULL
ORDER BY CAR_Details_Policy_ID",
                new { QuoteId = quoteId, QuotationId = quotationId },
                cancellationToken: ct));
        }
        catch { return Enumerable.Empty<dynamic>(); }
    }

    // =========================================================================
    // Private helpers (short names to reduce noise in long data-mapping code)
    // =========================================================================

    private static IDictionary<string, object?> D(object row)
        => (IDictionary<string, object?>)row;

    private static string S(IDictionary<string, object?> d, string key)
        => d.TryGetValue(key, out var v) && v != null && v != DBNull.Value
            ? Convert.ToString(v) ?? "" : "";

    private static decimal Dec(IDictionary<string, object?> d, string key)
    {
        if (!d.TryGetValue(key, out var v) || v == null || v == DBNull.Value) return 0m;
        return decimal.TryParse(Convert.ToString(v), out var r) ? r : 0m;
    }

    private static int Int(IDictionary<string, object?> d, string key)
    {
        if (!d.TryGetValue(key, out var v) || v == null || v == DBNull.Value) return 0;
        return int.TryParse(Convert.ToString(v), out var r) ? r : 0;
    }

    private static DateTime? Date(IDictionary<string, object?> d, string key)
    {
        if (!d.TryGetValue(key, out var v) || v == null || v == DBNull.Value) return null;
        return v is DateTime dt ? dt
             : DateTime.TryParse(Convert.ToString(v), out var p) ? p : (DateTime?)null;
    }

    private static string FormatDateRange(DateTime? from, DateTime? to)
    {
        var f = from.HasValue ? from.Value.ToString("dd-MMM-yyyy") : "";
        var t = to.HasValue   ? to.Value.ToString("dd-MMM-yyyy")   : "";
        if (f == "" && t == "") return "";
        if (f == "") return t;
        if (t == "") return f;
        return $"{f} to {t} (Both Days Inclusive)";
    }

    private static string FormatMonths(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var v = value.Trim();
        return v + " Month" + (v == "1" ? "" : "s");
    }

    private static string FirstNonEmpty(params string[] values)
    {
        foreach (var v in values)
            if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
        return "";
    }
}
