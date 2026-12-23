using System.Data;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs.Money;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.Money;

public sealed class MoneyQuotationRepository : IMoneyQuotationRepository
{
    private const int CommandTimeoutSeconds = 60;
    private readonly string _connectionString;

    public MoneyQuotationRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");
    }

    public async Task<MoneyQuotationSaveResponse> CreateAsync(
        MoneyQuotationSaveRequest request,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        var row = await connection.QuerySingleAsync<SaveRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_MONEY_QUOTATION_SAVE,
                ToParameters(request, accessContext),
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        return ToSaveResponse(row);
    }

    public async Task<MoneyQuotationSaveResponse?> UpdateAsync(
        long quoteId,
        long quotationId,
        MoneyQuotationSaveRequest request,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        var parameters = ToParameters(request, accessContext, resolveLocation: false);
        parameters.Add("@LoginType", accessContext.LoginType, DbType.Int32);
        parameters.Add("@QuoteId", quoteId, DbType.Int64);
        parameters.Add("@QuotationId", quotationId, DbType.Int64);
        parameters.Add("@ExpectedRowVersion", ParseRowVersion(request.RowVersion), DbType.Binary, size: 8);

        await using var connection = new SqlConnection(_connectionString);
        try
        {
            var row = await connection.QuerySingleOrDefaultAsync<SaveRow>(
                new CommandDefinition(
                    StoredProcedureNames.SP_MONEY_QUOTATION_UPDATE,
                    parameters,
                    commandType: CommandType.StoredProcedure,
                    commandTimeout: CommandTimeoutSeconds,
                    cancellationToken: cancellationToken));
            return row is null ? null : ToSaveResponse(row);
        }
        catch (SqlException exception) when (exception.Number == 51404)
        {
            throw new MoneyQuotationConcurrencyException();
        }
    }

    public async Task<MoneyQuotationDetails?> GetAsync(
        long quoteId,
        long quotationId,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        var row = await connection.QuerySingleOrDefaultAsync<QuotationRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_MONEY_QUOTATION_GET_BY_ID,
                new
                {
                    QuoteId = quoteId,
                    QuotationId = quotationId,
                    accessContext.ActorId,
                    accessContext.LoginType,
                    accessContext.LocationId
                },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        return row is null ? null : ToDetails(row);
    }

    public async Task<MoneyQuotationListPage> GetListAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        DateOnly? generatedFrom,
        DateOnly? generatedTo,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        var parameters = new DynamicParameters();
        parameters.Add("@ActorId", accessContext.ActorId, DbType.Int64);
        parameters.Add("@LoginType", accessContext.LoginType, DbType.Int32);
        parameters.Add("@LocationId", accessContext.LocationId, DbType.Int32);
        parameters.Add("@Page", page, DbType.Int32);
        parameters.Add("@PageSize", pageSize, DbType.Int32);
        parameters.Add(
            "@Search",
            string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
            DbType.String,
            size: 200);
        parameters.Add(
            "@Status",
            string.IsNullOrWhiteSpace(status) ? null : status.Trim(),
            DbType.String,
            size: 20);
        parameters.Add("@GeneratedFrom", generatedFrom, DbType.Date);
        parameters.Add("@GeneratedTo", generatedTo, DbType.Date);

        await using var connection = new SqlConnection(_connectionString);
        using var results = await connection.QueryMultipleAsync(
            new CommandDefinition(
                StoredProcedureNames.SP_MONEY_QUOTATION_LIST,
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        var totalCount = await results.ReadSingleAsync<long>();
        var items = (await results.ReadAsync<ListRow>())
            .Select(row => new MoneyQuotationListItem(
                row.QuoteId,
                row.QuotationId,
                row.LocationId,
                row.QuoteNumber,
                row.InsuredName,
                row.InsuranceCompanyId,
                DateOnly.FromDateTime(row.InceptionDate),
                DateOnly.FromDateTime(row.ExpiryDate),
                row.TotalPremium,
                row.NetPremium,
                row.Status,
                row.CreatedOn,
                row.GeneratedOn,
                row.TotalSumInsured,
                row.CreatedByName))
            .AsList();
        return new MoneyQuotationListPage(page, pageSize, totalCount, items);
    }

    public async Task<bool> ArchiveAsync(
        long quoteId,
        long quotationId,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        return await connection.QuerySingleAsync<bool>(
            new CommandDefinition(
                StoredProcedureNames.SP_MONEY_QUOTATION_ARCHIVE,
                new
                {
                    QuoteId = quoteId,
                    QuotationId = quotationId,
                    accessContext.ActorId,
                    accessContext.LoginType,
                    accessContext.LocationId
                },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
    }

    public async Task<bool> MarkGeneratedAsync(
        long quoteId,
        long quotationId,
        MoneyAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        return await connection.QuerySingleAsync<bool>(
            new CommandDefinition(
                StoredProcedureNames.SP_MONEY_QUOTATION_MARK_GENERATED,
                new
                {
                    QuoteId = quoteId,
                    QuotationId = quotationId,
                    accessContext.ActorId,
                    accessContext.LoginType,
                    accessContext.LocationId
                },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
    }

    private static DynamicParameters ToParameters(
        MoneyQuotationSaveRequest request,
        MoneyAccessContext accessContext,
        bool resolveLocation = true)
    {
        var parameters = new DynamicParameters();
        parameters.Add("@ActorId", accessContext.ActorId, DbType.Int64);
        parameters.Add(
            "@LocationId",
            resolveLocation && accessContext.LocationId == 0
                ? accessContext.AssignedLocationId
                : accessContext.LocationId,
            DbType.Int32);
        parameters.Add("@InsuredName", request.InsuredName.Trim(), DbType.String, size: 300);
        parameters.Add("@CoInsured", request.CoInsured?.Trim(), DbType.String, size: 500);
        parameters.Add("@InsuredAddress", request.InsuredAddress.Trim(), DbType.String, size: 4000);
        parameters.Add("@InsuranceCompanyId", request.InsuranceCompanyId, DbType.Int64);
        parameters.Add("@InceptionDate", request.InceptionDate!.Value.ToDateTime(TimeOnly.MinValue), DbType.Date);
        parameters.Add("@ExpiryDate", request.ExpiryDate!.Value.ToDateTime(TimeOnly.MinValue), DbType.Date);
        parameters.Add("@NatureOfWork", request.NatureOfWork.Trim(), DbType.String, size: 1000);
        parameters.Add("@TollsCovered", request.TollsCovered?.Trim(), DbType.String, size: 2000);
        parameters.Add("@RiskLocation", request.RiskLocation?.Trim(), DbType.String, size: 4000);
        parameters.Add("@AddOnCovers", request.AddOnCovers?.Trim(), DbType.String, size: 2000);
        parameters.Add("@Excess", request.Excess?.Trim(), DbType.String, size: 1000);
        parameters.Add("@SingleDayAddress", request.SingleDayAddress?.Trim(), DbType.String, size: 4000);
        parameters.Add("@SingleDayLimit", request.SingleDayLimit, DbType.Decimal, precision: 19, scale: 2);
        parameters.Add("@TransitAddress", request.TransitAddress?.Trim(), DbType.String, size: 4000);
        parameters.Add("@AnnualTransitLimit", request.AnnualTransitLimit, DbType.Decimal, precision: 19, scale: 2);
        parameters.Add("@SafeAddress", request.SafeAddress?.Trim(), DbType.String, size: 4000);
        parameters.Add("@SafeLimit", request.SafeLimit, DbType.Decimal, precision: 19, scale: 2);
        parameters.Add("@TillAddress", request.TillAddress?.Trim(), DbType.String, size: 4000);
        parameters.Add("@TillLimit", request.TillLimit, DbType.Decimal, precision: 19, scale: 2);
        parameters.Add("@TransitRatePerThousand", request.TransitRatePerThousand, DbType.Decimal, precision: 10, scale: 4);
        parameters.Add("@SrccRatePerThousand", request.SrccRatePerThousand, DbType.Decimal, precision: 10, scale: 4);
        parameters.Add("@TerrorismRatePerThousand", request.TerrorismRatePerThousand, DbType.Decimal, precision: 10, scale: 4);
        parameters.Add("@SafeRatePercent", request.SafeRatePercent, DbType.Decimal, precision: 10, scale: 4);
        parameters.Add("@TillRatePercent", request.TillRatePercent, DbType.Decimal, precision: 10, scale: 4);
        parameters.Add("@Notes", request.Notes?.Trim(), DbType.String, size: 4000);
        return parameters;
    }

    private static byte[] ParseRowVersion(string? rowVersion)
    {
        if (string.IsNullOrWhiteSpace(rowVersion))
            throw new ArgumentException("Reload the Money quotation before updating; its row version is missing.");

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(rowVersion);
        }
        catch (FormatException)
        {
            throw new ArgumentException("The Money quotation row version is invalid.");
        }

        if (bytes.Length != 8)
            throw new ArgumentException("The Money quotation row version is invalid.");
        return bytes;
    }

    private static MoneyQuotationSaveResponse ToSaveResponse(SaveRow row)
        => new(row.QuoteId, row.QuotationId, row.QuoteNumber, row.Status, Convert.ToBase64String(row.RowVersion));

    private static MoneyQuotationDetails ToDetails(QuotationRow row)
        => new(
            row.QuoteId,
            row.QuotationId,
            row.LocationId,
            row.QuoteNumber,
            row.InsuredName,
            row.CoInsured,
            row.InsuredAddress,
            row.InsuranceCompanyId,
            DateOnly.FromDateTime(row.InceptionDate),
            DateOnly.FromDateTime(row.ExpiryDate),
            row.NatureOfWork,
            row.TollsCovered,
            row.RiskLocation,
            row.AddOnCovers,
            row.Excess,
            row.SingleDayAddress,
            row.SingleDayLimit,
            row.TransitAddress,
            row.AnnualTransitLimit,
            row.SafeAddress,
            row.SafeLimit,
            row.TillAddress,
            row.TillLimit,
            row.TransitRatePerThousand,
            row.SrccRatePerThousand,
            row.TerrorismRatePerThousand,
            row.SafeRatePercent,
            row.TillRatePercent,
            row.TransitPremium,
            row.SrccPremium,
            row.TerrorismPremium,
            row.SafePremium,
            row.TillPremium,
            row.TotalPremium,
            row.GstRate,
            row.GstAmount,
            row.NetPremium,
            row.Notes,
            row.Status,
            row.CreatedOn,
            row.GeneratedOn,
            Convert.ToBase64String(row.RowVersion));

    private class SaveRow
    {
        public long QuoteId { get; set; }
        public long QuotationId { get; set; }
        public string QuoteNumber { get; set; } = "";
        public string Status { get; set; } = "";
        public byte[] RowVersion { get; set; } = [];
    }

    private sealed class QuotationRow : SaveRow
    {
        public int LocationId { get; set; }
        public string InsuredName { get; set; } = "";
        public string? CoInsured { get; set; }
        public string InsuredAddress { get; set; } = "";
        public long InsuranceCompanyId { get; set; }
        public DateTime InceptionDate { get; set; }
        public DateTime ExpiryDate { get; set; }
        public string NatureOfWork { get; set; } = "";
        public string? TollsCovered { get; set; }
        public string? RiskLocation { get; set; }
        public string? AddOnCovers { get; set; }
        public string? Excess { get; set; }
        public string? SingleDayAddress { get; set; }
        public decimal SingleDayLimit { get; set; }
        public string? TransitAddress { get; set; }
        public decimal AnnualTransitLimit { get; set; }
        public string? SafeAddress { get; set; }
        public decimal SafeLimit { get; set; }
        public string? TillAddress { get; set; }
        public decimal TillLimit { get; set; }
        public decimal TransitRatePerThousand { get; set; }
        public decimal SrccRatePerThousand { get; set; }
        public decimal TerrorismRatePerThousand { get; set; }
        public decimal SafeRatePercent { get; set; }
        public decimal TillRatePercent { get; set; }
        public decimal TransitPremium { get; set; }
        public decimal SrccPremium { get; set; }
        public decimal TerrorismPremium { get; set; }
        public decimal SafePremium { get; set; }
        public decimal TillPremium { get; set; }
        public decimal TotalPremium { get; set; }
        public decimal GstRate { get; set; }
        public decimal GstAmount { get; set; }
        public decimal NetPremium { get; set; }
        public string? Notes { get; set; }
        public DateTimeOffset CreatedOn { get; set; }
        public DateTimeOffset? GeneratedOn { get; set; }
    }

    private sealed class ListRow
    {
        public long QuoteId { get; set; }
        public long QuotationId { get; set; }
        public int LocationId { get; set; }
        public string QuoteNumber { get; set; } = "";
        public string InsuredName { get; set; } = "";
        public long InsuranceCompanyId { get; set; }
        public DateTime InceptionDate { get; set; }
        public DateTime ExpiryDate { get; set; }
        public decimal TotalPremium { get; set; }
        public decimal NetPremium { get; set; }
        public string Status { get; set; } = "";
        public DateTimeOffset CreatedOn { get; set; }
        public DateTimeOffset? GeneratedOn { get; set; }
        public decimal TotalSumInsured { get; set; }
        public string CreatedByName { get; set; } = "";
    }
}
