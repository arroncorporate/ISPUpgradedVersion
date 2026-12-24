using System.Data;
using System.Xml.Linq;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs.Cyber;
using ArronInsurance.Api.Services.Cyber;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.Cyber;

public sealed class CyberRepository : ICyberRepository
{
    private const int CommandTimeoutSeconds = 60;
    private readonly string _connectionString;

    public CyberRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");
    }

    public async Task<IReadOnlyList<CyberOptionDto>> GetOptionsAsync(CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        var rows = await connection.QueryAsync<OptionRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_GETALL_CYBER_OPTION_MASTER,
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        return rows.Select(row => new CyberOptionDto(
            row.OptionId,
            row.Category,
            row.Code,
            row.Name,
            row.DisplayOrder,
            row.HasResponse,
            row.DefaultResponse)).AsList();
    }

    public async Task<CyberQuotationSaveResponse> CreateAsync(
        CyberQuotationSaveRequest request,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        var parameters = ToParameters(request, accessContext);
        parameters.Add("@NewQuoteLocationId",
            accessContext.LocationId == 0 ? accessContext.AssignedLocationId : accessContext.LocationId,
            DbType.Int32);
        await using var connection = new SqlConnection(_connectionString);
        var row = await connection.QuerySingleAsync<SaveRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_SAVE_CYBER_QUOTATION_HEADER_MASTER,
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        return ToSaveResponse(row);
    }

    public async Task<CyberQuotationSaveResponse?> UpdateAsync(
        long quoteId,
        long quotationId,
        CyberQuotationSaveRequest request,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        var rowVersion = ParseRowVersion(request.RowVersion);
        var parameters = ToParameters(request, accessContext);
        parameters.Add("@QuoteId", quoteId, DbType.Int64);
        parameters.Add("@QuotationId", quotationId, DbType.Int64);
        parameters.Add("@ExpectedRowVersion", rowVersion, DbType.Binary, size: 8);
        AddLocationParameters(parameters, accessContext);

        await using var connection = new SqlConnection(_connectionString);
        try
        {
            var row = await connection.QuerySingleAsync<SaveRow>(
                new CommandDefinition(
                    StoredProcedureNames.SP_UPDATE_CYBER_QUOTATION_HEADER_MASTER,
                    parameters,
                    commandType: CommandType.StoredProcedure,
                    commandTimeout: CommandTimeoutSeconds,
                    cancellationToken: cancellationToken));
            return ToSaveResponse(row);
        }
        catch (SqlException exception) when (exception.Number == 51602)
        {
            throw new CyberQuotationConcurrencyException();
        }
        catch (SqlException exception) when (exception.Number == 51609)
        {
            return null;
        }
    }

    public async Task<CyberQuotationDetails?> GetAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        using var results = await connection.QueryMultipleAsync(
            new CommandDefinition(
                StoredProcedureNames.SP_GET_CYBER_QUOTATION_HEADER_MASTER_BY_QUOTE_ID,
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
        var row = await results.ReadSingleOrDefaultAsync<QuoteRow>();
        if (row is null)
            return null;

        var options = (await results.ReadAsync<CyberOptionSelection>()).AsList();

        return new CyberQuotationDetails(
            row.QuoteId,
            row.QuotationId,
            row.QuoteNumber,
            row.InsuredName,
            row.InsuredAddress,
            row.EmailAddress,
            row.MobileNumber,
            row.InsuranceCompanyId,
            row.BusinessActivity,
            row.Territory,
            row.Jurisdiction,
            row.Turnover,
            row.Trigger,
            row.Defence,
            row.RetroactiveDate,
            row.InceptionDate,
            row.ExpiryDate,
            row.LimitOfLiability,
            row.Claims,
            row.Notes,
            row.Status,
            row.CreatedOn,
            row.GeneratedOn,
            Convert.ToBase64String(row.RowVersion),
            row.RevenueFileName,
            row.RevenueFileContentType,
            row.RevenueFileSize,
            row.NetPremium,
            row.GstIncluded,
            row.GstRate,
            row.GstAmount,
            row.GrossPremiumPayable,
            options);
    }

    public async Task<CyberQuotationListPage> GetListAsync(
        CyberQuotationListQuery query,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        var parameters = new DynamicParameters();
        AddAccessParameters(parameters, accessContext);
        parameters.Add("Page", query.Page);
        parameters.Add("PageSize", query.PageSize);
        parameters.Add("Search", query.Search?.Trim());
        parameters.Add("Status", query.Status);
        parameters.Add("CreatedFrom", query.CreatedFrom?.Date);
        parameters.Add("CreatedTo", query.CreatedTo?.Date);
        if (query.GeneratedFrom.HasValue)
            parameters.Add("GeneratedFrom", query.GeneratedFrom.Value.Date);
        if (query.GeneratedTo.HasValue)
            parameters.Add("GeneratedTo", query.GeneratedTo.Value.Date);
        await using var connection = new SqlConnection(_connectionString);
        using var results = await connection.QueryMultipleAsync(
            new CommandDefinition(
                StoredProcedureNames.SP_GETALL_CYBER_QUOTATION_FOR_LIST,
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        var totalCount = await results.ReadSingleAsync<long>();
        var rows = await results.ReadAsync<QuoteListRow>();
        var quotations = rows.Select(row => new CyberQuotationListItem(
            row.QuoteId,
            row.QuotationId,
            row.QuoteNumber,
            row.InsuredName,
            row.LimitOfLiability,
            row.Status,
            row.GeneratedOn,
            row.CreatedByName,
            row.GrossPremiumPayable)).AsList();
        return new CyberQuotationListPage(query.Page, query.PageSize, totalCount, quotations);
    }

    public async Task<bool> ArchiveAsync(
        long quoteId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        try
        {
            await connection.ExecuteAsync(
                new CommandDefinition(
                    StoredProcedureNames.SP_DELETE_CYBER_QUOTATION_HEADER_MASTER,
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
            return true;
        }
        catch (SqlException exception) when (exception.Number == 51603)
        {
            return false;
        }
    }

    public async Task<bool> MarkGeneratedAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        try
        {
            await connection.ExecuteAsync(
                new CommandDefinition(
                    StoredProcedureNames.SP_MARK_CYBER_QUOTATION_DETAIL_GENERATED,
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
            return true;
        }
        catch (SqlException exception) when (exception.Number == 51604)
        {
            return false;
        }
    }

    public async Task<string?> SaveRevenueFileAsync(
        long quoteId,
        long quotationId,
        CyberRevenueFileResponse file,
        string storageKey,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        try
        {
            return await connection.QuerySingleAsync<string?>(
                new CommandDefinition(
                    StoredProcedureNames.SP_SAVE_CYBER_REVENUE_FILE_METADATA,
                    new
                    {
                        QuoteId = quoteId,
                        QuotationId = quotationId,
                        ActorId = accessContext.ActorId,
                        LoginType = accessContext.LoginType,
                        LocationId = accessContext.LocationId,
                        OriginalFileName = file.OriginalFileName,
                        StorageKey = storageKey,
                        ContentType = file.ContentType,
                        FileSize = file.FileSize
                    },
                    commandType: CommandType.StoredProcedure,
                    commandTimeout: CommandTimeoutSeconds,
                    cancellationToken: cancellationToken));
        }
        catch (SqlException exception) when (exception.Number == 51605)
        {
            throw new KeyNotFoundException("The Cyber quotation was not found or is not editable.");
        }
    }

    public async Task<CyberRevenueFileMetadata?> GetRevenueFileAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        return await connection.QuerySingleOrDefaultAsync<CyberRevenueFileMetadata>(
            new CommandDefinition(
                StoredProcedureNames.SP_GET_CYBER_QUOTATION_HEADER_MASTER_BY_QUOTE_ID,
                new
                {
                    QuoteId = quoteId,
                    QuotationId = quotationId,
                    ActorId = accessContext.ActorId,
                    LoginType = accessContext.LoginType,
                    LocationId = accessContext.LocationId,
                    RevenueFileOnly = true
                },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
    }

    public async Task<CyberRevenueFileMetadata?> DeleteRevenueFileAsync(
        long quoteId,
        long quotationId,
        CyberAccessContext accessContext,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        try
        {
            return await connection.QuerySingleOrDefaultAsync<CyberRevenueFileMetadata>(
                new CommandDefinition(
                    StoredProcedureNames.SP_DELETE_CYBER_REVENUE_FILE_METADATA,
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
        catch (SqlException exception) when (exception.Number == 51606)
        {
            return null;
        }
    }

    private static DynamicParameters ToParameters(
        CyberQuotationSaveRequest request,
        CyberAccessContext accessContext)
    {
        var parameters = new DynamicParameters();
        parameters.Add("@ActorId", accessContext.ActorId, DbType.Int64);
        parameters.Add("@InsuredName", request.InsuredName.Trim(), DbType.String, size: 300);
        parameters.Add("@InsuredAddress", request.InsuredAddress.Trim(), DbType.String, size: 4000);
        parameters.Add("@EmailAddress", request.EmailAddress.Trim(), DbType.String, size: 100);
        parameters.Add("@MobileNumber", request.MobileNumber.Trim(), DbType.String, size: 10);
        parameters.Add("@InsuranceCompanyId", request.InsuranceCompanyId, DbType.Int64);
        parameters.Add("@BusinessActivity", EmptyToNull(request.BusinessActivity), DbType.String, size: 1000);
        parameters.Add("@Territory", EmptyToNull(request.Territory), DbType.String, size: 2000);
        parameters.Add("@Jurisdiction", EmptyToNull(request.Jurisdiction), DbType.String, size: 2000);
        parameters.Add("@Turnover", EmptyToNull(request.Turnover), DbType.String, size: 200);
        parameters.Add("@Trigger", EmptyToNull(request.Trigger), DbType.String, size: 200);
        parameters.Add("@Defence", EmptyToNull(request.Defence), DbType.String, size: 500);
        parameters.Add("@RetroactiveDate", request.RetroactiveDate?.Date, DbType.Date);
        parameters.Add("@InceptionDate", request.InceptionDate?.Date, DbType.Date);
        parameters.Add("@ExpiryDate", request.ExpiryDate?.Date, DbType.Date);
        parameters.Add("@LimitOfLiability", EmptyToNull(request.LimitOfLiability), DbType.String, size: 500);
        parameters.Add("@Claims", EmptyToNull(request.Claims), DbType.String, size: 2000);
        parameters.Add("@Notes", EmptyToNull(request.Notes), DbType.String, size: 4000);
        parameters.Add("@NetPremium", request.NetPremium, DbType.Decimal, precision: 19, scale: 2);
        parameters.Add("@GstIncluded", request.GstIncluded, DbType.Boolean);
        parameters.Add("@OptionsXml", SerializeOptionsXml(request.Options), DbType.Xml);
        return parameters;
    }

    private static void AddAccessParameters(
        DynamicParameters parameters,
        CyberAccessContext accessContext)
    {
        parameters.Add("@ActorId", accessContext.ActorId, DbType.Int64);
        AddLocationParameters(parameters, accessContext);
    }

    private static void AddLocationParameters(
        DynamicParameters parameters,
        CyberAccessContext accessContext)
    {
        parameters.Add("@LoginType", accessContext.LoginType, DbType.Int32);
        parameters.Add("@LocationId", accessContext.LocationId, DbType.Int32);
    }

    private static string SerializeOptionsXml(IReadOnlyList<CyberOptionSelection> options)
        => new XElement(
            "Options",
            options.Select(option =>
                new XElement(
                    "Option",
                    new XAttribute("OptionId", option.OptionId),
                    new XAttribute("Selected", option.Selected),
                    option.Response is null ? null : new XElement("Response", option.Response))))
            .ToString(SaveOptions.DisableFormatting);

    private static byte[] ParseRowVersion(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Reload the quotation before saving; its row version is missing.");
        byte[] rowVersion;
        try
        {
            rowVersion = Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            throw new ArgumentException("The quotation row version is invalid.");
        }
        if (rowVersion.Length != 8)
            throw new ArgumentException("The quotation row version is invalid.");
        return rowVersion;
    }

    private static string? EmptyToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static CyberQuotationSaveResponse ToSaveResponse(SaveRow row)
        => new(
            row.QuoteId,
            row.QuotationId,
            row.QuoteNumber,
            row.Status,
            Convert.ToBase64String(row.RowVersion),
            row.NetPremium,
            row.GstIncluded,
            row.GstRate,
            row.GstAmount,
            row.GrossPremiumPayable);

    private sealed record OptionRow(
        long OptionId,
        string Category,
        string Code,
        string Name,
        int DisplayOrder,
        bool HasResponse,
        string? DefaultResponse);

    private sealed record SaveRow(
        long QuoteId,
        long QuotationId,
        string QuoteNumber,
        string Status,
        byte[] RowVersion,
        decimal? NetPremium,
        bool GstIncluded,
        decimal GstRate,
        decimal? GstAmount,
        decimal? GrossPremiumPayable);

    private sealed record QuoteRow(
        long QuoteId,
        long QuotationId,
        string QuoteNumber,
        string InsuredName,
        string InsuredAddress,
        string EmailAddress,
        string MobileNumber,
        long InsuranceCompanyId,
        string? BusinessActivity,
        string? Territory,
        string? Jurisdiction,
        string? Turnover,
        string? Trigger,
        string? Defence,
        DateTime? RetroactiveDate,
        DateTime InceptionDate,
        DateTime ExpiryDate,
        string? LimitOfLiability,
        string? Claims,
        string? Notes,
        string Status,
        DateTime CreatedOn,
        DateTime? GeneratedOn,
        byte[] RowVersion,
        string? RevenueFileName,
        string? RevenueFileContentType,
        long? RevenueFileSize,
        decimal? NetPremium,
        bool GstIncluded,
        decimal GstRate,
        decimal? GstAmount,
        decimal? GrossPremiumPayable);

    private sealed class QuoteListRow
    {
        public QuoteListRow() { }

        public long QuoteId { get; set; }
        public long QuotationId { get; set; }
        public string QuoteNumber { get; set; } = string.Empty;
        public string InsuredName { get; set; } = string.Empty;
        public string? BusinessActivity { get; set; }
        public string? Turnover { get; set; }
        public DateTime? InceptionDate { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public string? LimitOfLiability { get; set; }
        public decimal? GrossPremiumPayable { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime? CreatedOn { get; set; }
        public DateTime? GeneratedOn { get; set; }
        public string? CreatedByName { get; set; }
    }
}
