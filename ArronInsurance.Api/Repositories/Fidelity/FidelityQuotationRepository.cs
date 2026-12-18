using System.Data;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs.Fidelity;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.Fidelity;

public sealed class FidelityQuotationRepository : IFidelityQuotationRepository
{
    private const int CommandTimeoutSeconds = 60;
    private readonly string _connectionString;

    public FidelityQuotationRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");
    }

    public async Task<FidelityQuotationSaveResponse> CreateAsync(
        FidelityQuotationSaveRequest request,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        var parameters = ToParameters(request, accessContext);
        await using var connection = new SqlConnection(_connectionString);
        var row = await connection.QuerySingleAsync<SaveRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_FIDELITY_QUOTATION_SAVE,
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        return ToSaveResponse(row);
    }

    public async Task<FidelityQuotationSaveResponse?> UpdateAsync(
        long quoteId,
        long quotationId,
        FidelityQuotationSaveRequest request,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        var expectedRowVersion = ParseRowVersion(request.RowVersion);
        var parameters = ToParameters(request, accessContext);
        parameters.Add("@QuoteId", quoteId, DbType.Int64);
        parameters.Add("@QuotationId", quotationId, DbType.Int64);
        parameters.Add("@ExpectedRowVersion", expectedRowVersion, DbType.Binary, size: 8);

        await using var connection = new SqlConnection(_connectionString);
        try
        {
            var row = await connection.QuerySingleOrDefaultAsync<SaveRow>(
                new CommandDefinition(
                    StoredProcedureNames.SP_FIDELITY_QUOTATION_UPDATE,
                    parameters,
                    commandType: CommandType.StoredProcedure,
                    commandTimeout: CommandTimeoutSeconds,
                    cancellationToken: cancellationToken));
            return row is null ? null : ToSaveResponse(row);
        }
        catch (SqlException exception) when (exception.Number == 51304)
        {
            throw new FidelityQuotationConcurrencyException();
        }
    }

    public async Task<FidelityQuotationDetails?> GetAsync(
        long quoteId,
        long quotationId,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        var row = await connection.QuerySingleOrDefaultAsync<QuotationRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_FIDELITY_QUOTATION_GET_BY_ID,
                new
                {
                    QuoteId = quoteId,
                    QuotationId = quotationId,
                    accessContext.ActorId
                },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        return row is null ? null : ToDetails(row);
    }

    public async Task<FidelityQuotationListPage> GetListAsync(
        int page,
        int pageSize,
        string? search,
        DateOnly? generatedFrom,
        DateOnly? generatedTo,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        var parameters = new DynamicParameters();
        parameters.Add("@ActorId", accessContext.ActorId, DbType.Int64);
        parameters.Add(
            "@LocationId",
            accessContext.LocationId == 0 ? 0 : accessContext.LocationId,
            DbType.Int32);
        parameters.Add("@Page", page, DbType.Int32);
        parameters.Add("@PageSize", pageSize, DbType.Int32);
        parameters.Add(
            "@Search",
            string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
            DbType.String,
            size: 200);
        parameters.Add(
            "@GeneratedFrom",
            generatedFrom?.ToDateTime(TimeOnly.MinValue),
            DbType.Date);
        parameters.Add(
            "@GeneratedTo",
            generatedTo?.ToDateTime(TimeOnly.MinValue),
            DbType.Date);

        await using var connection = new SqlConnection(_connectionString);
        using var results = await connection.QueryMultipleAsync(
            new CommandDefinition(
                StoredProcedureNames.SP_FIDELITY_QUOTATION_LIST,
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        var totalCount = await results.ReadSingleAsync<long>();
        var items = (await results.ReadAsync<ListRow>())
            .Select(row => new FidelityQuotationListItem(
                row.QuoteId,
                row.QuotationId,
                row.LocationId,
                row.QuoteNumber,
                row.InsuredName,
                row.InsuranceCompanyId,
                DateOnly.FromDateTime(row.InceptionDate),
                DateOnly.FromDateTime(row.ExpiryDate),
                row.TotalSumInsured,
                row.NetPayablePremium,
                row.Status,
                row.CreatedOn,
                row.GeneratedOn))
            .AsList();
        return new FidelityQuotationListPage(page, pageSize, totalCount, items);
    }

    public async Task<bool> ArchiveAsync(
        long quoteId,
        long quotationId,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        return await connection.QuerySingleAsync<bool>(
            new CommandDefinition(
                StoredProcedureNames.SP_FIDELITY_QUOTATION_ARCHIVE,
                new
                {
                    QuoteId = quoteId,
                    QuotationId = quotationId,
                    accessContext.ActorId
                },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
    }

    public async Task<bool> MarkGeneratedAsync(
        long quoteId,
        long quotationId,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        return await connection.QuerySingleAsync<bool>(
            new CommandDefinition(
                StoredProcedureNames.SP_FIDELITY_QUOTATION_MARK_GENERATED,
                new
                {
                    QuoteId = quoteId,
                    QuotationId = quotationId,
                    accessContext.ActorId
                },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
    }

    private static DynamicParameters ToParameters(
        FidelityQuotationSaveRequest request,
        FidelityAccessContext accessContext)
    {
        var parameters = new DynamicParameters();
        parameters.Add("@ActorId", accessContext.ActorId, DbType.Int64);
        parameters.Add(
            "@LocationId",
            accessContext.LocationId == 0
                ? accessContext.AssignedLocationId
                : accessContext.LocationId,
            DbType.Int32);
        parameters.Add("@InsuredName", request.InsuredName.Trim(), DbType.String, size: 300);
        parameters.Add("@InsuredAddress", request.InsuredAddress.Trim(), DbType.String, size: 4000);
        parameters.Add("@CoveredLocation", request.CoveredLocation.Trim(), DbType.String, size: 4000);
        parameters.Add("@EmailAddress", request.EmailAddress?.Trim(), DbType.String, size: 100);
        parameters.Add("@MobileNumber", request.MobileNumber?.Trim(), DbType.String, size: 10);
        parameters.Add("@InsuranceCompanyId", request.InsuranceCompanyId, DbType.Int64);
        parameters.Add("@PreviousPolicyNumber", request.PreviousPolicyNumber?.Trim(), DbType.String, size: 100);
        parameters.Add("@InceptionDate", request.InceptionDate!.Value.ToDateTime(TimeOnly.MinValue), DbType.Date);
        parameters.Add("@ExpiryDate", request.ExpiryDate!.Value.ToDateTime(TimeOnly.MinValue), DbType.Date);
        parameters.Add("@PolicyType", request.PolicyType.Trim(), DbType.String, size: 200);
        parameters.Add("@EmployeeCategory", request.EmployeeCategory.Trim(), DbType.String, size: 500);
        parameters.Add("@EmployeeCount", request.EmployeeCount, DbType.Int32);
        parameters.Add("@PerPersonSumInsured", request.PerPersonSumInsured, DbType.Decimal, precision: 19, scale: 4);
        parameters.Add("@Excess", request.Excess?.Trim(), DbType.String, size: 500);
        parameters.Add("@BasicPremiumRate", request.BasicPremiumRate, DbType.Decimal, precision: 8, scale: 4);
        parameters.Add("@DiscountRate", request.DiscountRate, DbType.Decimal, precision: 5, scale: 2);
        parameters.Add("@Notes", request.Notes?.Trim(), DbType.String, size: 4000);
        return parameters;
    }

    private static byte[] ParseRowVersion(string? rowVersion)
    {
        if (string.IsNullOrWhiteSpace(rowVersion))
            throw new ArgumentException("Reload the Fidelity quotation before updating; its row version is missing.");

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(rowVersion);
        }
        catch (FormatException)
        {
            throw new ArgumentException("The Fidelity quotation row version is invalid.");
        }

        if (bytes.Length != 8)
            throw new ArgumentException("The Fidelity quotation row version is invalid.");
        return bytes;
    }

    private static FidelityQuotationSaveResponse ToSaveResponse(SaveRow row)
        => new(row.QuoteId, row.QuotationId, row.QuoteNumber, row.Status, Convert.ToBase64String(row.RowVersion));

    private static FidelityQuotationDetails ToDetails(QuotationRow row)
        => new(
            row.QuoteId,
            row.QuotationId,
            row.QuoteNumber,
            row.InsuredName,
            row.InsuredAddress,
            row.CoveredLocation,
            row.EmailAddress,
            row.MobileNumber,
            row.InsuranceCompanyId,
            row.PreviousPolicyNumber,
            DateOnly.FromDateTime(row.InceptionDate),
            DateOnly.FromDateTime(row.ExpiryDate),
            row.PolicyType,
            row.EmployeeCategory,
            row.EmployeeCount,
            row.PerPersonSumInsured,
            row.Excess,
            row.BasicPremiumRate,
            row.DiscountRate,
            row.TotalSumInsured,
            row.BasicPremium,
            row.DiscountAmount,
            row.GrossPremium,
            row.GstRate,
            row.GstAmount,
            row.NetPayablePremium,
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
        public string InsuredName { get; set; } = "";
        public string InsuredAddress { get; set; } = "";
        public string CoveredLocation { get; set; } = "";
        public string? EmailAddress { get; set; }
        public string? MobileNumber { get; set; }
        public long InsuranceCompanyId { get; set; }
        public string? PreviousPolicyNumber { get; set; }
        public DateTime InceptionDate { get; set; }
        public DateTime ExpiryDate { get; set; }
        public string PolicyType { get; set; } = "";
        public string EmployeeCategory { get; set; } = "";
        public int EmployeeCount { get; set; }
        public decimal PerPersonSumInsured { get; set; }
        public string? Excess { get; set; }
        public decimal BasicPremiumRate { get; set; }
        public decimal DiscountRate { get; set; }
        public decimal TotalSumInsured { get; set; }
        public decimal BasicPremium { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal GrossPremium { get; set; }
        public decimal GstRate { get; set; }
        public decimal GstAmount { get; set; }
        public decimal NetPayablePremium { get; set; }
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
        public decimal TotalSumInsured { get; set; }
        public decimal NetPayablePremium { get; set; }
        public string Status { get; set; } = "";
        public DateTimeOffset CreatedOn { get; set; }
        public DateTimeOffset? GeneratedOn { get; set; }
    }
}
