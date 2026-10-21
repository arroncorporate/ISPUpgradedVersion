using System.Data;
using Dapper;
using IAR.MVC10.Models.Engineering;
using Microsoft.Data.SqlClient;

namespace IAR.MVC10.Repositories.Engineering;

public sealed class EngineeringAboveRiskQuotationRepository : IEngineeringAboveRiskQuotationRepository
{
    private readonly IConfiguration _configuration;

    public EngineeringAboveRiskQuotationRepository(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private SqlConnection Connection => new(
        _configuration.GetConnectionString("InsuranceDb")
        ?? _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("InsuranceDb or DefaultConnection connection string is required."));

    public async Task<IReadOnlyList<EngineeringAboveRiskQuotationRow>> GetAllAsync(
        long loginId,
        int loginType,
        bool status,
        int startRow,
        int endRow,
        CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        // The legacy EAR code calls this SP with the exact argument order below.
        var rows = await db.QueryAsync<EngineeringAboveRiskQuotationRow>(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Above_Risk_Desc_Header_Detail] @p1,@p2,@p3,@p4,@p5,@p6",
            new
            {
                p1 = loginId,
                p2 = loginType,
                p3 = status,
                p4 = startRow,
                p5 = endRow,
                p6 = 0 // legacy LocationID=0 means All Location for this page
            },
            commandType: CommandType.Text,
            cancellationToken: ct));

        // Every update saves a new revision (new QuotationId) under the same QuoteId, and all
        // revisions share one Quote No. Show a single row per quote: its latest revision.
        var orderedRows = rows
            .OrderByDescending(x => x.Ear_Cdate)
            .GroupBy(x => x.PK_Above_QuoteID > 0 ? x.PK_Above_QuoteID : -(long)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(x))
            .Select(g => g.First())
            .OrderByDescending(x => x.Ear_Cdate)
            .ToList();
        await PopulateUniqueNumbersAsync(db, orderedRows, ct);
        return orderedRows;
    }

    // The legacy header-list SP does not consistently return UniqueNumber. Resolve it
    // from the EAR header table that stores it, keyed by the quotation's QuoteID.
    private static async Task PopulateUniqueNumbersAsync(
        SqlConnection db,
        IReadOnlyList<EngineeringAboveRiskQuotationRow> rows,
        CancellationToken ct)
    {
        if (rows.Count == 0) return;

        const string metadataSql = @"
SELECT QUOTENAME(s.name) + '.' + QUOTENAME(t.name) AS TableName,
       QUOTENAME(qc.name) AS QuoteColumn,
       CASE WHEN t.name LIKE '%Above%Risk%' THEN 0
            WHEN t.name LIKE '%Header%' THEN 1 ELSE 2 END AS Priority
FROM sys.tables t
INNER JOIN sys.schemas s ON s.schema_id = t.schema_id
INNER JOIN sys.columns uc ON uc.object_id = t.object_id AND LOWER(uc.name) = 'uniquenumber'
INNER JOIN sys.columns qc ON qc.object_id = t.object_id
WHERE (t.name LIKE '%Ear%' OR t.name LIKE '%Engineering%')
  AND qc.name IN ('PK_Above_QuoteID','PK_Above_QuoteId','PK_QuoteID','PK_QuoteId','QuoteID','QuoteId')
ORDER BY Priority, t.name;";

        var candidates = (await db.QueryAsync<UniqueNumberTable>(
            new CommandDefinition(metadataSql, cancellationToken: ct))).ToList();
        if (candidates.Count == 0) return;

        // Resolve each quotation against candidate tables instead of trusting the first
        // metadata match. Some legacy tables expose a column with the same name but do
        // not contain the actual generated EAR quote number.
        foreach (var row in rows)
        {
            if (row.PK_Above_QuoteID <= 0) continue;

            foreach (var candidate in candidates)
            {
                var sql = $"SELECT TOP (1) CAST(UniqueNumber AS nvarchar(100)) FROM {candidate.TableName} WHERE {candidate.QuoteColumn} = @QuoteId;";
                var value = await db.ExecuteScalarAsync<string?>(
                    new CommandDefinition(sql, new { QuoteId = row.PK_Above_QuoteID }, cancellationToken: ct));

                if (IsGeneratedEarUniqueNumber(value))
                {
                    row.UniqueNumber = value!.Trim();
                    break;
                }
            }
        }
    }

    private static bool IsGeneratedEarUniqueNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = value.Trim();
        // Generated values look like 2026RE5400EAR1898 / 2026REIN34EAR6758.
        // Reject dates or other unrelated values accidentally returned by a legacy table.
        return text.Contains("RE", StringComparison.OrdinalIgnoreCase)
            && text.Contains("EAR", StringComparison.OrdinalIgnoreCase)
            && text.Length >= 10;
    }

    private sealed class UniqueNumberTable
    {
        public string TableName { get; set; } = "";
        public string QuoteColumn { get; set; } = "";
        public int Priority { get; set; }
    }

    public async Task<long?> GetLatestQuotationIdAsync(
        long quoteId,
        bool status,
        CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        var rows = await db.QueryAsync<EngineeringAboveRiskQuotationDetailRow>(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Above_Risk_Desc_Detail_ByQouteID] @p1,@p2",
            new
            {
                p1 = quoteId,
                p2 = status
            },
            commandType: CommandType.Text,
            cancellationToken: ct));

        var latest = rows
            .OrderByDescending(x => x.PK_Above_QuotationID)
            .FirstOrDefault();

        return latest?.PK_Above_QuotationID;
    }

    public async Task DeleteQuotationAsync(long quoteId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        await db.ExecuteAsync(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Delete_Ear_Engineering_Above_Risk_Desc_Header_Master] @p1,@p2",
            new
            {
                p1 = quoteId,
                p2 = false
            },
            commandType: CommandType.Text,
            cancellationToken: ct));
    }
}

public sealed class EngineeringAboveRiskQuotationDetailRow
{
    public long PK_Above_QuotationID { get; set; }
}
