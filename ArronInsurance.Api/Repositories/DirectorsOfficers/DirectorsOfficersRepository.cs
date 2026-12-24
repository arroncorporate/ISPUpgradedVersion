using System.Data;
using System.Text.Json;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs.DirectorsOfficers;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.DirectorsOfficers;

public sealed class DirectorsOfficersRepository : IDirectorsOfficersRepository
{
    private const int CommandTimeoutSeconds = 60;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string _connectionString;

    public DirectorsOfficersRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");
    }

    public async Task<IReadOnlyList<DirectorsOfficersOptionDto>> GetOptionsAsync(
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        var rows = await connection.QueryAsync<OptionRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_DIRECTORS_OFFICERS_OPTION_LIST,
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        return rows
            .Select(row => new DirectorsOfficersOptionDto(
                row.OptionId,
                row.Category,
                row.OptionName,
                row.DisplayOrder))
            .AsList();
    }

    public async Task<DirectorsOfficersSaveResponse> CreateAsync(
        DirectorsOfficersQuoteSaveRequest request,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        var parameters = ToParameters(request, accessContext);
        parameters.Add(
            "@NewQuoteLocationId",
            accessContext.LocationId == 0 ? accessContext.AssignedLocationId : accessContext.LocationId,
            DbType.Int32);

        await using var connection = new SqlConnection(_connectionString);
        var row = await connection.QuerySingleAsync<SaveRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_DIRECTORS_OFFICERS_QUOTE_SAVE,
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        return ToSaveResponse(row);
    }

    public async Task<DirectorsOfficersSaveResponse?> UpdateAsync(
        long quoteId,
        long quotationId,
        DirectorsOfficersQuoteSaveRequest request,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RowVersion))
            throw new ArgumentException("Reload the quotation before saving; its row version is missing.");

        byte[] expectedRowVersion;
        try
        {
            expectedRowVersion = Convert.FromBase64String(request.RowVersion);
        }
        catch (FormatException)
        {
            throw new ArgumentException("The quotation row version is invalid.");
        }
        if (expectedRowVersion.Length != 8)
            throw new ArgumentException("The quotation row version is invalid.");

        var parameters = ToParameters(request, accessContext);
        parameters.Add("@QuoteId", quoteId, DbType.Int64);
        parameters.Add("@QuotationId", quotationId, DbType.Int64);
        parameters.Add("@ExpectedRowVersion", expectedRowVersion, DbType.Binary, size: 8);
        parameters.Add("@LoginType", accessContext.LoginType, DbType.Int32);
        parameters.Add("@LocationId", accessContext.LocationId, DbType.Int32);

        await using var connection = new SqlConnection(_connectionString);
        try
        {
            var row = await connection.QuerySingleAsync<SaveRow>(
                new CommandDefinition(
                    StoredProcedureNames.SP_DIRECTORS_OFFICERS_QUOTE_UPDATE,
                    parameters,
                    commandType: CommandType.StoredProcedure,
                    commandTimeout: CommandTimeoutSeconds,
                    cancellationToken: cancellationToken));
            return ToSaveResponse(row);
        }
        catch (SqlException exception) when (exception.Number is 51204 or 51205)
        {
            return null;
        }
    }

    public async Task<DirectorsOfficersQuoteDetails?> GetAsync(
        long quoteId,
        DirectorsOfficersAccessContext accessContext,
        long? quotationId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        var row = await connection.QuerySingleOrDefaultAsync<QuoteRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_DIRECTORS_OFFICERS_QUOTE_GET_BY_ID,
                new
                {
                    QuoteId = quoteId,
                    ActorId = accessContext.ActorId,
                    LoginType = accessContext.LoginType,
                    LocationId = accessContext.LocationId,
                    QuotationId = quotationId
                },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        if (row is null)
            return null;

        var options = JsonSerializer.Deserialize<List<DirectorsOfficersOptionSelection>>(
            row.OptionsJson,
            JsonOptions) ?? throw new InvalidOperationException("The saved D&O option data is invalid.");
        return new DirectorsOfficersQuoteDetails(
            row.QuoteId,
            row.QuotationId,
            row.QuoteNumber,
            row.InsuredName,
            row.Address,
            row.EmailAddress,
            row.MobileNumber,
            row.InsuranceCompanyId,
            row.PolicyType,
            row.PendingPriorDate,
            row.InceptionDate,
            row.ExpiryDate,
            row.AdditionalInsured,
            row.Occupation,
            row.Territory,
            row.Jurisdiction,
            row.Deductibles,
            row.QuoteCapacity,
            row.PlacementType,
            row.TreatyLeadReinsurer,
            row.FacultativeLeadReinsurer,
            row.RiSlip,
            row.IntermediaryDetails,
            row.PrimaryLimit,
            row.ExcessLimit,
            row.SideALimit,
            row.SideBLimit,
            row.SideCLimit,
            row.SideDLimit,
            row.NetPremium,
            row.GstIncluded,
            row.GstAmount,
            row.GrossPremiumPayable,
            row.Notes,
            row.Status,
            row.CreatedOn,
            row.GeneratedOn,
            Convert.ToBase64String(row.RowVersion),
            options);
    }

    public async Task<DirectorsOfficersQuoteListPage> GetListAsync(
        int page,
        int pageSize,
        string? search,
        DateTime? generatedFrom,
        DateTime? generatedTo,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        var parameters = new DynamicParameters();
        AddAccessParameters(parameters, accessContext);
        parameters.Add("@Page", page, DbType.Int32);
        parameters.Add("@PageSize", pageSize, DbType.Int32);
        parameters.Add("@Search", string.IsNullOrWhiteSpace(search) ? null : search.Trim(), DbType.String, size: 200);
        parameters.Add("@GeneratedFrom", generatedFrom?.Date, DbType.Date);
        parameters.Add("@GeneratedTo", generatedTo?.Date, DbType.Date);

        await using var connection = new SqlConnection(_connectionString);
        using var results = await connection.QueryMultipleAsync(
            new CommandDefinition(
                StoredProcedureNames.SP_DIRECTORS_OFFICERS_QUOTE_LIST,
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        var totalCount = await results.ReadSingleAsync<long>();
        var rows = await results.ReadAsync<QuoteListRow>();
        var quotations = rows.Select(row => new DirectorsOfficersQuoteListItem(
            row.QuoteId,
            row.QuotationId,
            row.QuoteNumber,
            row.InsuredName,
            row.InsuranceCompanyId,
            row.InceptionDate,
            row.ExpiryDate,
            row.PrimaryLimit,
            row.GrossPremiumPayable,
            row.Status,
            row.CreatedOn,
            row.GeneratedOn,
            row.CreatedByName)).AsList();
        return new DirectorsOfficersQuoteListPage(page, pageSize, totalCount, quotations);
    }

    private static void AddAccessParameters(
        DynamicParameters parameters,
        DirectorsOfficersAccessContext accessContext)
    {
        parameters.Add("@ActorId", accessContext.ActorId, DbType.Int64);
        parameters.Add("@LoginType", accessContext.LoginType, DbType.Int32);
        parameters.Add("@LocationId", accessContext.LocationId, DbType.Int32);
    }

    public async Task<bool> DeleteAsync(
        long quoteId,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        return await connection.QuerySingleAsync<bool>(
            new CommandDefinition(
                StoredProcedureNames.SP_DIRECTORS_OFFICERS_QUOTE_DELETE,
                new
                {
                    QuoteId = quoteId,
                    ActorId = accessContext.ActorId,
                    LoginType = accessContext.LoginType,
                    LocationId = accessContext.LocationId
                },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
    }

    public async Task<bool> MarkGeneratedAsync(
        long quoteId,
        long quotationId,
        DirectorsOfficersAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        return await connection.QuerySingleAsync<bool>(
            new CommandDefinition(
                StoredProcedureNames.SP_DIRECTORS_OFFICERS_QUOTE_MARK_GENERATED,
                new
                {
                    QuoteId = quoteId,
                    QuotationId = quotationId,
                    ActorId = accessContext.ActorId,
                    LoginType = accessContext.LoginType,
                    LocationId = accessContext.LocationId
                },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
    }

    private static DynamicParameters ToParameters(
        DirectorsOfficersQuoteSaveRequest request,
        DirectorsOfficersAccessContext accessContext)
    {
        var parameters = new DynamicParameters();
        parameters.Add("@ActorId", accessContext.ActorId, DbType.Int64);
        parameters.Add("@InsuredName", request.InsuredName.Trim(), DbType.String, size: 300);
        parameters.Add("@Address", request.Address.Trim(), DbType.String, size: 4000);
        parameters.Add("@EmailAddress", EmptyToNull(request.EmailAddress), DbType.String, size: 100);
        parameters.Add("@MobileNumber", EmptyToNull(request.MobileNumber), DbType.String, size: 10);
        parameters.Add("@InsuranceCompanyId", request.InsuranceCompanyId, DbType.Int64);
        parameters.Add("@PolicyType", request.PolicyType.Trim(), DbType.String, size: 200);
        parameters.Add("@PendingPriorDate", EmptyToNull(request.PendingPriorDate), DbType.String, size: 200);
        parameters.Add("@InceptionDate", request.InceptionDate!.Value.Date, DbType.Date);
        parameters.Add("@ExpiryDate", request.ExpiryDate!.Value.Date, DbType.Date);
        parameters.Add("@AdditionalInsured", EmptyToNull(request.AdditionalInsured), DbType.String, size: 1000);
        parameters.Add("@Occupation", EmptyToNull(request.Occupation), DbType.String, size: 1000);
        parameters.Add("@Territory", EmptyToNull(request.Territory), DbType.String, size: 2000);
        parameters.Add("@Jurisdiction", EmptyToNull(request.Jurisdiction), DbType.String, size: 2000);
        parameters.Add("@Deductibles", EmptyToNull(request.Deductibles), DbType.String, size: -1);
        parameters.Add("@QuoteCapacity", EmptyToNull(request.QuoteCapacity), DbType.String, size: 500);
        parameters.Add("@PlacementType", EmptyToNull(request.PlacementType), DbType.String, size: 50);
        parameters.Add("@TreatyLeadReinsurer", EmptyToNull(request.TreatyLeadReinsurer), DbType.String, size: 500);
        parameters.Add("@FacultativeLeadReinsurer", EmptyToNull(request.FacultativeLeadReinsurer), DbType.String, size: 500);
        parameters.Add("@RiSlip", EmptyToNull(request.RiSlip), DbType.String, size: 1000);
        parameters.Add("@IntermediaryDetails", EmptyToNull(request.IntermediaryDetails), DbType.String, size: 4000);
        parameters.Add("@PrimaryLimit", request.PrimaryLimit, DbType.Decimal, precision: 19, scale: 4);
        parameters.Add("@ExcessLimit", EmptyToNull(request.ExcessLimit), DbType.String, size: 500);
        parameters.Add("@SideALimit", EmptyToNull(request.SideALimit), DbType.String, size: 500);
        parameters.Add("@SideBLimit", EmptyToNull(request.SideBLimit), DbType.String, size: 500);
        parameters.Add("@SideCLimit", EmptyToNull(request.SideCLimit), DbType.String, size: 500);
        parameters.Add("@SideDLimit", EmptyToNull(request.SideDLimit), DbType.String, size: 500);
        parameters.Add("@NetPremium", request.NetPremium, DbType.Decimal, precision: 19, scale: 4);
        parameters.Add("@GstIncluded", request.GstIncluded, DbType.Boolean);
        parameters.Add("@GstAmount", request.GstAmount, DbType.Decimal, precision: 19, scale: 4);
        parameters.Add("@GrossPremiumPayable", request.GrossPremiumPayable, DbType.Decimal, precision: 19, scale: 4);
        parameters.Add("@Notes", EmptyToNull(request.Notes), DbType.String, size: 4000);
        parameters.Add("@OptionsJson", JsonSerializer.Serialize(request.Options, JsonOptions), DbType.String, size: -1);
        return parameters;
    }

    private static string? EmptyToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DirectorsOfficersSaveResponse ToSaveResponse(SaveRow row)
        => new(row.QuoteId, row.QuotationId, row.QuoteNumber, row.Status, Convert.ToBase64String(row.RowVersion));

    private sealed record OptionRow(long OptionId, string Category, string OptionName, int DisplayOrder);
    private sealed record SaveRow(long QuoteId, long QuotationId, string QuoteNumber, string Status, byte[] RowVersion);
    private sealed record QuoteRow(
        long QuoteId, long QuotationId, string QuoteNumber, string InsuredName, string Address,
        string? EmailAddress, string? MobileNumber, long InsuranceCompanyId, string PolicyType,
        string? PendingPriorDate, DateTime InceptionDate, DateTime ExpiryDate, string? AdditionalInsured,
        string? Occupation, string? Territory, string? Jurisdiction, string? Deductibles,
        string? QuoteCapacity, string? PlacementType, string? TreatyLeadReinsurer,
        string? FacultativeLeadReinsurer, string? RiSlip, string? IntermediaryDetails,
        decimal PrimaryLimit, string? ExcessLimit, string? SideALimit, string? SideBLimit,
        string? SideCLimit, string? SideDLimit, decimal NetPremium, bool GstIncluded,
        decimal GstAmount, decimal GrossPremiumPayable, string? Notes, string OptionsJson,
        string Status, DateTime CreatedOn, DateTime? GeneratedOn, byte[] RowVersion);
    private sealed record QuoteListRow(
        long QuoteId, long QuotationId, string QuoteNumber, string InsuredName,
        long InsuranceCompanyId, DateTime InceptionDate, DateTime ExpiryDate,
        decimal PrimaryLimit, decimal GrossPremiumPayable, string Status,
        DateTime CreatedOn, DateTime? GeneratedOn, string CreatedByName);
}
