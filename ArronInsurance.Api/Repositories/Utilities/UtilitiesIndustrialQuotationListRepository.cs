using System.Data;
using System.Globalization;
using Dapper;
using IAR.MVC10.Models.Utilities;
using Microsoft.Data.SqlClient;

namespace IAR.MVC10.Repositories.Utilities;

public sealed class UtilitiesIndustrialQuotationListRepository : IUtilitiesIndustrialQuotationListRepository
{
    private const string DbSchema = "C358413_imguru";
    private readonly IConfiguration _configuration;
    public UtilitiesIndustrialQuotationListRepository(IConfiguration configuration) => _configuration = configuration;
    private SqlConnection CreateConnection() => new(_configuration.GetConnectionString("InsuranceDb") ?? _configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("InsuranceDb or DefaultConnection connection string is required."));

    public async Task<IReadOnlyList<UtilitiesIndustrialQuotationRow>> GetAllAsync(long loginId, int loginType, bool status, int locationId, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        const int pageSize = 500;
        var all = new List<UtilitiesIndustrialQuotationRow>();
        var seen = new HashSet<long>();
        for (var pageNo = 1; pageNo <= 200; pageNo++)
        {
            var batch = (await db.QueryAsync<UtilitiesIndustrialQuotationRow>(new CommandDefinition(
                $"EXEC [{DbSchema}].[sp_getAll_Utilities_Industrial_QuotationHeader] @p1,@p2,@p3,@p4,@p5,@p6",
                new { p1 = loginId, p2 = loginType, p3 = status, p4 = pageNo, p5 = pageSize, p6 = locationId },
                commandType: CommandType.Text, cancellationToken: ct))).ToList();
            if (batch.Count == 0) break;
            var newIds = 0;
            foreach (var r in batch) { if (seen.Add(r.util_QuoteId)) newIds++; }
            all.AddRange(batch);
            if (newIds == 0) break;                                    // SP ignored the page number
            if (batch.Count < pageSize) break;                         // last page
            if (batch[0].TotalRow > 0 && seen.Count >= batch[0].TotalRow) break;
        }
        var list = all.OrderByDescending(x => x.util_Cdate).GroupBy(x => x.util_QuoteId).Select(g => g.First()).ToList();
        await FillUniqueNumbersAsync(db, list, ct);
        return list;
    }

    public async Task<IReadOnlyList<UtilitiesIndustrialQuotationRow>> SearchAsync(UtilitiesIndustrialQuotationListViewModel m, long loginId, int loginType, bool status, CancellationToken ct)
    {
        var flag = 0; var month = 0; var year = 0; var name = "";
        var from = new DateTime(1800, 1, 1); var to = from;
        var combine = m.CombineFilters;
        var useMonth = combine || m.SearchMode.Equals("Month", StringComparison.OrdinalIgnoreCase);
        var useName = combine || m.SearchMode.Equals("Name", StringComparison.OrdinalIgnoreCase);
        var useDate = combine || m.SearchMode.Equals("Date", StringComparison.OrdinalIgnoreCase);
        if (!combine && !useMonth && !useName && !useDate) throw new InvalidOperationException("Please select a filter option to search.");
        if (useMonth) { if (m.Month is < 1 or > 12) throw new InvalidOperationException("Please select a month."); month = m.Month; year = m.Year; }
        if (useName) { name = (m.Name ?? "").Trim(); if (name.Length == 0) throw new InvalidOperationException("Please enter an insured name."); name = "%" + name + "%"; }
        if (useDate) { if (!DateTime.TryParseExact(m.GenerateDate, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out from)) throw new InvalidOperationException("Please enter a valid date (dd/mm/yyyy)."); to = from.Date.AddDays(1); }
        flag = combine ? 4 : useMonth ? 1 : useName ? 2 : 3;
        if (!useDate) { from = new DateTime(1800, 1, 1); to = from; }
        if (!useMonth) { month = 0; year = 0; }
        if (!useName) name = "";
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        var rows = await db.QueryAsync<UtilitiesIndustrialQuotationRow>(new CommandDefinition(
            $"EXEC [{DbSchema}].[sp_get_Filtered_Fire_Utilities] @p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12",
            new { p1 = flag, p2 = month, p3 = year, p4 = name, p5 = from, p6 = to, p7 = loginId, p8 = loginType, p9 = status, p10 = 1, p11 = 100000, p12 = m.LocationId },
            commandType: CommandType.Text, cancellationToken: ct));
        var list = rows.OrderByDescending(x => x.util_Cdate).GroupBy(x => x.util_QuoteId).Select(g => g.First()).ToList();
        await FillUniqueNumbersAsync(db, list, ct);
        return list;
    }

    // The list procedures do not return UniqueNumber: read it from the header table.
    private static async Task FillUniqueNumbersAsync(SqlConnection db, List<UtilitiesIndustrialQuotationRow> list, CancellationToken ct)
    {
        if (list.Count == 0) return;

        // QuoteId is the identity column of the header table.
        var key = await db.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT QUOTENAME(name) FROM sys.identity_columns WHERE object_id = OBJECT_ID(@table)",
            new { table = $"{DbSchema}.Utilities_Industrial_QuotationHeader_master" }, cancellationToken: ct));
        if (key is null)
            throw new InvalidOperationException("Utilities_Industrial_QuotationHeader_master was not found or has no identity column.");

        var numbers = new Dictionary<long, string>();
        foreach (var ids in list.Select(x => x.util_QuoteId).Chunk(1000))   // SQL Server parameter limit
        {
            var found = await db.QueryAsync<(long Id, string? Number)>(new CommandDefinition(
                $"SELECT CAST({key} AS bigint), UniqueNumber FROM [{DbSchema}].[Utilities_Industrial_QuotationHeader_master] WHERE {key} IN @ids",
                new { ids }, cancellationToken: ct));
            foreach (var x in found) numbers[x.Id] = x.Number ?? "";
        }

        foreach (var row in list)
            if (numbers.TryGetValue(row.util_QuoteId, out var number)) row.UniqueNumber = number;
    }

    public async Task<IReadOnlyList<UtilitiesIndustrialQuotationDetailRow>> GetDetailsAsync(long quoteId, bool status, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        var rows = await db.QueryAsync<UtilitiesIndustrialQuotationDetailRow>(new CommandDefinition(
            $"EXEC [{DbSchema}].[sp_get_Utilities_Industrial_Quotation_master_byQuoteId] @p1,@p2",
            new { p1 = quoteId, p2 = status }, commandType: CommandType.Text, cancellationToken: ct));
        return rows.OrderByDescending(x => x.util_CDate).ToList();
    }

    public async Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct)
    {
        var details = await GetDetailsAsync(quoteId, status, ct);
        return details.Select(x => (long?)x.util_QuotationID).FirstOrDefault(x => x.HasValue);
    }

    public async Task DeleteQuoteAsync(long quoteId, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        await db.ExecuteAsync(new CommandDefinition($"EXEC [{DbSchema}].[SP_Delete_Utilities_Industrial_QuotationHeader_Master] @p1,@p2", new { p1 = quoteId, p2 = false }, commandType: CommandType.Text, cancellationToken: ct));
    }

    public async Task DeleteDetailAsync(long quotationId, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        await db.ExecuteAsync(new CommandDefinition($"EXEC [{DbSchema}].[SP_Delete_Utilities_Industrial_Quotation_master] @p1,@p2", new { p1 = quotationId, p2 = false }, commandType: CommandType.Text, cancellationToken: ct));
    }
}
