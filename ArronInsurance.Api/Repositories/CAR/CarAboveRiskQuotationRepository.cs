using System.Data;
using Dapper;
using IAR.MVC10.Models.CAR;
using Microsoft.Data.SqlClient;

namespace IAR.MVC10.Repositories.CAR;

public sealed class CarAboveRiskQuotationRepository : ICarAboveRiskQuotationRepository
{
    private readonly IConfiguration _configuration;

    public CarAboveRiskQuotationRepository(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private SqlConnection Connection => new(
        _configuration.GetConnectionString("InsuranceDb")
        ?? _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("InsuranceDb or DefaultConnection connection string is required."));

    // ── List ─────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<CarAboveRiskQuotationRow>> GetAllAsync(
        long loginId,
        int loginType,
        bool status,
        int startRow,
        int endRow,
        CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        // Legacy SP: SP_Get_CAR_Above_Risk_Desc_Header_Master
        // Parameters (positional, matching the legacy ASPX call order):
        //   @p1 loginId, @p2 loginType, @p3 status, @p4 startRow, @p5 endRow, @p6 locationId
        // LocationID = 0 → All Locations (same default as the legacy page).
        var rows = await db.QueryAsync<CarAboveRiskQuotationRow>(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Get_CAR_Above_Risk_Desc_Header_Master] @p1,@p2,@p3,@p4,@p5,@p6",
            new
            {
                p1 = loginId,
                p2 = loginType,
                p3 = status,
                p4 = startRow,
                p5 = endRow,
                p6 = 0
            },
            commandType: CommandType.Text,
            cancellationToken: ct));

        // De-duplicate: every save creates a new QuotationID revision under the same QuoteID.
        // Show the latest revision per quote, ordered newest-first (matching the legacy OrderByDescending).
        var deduplicated = rows
            .OrderByDescending(x => x.Car_Cdate)
            .GroupBy(x => x.PK_Above_QuoteID > 0
                ? x.PK_Above_QuoteID
                : -(long)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(x))
            .Select(g => g.First())
            .OrderByDescending(x => x.Car_Cdate)
            .ToList();

        await EnrichFromDescMasterAsync(db, deduplicated, ct);
        await PopulateUniqueNumbersAsync(db, deduplicated, ct);
        return deduplicated;
    }

    // ── Description + Policy period enrichment ────────────────────────────────

    /// <summary>
    /// The list SP (SP_Get_CAR_Above_Risk_Desc_Header_Master) does not return
    /// CAR_Project_Description or the policy date range.  Those columns live in
    /// CAR_Above_Risk_Desc_Master, keyed by FK_Above_QuoteID.
    ///
    /// We fetch them in a single IN-list query instead of N individual calls,
    /// then stamp the values onto the already-loaded rows.
    /// </summary>
    private static async Task EnrichFromDescMasterAsync(
        SqlConnection db,
        IReadOnlyList<CarAboveRiskQuotationRow> rows,
        CancellationToken ct)
    {
        if (rows.Count == 0) return;

        // Collect distinct QuoteIDs that still need description data.
        var ids = rows
            .Where(r => r.PK_Above_QuoteID > 0)
            .Select(r => r.PK_Above_QuoteID)
            .Distinct()
            .ToList();

        if (ids.Count == 0) return;

        // Single batched query — one row per QuoteID (latest revision only via MAX PK).
        // We use the schema observed in SSMS: [C358413_imguru].[CAR_Above_Risk_Desc_Master].
        const string sql = @"
SELECT   m.FK_Above_QuoteID,
         m.CAR_Project_Description,
         m.CAR_Policy_SDate,
         m.CAR_Policy_EDate
FROM     [C358413_imguru].[CAR_Above_Risk_Desc_Master] m
INNER JOIN (
    SELECT FK_Above_QuoteID, MAX(PK_Above_QuotationID) AS MaxPK
    FROM   [C358413_imguru].[CAR_Above_Risk_Desc_Master]
    WHERE  FK_Above_QuoteID IN @Ids
    GROUP BY FK_Above_QuoteID
) latest ON latest.FK_Above_QuoteID  = m.FK_Above_QuoteID
        AND latest.MaxPK             = m.PK_Above_QuotationID;";

        var lookup = (await db.QueryAsync<DescMasterRow>(
            new CommandDefinition(sql, new { Ids = ids }, cancellationToken: ct)))
            .ToDictionary(x => x.FK_Above_QuoteID);

        foreach (var row in rows)
        {
            if (!lookup.TryGetValue(row.PK_Above_QuoteID, out var detail)) continue;

            if (!string.IsNullOrWhiteSpace(detail.CAR_Project_Description))
                row.CAR_Project_Description = detail.CAR_Project_Description.Trim();

            row.CAR_Policy_SDate = detail.CAR_Policy_SDate;
            row.CAR_Policy_EDate = detail.CAR_Policy_EDate;
        }
    }

    private sealed class DescMasterRow
    {
        public long FK_Above_QuoteID { get; set; }
        public string? CAR_Project_Description { get; set; }
        public DateTime? CAR_Policy_SDate { get; set; }
        public DateTime? CAR_Policy_EDate { get; set; }
    }

    // ── UniqueNumber resolution ───────────────────────────────────────────────

    /// <summary>
    /// The list SP does not always return UniqueNumber for CAR records.
    /// We use the same metadata-driven fallback as EAR: discover candidate tables
    /// dynamically so the code survives schema changes without updates.
    /// </summary>
    private static async Task PopulateUniqueNumbersAsync(
        SqlConnection db,
        IReadOnlyList<CarAboveRiskQuotationRow> rows,
        CancellationToken ct)
    {
        if (rows.Count == 0) return;

        // Find every CAR/Above table that has both a UniqueNumber column and a
        // QuoteID-style FK column. Prioritise tables whose name suggests "Above Risk"
        // then "Header", to match the most specific source first.
        const string metadataSql = @"
SELECT QUOTENAME(s.name) + '.' + QUOTENAME(t.name) AS TableName,
       QUOTENAME(qc.name)                           AS QuoteColumn,
       CASE WHEN t.name LIKE '%Above%Risk%' THEN 0
            WHEN t.name LIKE '%Header%'     THEN 1
            ELSE 2 END                              AS Priority
FROM sys.tables  t
INNER JOIN sys.schemas s  ON s.schema_id = t.schema_id
INNER JOIN sys.columns uc ON uc.object_id = t.object_id
                          AND LOWER(uc.name) = 'uniquenumber'
INNER JOIN sys.columns qc ON qc.object_id = t.object_id
WHERE (t.name LIKE '%CAR%' OR t.name LIKE '%Car%' OR t.name LIKE '%Contractor%')
  AND qc.name IN ('PK_Above_QuoteID','PK_Above_QuoteId',
                  'PK_QuoteID',      'PK_QuoteId',
                  'QuoteID',         'QuoteId')
ORDER BY Priority, t.name;";

        var candidates = (await db.QueryAsync<UniqueNumberTable>(
            new CommandDefinition(metadataSql, cancellationToken: ct))).ToList();

        if (candidates.Count == 0) return;

        foreach (var row in rows)
        {
            if (row.PK_Above_QuoteID <= 0) continue;

            foreach (var candidate in candidates)
            {
                var sql = $"""
                    SELECT TOP (1) CAST(UniqueNumber AS nvarchar(100))
                    FROM {candidate.TableName}
                    WHERE {candidate.QuoteColumn} = @QuoteId;
                    """;

                var value = await db.ExecuteScalarAsync<string?>(
                    new CommandDefinition(sql, new { QuoteId = row.PK_Above_QuoteID },
                        cancellationToken: ct));

                if (IsGeneratedCarUniqueNumber(value))
                {
                    row.UniqueNumber = value!.Trim();
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Validates that the resolved value looks like a generated CAR quote number.
    ///
    /// Accepted formats (all end with "CAR" + 4-digit suffix):
    ///   Old format : 2026RECompanyCodeCAR1234          ("RE" hard-coded separator)
    ///   New format : 2026AdaniEnterprisesCompanyCAR5678 (entity name as separator)
    ///
    /// The only guaranteed invariants are:
    ///   - Starts with a 4-digit year (2020–2099)
    ///   - Contains the literal "CAR" somewhere in the string
    ///   - Ends with exactly 4 digits
    ///   - Total length ≥ 10 characters
    ///
    /// Rejects plain dates, nulls, and values that come from mismatched tables.
    /// </summary>
    private static bool IsGeneratedCarUniqueNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = value.Trim();

        // Must be at least 10 chars and contain "CAR"
        if (text.Length < 10 || !text.Contains("CAR", StringComparison.OrdinalIgnoreCase))
            return false;

        // Must start with a plausible year (2020–2099)
        if (!int.TryParse(text.AsSpan(0, 4), out var year) || year < 2020 || year > 2099)
            return false;

        // Must end with 4 digits (the random suffix added by GenerateUniqueQuoteNumberAsync)
        return text.Length >= 4 && text[^4..].All(char.IsDigit);
    }

    private sealed class UniqueNumberTable
    {
        public string TableName { get; set; } = "";
        public string QuoteColumn { get; set; } = "";
        public int Priority { get; set; }
    }

    // ── Latest QuotationID ────────────────────────────────────────────────────

    public async Task<long?> GetLatestQuotationIdAsync(
        long quoteId,
        bool status,
        CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        // PRIMARY: direct table query — most reliable because it works regardless of
        // whether the legacy SP exists or matches the current schema.
        // Returns the highest PK (= most recently saved revision) for the given QuoteID.
        try
        {
            var id = await db.ExecuteScalarAsync<long?>(new CommandDefinition(
                @"SELECT TOP (1) PK_Above_QuotationID
                  FROM   [C358413_imguru].[CAR_Above_Risk_Desc_Master]
                  WHERE  FK_Above_QuoteID = @quoteId
                  ORDER  BY PK_Above_QuotationID DESC",
                new { quoteId },
                cancellationToken: ct));

            if (id.HasValue && id.Value > 0)
                return id.Value;
        }
        catch { /* fall through to SP fallback */ }

        // FALLBACK: try the legacy SP in case the table name differs across environments.
        // SP_Get_CAR_Above_Risk_Desc_Detail_ByQouteID_QuotationID takes (quoteId, quotationId)
        // but we do not have quotationId here, so we use the simpler single-param variant.
        // We try both known SP name spellings (one uses "Qoute", matching the legacy typo).
        foreach (var sp in new[]
        {
            "EXEC [C358413_imguru].[SP_Get_CAR_Above_Risk_Desc_Detail_ByQouteID] @p1,@p2",
            "EXEC [C358413_imguru].[SP_Get_CAR_Above_Risk_Desc_Detail_ByQuoteID] @p1,@p2",
        })
        {
            try
            {
                var rows = await db.QueryAsync<CarAboveRiskQuotationDetailRow>(new CommandDefinition(
                    sp,
                    new { p1 = quoteId, p2 = status },
                    commandType: CommandType.Text,
                    cancellationToken: ct));

                var latest = rows
                    .OrderByDescending(x => x.PK_Above_QuotationID)
                    .FirstOrDefault()
                    ?.PK_Above_QuotationID;

                if (latest.HasValue && latest.Value > 0)
                    return latest;
            }
            catch { /* try next */ }
        }

        return null;
    }

    // ── Delete ────────────────────────────────────────────────────────────────

    public async Task DeleteQuotationAsync(long quoteId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        // Legacy SP: SP_Delete_CAR_Above_Risk_Desc_Header_Master
        // Second parameter (false) = soft/hard delete flag (matches the legacy call).
        await db.ExecuteAsync(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Delete_CAR_Above_Risk_Desc_Header_Master] @p1,@p2",
            new { p1 = quoteId, p2 = false },
            commandType: CommandType.Text,
            cancellationToken: ct));
    }
}