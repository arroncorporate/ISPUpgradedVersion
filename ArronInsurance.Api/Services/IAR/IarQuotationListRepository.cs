using System.Data;
using Dapper;
using IAR.MVC10.Models.IAR;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IAR.MVC10.Services.IAR;

public sealed class IarQuotationListRepository : IIarQuotationListRepository
{
    private readonly IConfiguration _configuration;

    public IarQuotationListRepository(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private SqlConnection Connection => new(
        _configuration.GetConnectionString("InsuranceDb")
        ?? _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("InsuranceDb or DefaultConnection connection string is required."));

    public async Task<IReadOnlyList<IarQuotationListRow>> GetAllAsync(
        long loginId, int loginType, bool status, int startRow, int endRow,
        int locationId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        var rows = await db.QueryAsync<IarQuotationListRow>(new CommandDefinition(
            "EXEC [C358413_imguru].[sp_getAll_IAR_QuotationHeader] @LoginId,@LoginType,@Status,@StartRow,@EndRow,@LocationID",
            new { LoginId = loginId, LoginType = loginType, Status = status, StartRow = startRow, EndRow = endRow, LocationID = locationId },
            commandType: CommandType.Text,
            cancellationToken: ct));

        //return rows.OrderByDescending(x => x.IAR_Cdate).ToList();

        var result = rows.ToList();

        var uniqueNumbers = await GetUniqueNumbersAsync(
            result.Select(x => x.IAR_QuoteId), ct);

        foreach (var row in result)
        {
            if (uniqueNumbers.TryGetValue(row.IAR_QuoteId, out var number))
                row.UniqueNumber = number;
        }

        return result.OrderByDescending(x => x.IAR_Cdate).ToList();
    }

    public async Task<IReadOnlyList<IarQuotationListRow>> GetFilteredAsync(
        int flag, int month, int year, string name,
        DateTime fromDate, DateTime toDate,
        long loginId, int loginType, bool status,
        int startRow, int endRow, int locationId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        var rows = await db.QueryAsync<IarQuotationListRow>(new CommandDefinition(
            "EXEC [C358413_imguru].[sp_get_Filtered_Fire_IAR] @Flag,@Month,@Year,@Name,@FromDate,@ToDate,@LoginId,@LoginType,@Status,@StartRow,@EndRow,@LocationID",
            new
            {
                Flag = flag,
                Month = month,
                Year = year,
                Name = name,
                FromDate = fromDate,
                ToDate = toDate,
                LoginId = loginId,
                LoginType = loginType,
                Status = status,
                StartRow = startRow,
                EndRow = endRow,
                LocationID = locationId
            },
            commandType: CommandType.Text,
            cancellationToken: ct));

        //return rows.OrderByDescending(x => x.IAR_Cdate).ToList();

        var result = rows.ToList();

        var uniqueNumbers = await GetUniqueNumbersAsync(
            result.Select(x => x.IAR_QuoteId), ct);

        foreach (var row in result)
        {
            if (uniqueNumbers.TryGetValue(row.IAR_QuoteId, out var number))
                row.UniqueNumber = number;
        }

        return result.OrderByDescending(x => x.IAR_Cdate).ToList();
    }

    public async Task<IReadOnlyList<IarQuotationDetailRow>> GetDetailsAsync(
        long quoteId, bool status, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        var rows = await db.QueryAsync<IarQuotationDetailRow>(new CommandDefinition(
            "EXEC [C358413_imguru].[sp_get_IAR_Quotation_master_byQuoteId] @QuoteId,@Status",
            new { QuoteId = quoteId, Status = status },
            commandType: CommandType.Text,
            cancellationToken: ct));

        return rows.ToList();
    }

    public async Task DeleteQuotationAsync(long quoteId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);
        await db.ExecuteAsync(new CommandDefinition(
            "EXEC [C358413_imguru].[sp_delete_IAR_QuotationHeader_Master] @QuoteId,@Status",
            new { QuoteId = quoteId, Status = false },
            commandType: CommandType.Text,
            cancellationToken: ct));
    }

    public async Task DeleteQuotationDetailAsync(long quotationId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);
        await db.ExecuteAsync(new CommandDefinition(
            "EXEC [C358413_imguru].[sp_delete_IAR_Quotation_master] @QuotationId,@Status",
            new { QuotationId = quotationId, Status = false },
            commandType: CommandType.Text,
            cancellationToken: ct));
    }

    public async Task<IReadOnlyList<SelectLocationRow>> GetLocationsAsync(CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        var rows = await db.QueryAsync<SelectLocationRow>(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Get_Location_Master]",
            commandType: CommandType.Text,
            cancellationToken: ct));

        return rows.ToList();
    }

    private async Task<Dictionary<long, string>> GetUniqueNumbersAsync(
    IEnumerable<long> quoteIds,
    CancellationToken ct)
    {
        var ids = quoteIds.Distinct().ToArray();

        if (ids.Length == 0)
            return new Dictionary<long, string>();

        await using var db = Connection;
        await db.OpenAsync(ct);

        var rows = await db.QueryAsync<(long IAR_QuoteId, string? UniqueNumber)>(
            new CommandDefinition(
                """
            SELECT IAR_QuoteId, UniqueNumber
            FROM [C358413_imguru].[IAR_QuotationHeader_Master]
            WHERE IAR_QuoteId IN @QuoteIds
            """,
                new { QuoteIds = ids },
                cancellationToken: ct));

        return rows
            .GroupBy(x => x.IAR_QuoteId)
            .ToDictionary(
                g => g.Key,
                g => g.First().UniqueNumber ?? "");
    }
}
