using System.Data;
using System.Globalization;
using Dapper;
using IAR.MVC10.Models.FireIndustrial;
using Microsoft.Data.SqlClient;

namespace IAR.MVC10.Repositories.FireIndustrial;

public sealed class FireIndustrialQuotationListRepository : IFireIndustrialQuotationListRepository
{
    private const string DbSchema = "C358413_imguru";
    private readonly IConfiguration _configuration;
    public FireIndustrialQuotationListRepository(IConfiguration configuration) => _configuration = configuration;
    private SqlConnection CreateConnection() => new(_configuration.GetConnectionString("InsuranceDb") ?? _configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("InsuranceDb or DefaultConnection connection string is required."));

    public async Task<IReadOnlyList<FireIndustrialQuotationRow>> GetAllAsync(long loginId, int loginType, bool status, int locationId, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        const int pageSize = 500;
        var all = new List<FireIndustrialQuotationRow>();
        var seen = new HashSet<long>();
        for (var pageNo = 1; pageNo <= 200; pageNo++)
        {
            var batch = (await db.QueryAsync<FireIndustrialQuotationRow>(new CommandDefinition(
                $"EXEC [{DbSchema}].[sp_getAll_Fire_Industrial_QuotationHeader] @p1,@p2,@p3,@p4,@p5,@p6",
                new { p1 = loginId, p2 = loginType, p3 = status, p4 = pageNo, p5 = pageSize, p6 = locationId },
                commandType: CommandType.Text, cancellationToken: ct))).ToList();
            if (batch.Count == 0) break;
            var newIds = 0;
            foreach (var r in batch) { if (seen.Add(r.fire_QuoteId)) newIds++; }
            all.AddRange(batch);
            if (newIds == 0) break;                                    // SP ignored the page number
            if (batch.Count < pageSize) break;                         // last page
            if (batch[0].TotalRow > 0 && seen.Count >= batch[0].TotalRow) break;
        }
        var list = all.OrderByDescending(x => x.Fire_CDate).GroupBy(x => x.fire_QuoteId).Select(g => g.First()).ToList();
        await FillUniqueAndOccupancyAsync(db, list);
        return list;
    }

    public async Task<IReadOnlyList<FireIndustrialQuotationRow>> SearchAsync(FireIndustrialQuotationListViewModel m, long loginId, int loginType, bool status, CancellationToken ct)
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
        var rows = await db.QueryAsync<FireIndustrialQuotationRow>(new CommandDefinition(
            $"EXEC [{DbSchema}].[sp_get_Filtered_Fire_Industrial] @p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12",
            new { p1 = flag, p2 = month, p3 = year, p4 = name, p5 = from, p6 = to, p7 = loginId, p8 = loginType, p9 = status, p10 = 1, p11 = 100000, p12 = m.LocationId },
            commandType: CommandType.Text, cancellationToken: ct));
        var result = rows.OrderByDescending(x => x.Fire_CDate).GroupBy(x => x.fire_QuoteId).Select(g => g.First()).ToList();
        await FillUniqueAndOccupancyAsync(db, result);
        return result;
    }

    // The list stored procedures do not return UniqueNumber / fire_Occupancy, so bind them from the saved tables.
    private async Task FillUniqueAndOccupancyAsync(SqlConnection db, List<FireIndustrialQuotationRow> rows)
    {
        var ids = rows.Where(r => string.IsNullOrWhiteSpace(r.UniqueNumber) || string.IsNullOrWhiteSpace(r.fire_Occupancy)).Select(r => r.fire_QuoteId).Distinct().ToList();
        if (ids.Count == 0) return;
        var data = (await db.QueryAsync<(long QuoteId, string? UniqueNumber, string? Occupancy)>(
            $@"SELECT h.fire_QuoteId, h.UniqueNumber,
                      (SELECT TOP 1 d.fire_Occupancy FROM [{DbSchema}].[Fire_Industrial_Quotation_master] d
                       WHERE d.fk_fire_QuoteId = h.fire_QuoteId ORDER BY d.fire_QuotationId DESC) AS Occupancy
               FROM [{DbSchema}].[Fire_Industrial_QuotationHeader_Master] h WHERE h.fire_QuoteId IN @ids",
            new { ids })).ToDictionary(x => x.QuoteId);
        foreach (var r in rows)
        {
            if (!data.TryGetValue(r.fire_QuoteId, out var d)) continue;
            if (string.IsNullOrWhiteSpace(r.UniqueNumber)) r.UniqueNumber = d.UniqueNumber ?? "";
            if (string.IsNullOrWhiteSpace(r.fire_Occupancy)) r.fire_Occupancy = d.Occupancy ?? "";
        }
    }

    public async Task<IReadOnlyList<FireIndustrialQuotationDetailRow>> GetDetailsAsync(long quoteId, bool status, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        var rows = await db.QueryAsync<FireIndustrialQuotationDetailRow>(new CommandDefinition(
            $"EXEC [{DbSchema}].[sp_get_Fire_Industrial_Quotation_master_byQuoteId] @p1,@p2",
            new { p1 = quoteId, p2 = status }, commandType: CommandType.Text, cancellationToken: ct));
        return rows.OrderByDescending(x => x.fire_CDate).ToList();
    }

    public async Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct)
    {
        var details = await GetDetailsAsync(quoteId, status, ct);
        return details.Select(x => (long?)x.fire_QuotationId).FirstOrDefault(x => x.HasValue);
    }

    public async Task DeleteQuoteAsync(long quoteId, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        await db.ExecuteAsync(new CommandDefinition($"UPDATE [{DbSchema}].[Fire_Industrial_QuotationHeader_Master] SET fire_Status=0 WHERE fire_QuoteId=@quoteId", new { quoteId }, cancellationToken: ct));
    }

    public async Task DeleteDetailAsync(long quotationId, CancellationToken ct)
    {
        await using var db = CreateConnection(); await db.OpenAsync(ct);
        await db.ExecuteAsync(new CommandDefinition($"DELETE FROM [{DbSchema}].[Fire_Industrial_Claim_Exp] WHERE QuotationId=@quotationId; DELETE FROM [{DbSchema}].[Fire_Industrial_Quotation_master_location_wise] WHERE fire_QuotationId=@quotationId; DELETE FROM [{DbSchema}].[Fire_Industrial_Quotation_master] WHERE fire_QuotationId=@quotationId", new { quotationId }, cancellationToken: ct));
    }
}
