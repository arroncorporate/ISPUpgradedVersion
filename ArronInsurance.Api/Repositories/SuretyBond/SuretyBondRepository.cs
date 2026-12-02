using System.Data;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs.SuretyBond;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.SuretyBond;

public sealed class SuretyBondRepository : ISuretyBondRepository
{
    private const int CommandTimeoutSeconds = 60;
    private readonly string _connectionString;

    public SuretyBondRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");
    }

    public async Task<SuretyBondSaveResponse> CreateAsync(
        SuretyBondSaveRequest request,
        long actorId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        var result = await connection.QuerySingleAsync<SaveRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_SURETY_BOND_QUOTE_SAVE,
                ToParameters(request, actorId, includeStatus: false),
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        return ToSaveResponse(result);
    }

    public async Task<SuretyBondSaveResponse?> UpdateAsync(
        long quoteId,
        SuretyBondSaveRequest request,
        long actorId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RowVersion))
            throw new ArgumentException("Reload the quotation before saving; its row version is missing.");

        byte[] rowVersion;
        try
        {
            rowVersion = Convert.FromBase64String(request.RowVersion);
        }
        catch (FormatException)
        {
            throw new ArgumentException("The quotation row version is invalid.");
        }
        if (rowVersion.Length != 8)
            throw new ArgumentException("The quotation row version is invalid.");

        var parameters = ToParameters(request, actorId, includeStatus: true);
        parameters.Add("@QuoteId", quoteId, DbType.Int64);
        parameters.Add("@ExpectedRowVersion", rowVersion, DbType.Binary, size: 8);

        await using var connection = new SqlConnection(_connectionString);
        try
        {
            var result = await connection.QuerySingleAsync<SaveRow>(
                new CommandDefinition(
                    StoredProcedureNames.SP_SURETY_BOND_QUOTE_UPDATE,
                    parameters,
                    commandType: CommandType.StoredProcedure,
                    commandTimeout: CommandTimeoutSeconds,
                    cancellationToken: cancellationToken));
            return ToSaveResponse(result);
        }
        catch (SqlException exception) when (exception.Number is 51105 or 51106)
        {
            return null;
        }
    }

    public async Task<SuretyBondQuoteDetails?> GetAsync(
        long quoteId,
        long actorId,
        CancellationToken cancellationToken,
        long? quotationId = null)
    {
        await using var connection = new SqlConnection(_connectionString);
        var row = await connection.QuerySingleOrDefaultAsync<QuoteRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_SURETY_BOND_QUOTE_GET_BY_ID,
                new { QuoteId = quoteId, ActorId = actorId, QuotationId = quotationId },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        if (row is null)
            return null;

        var documents = await GetDocumentsAsync(quoteId, actorId, cancellationToken);
        return new SuretyBondQuoteDetails(
            row.QuoteId,
            row.QuotationId,
            row.QuoteNumber,
            row.ProjectDetails,
            row.BiddingCompany,
            row.Beneficiary,
            row.RfpLoaDetails,
            row.BeneficiaryAddress,
            row.ContractValue,
            row.ProjectTenor,
            row.TenderId,
            row.BondType,
            row.BondValue,
            row.BondTenor,
            row.Notes ?? string.Empty,
            row.SubmissionDate,
            row.StartDate,
            row.EndDate,
            row.Status,
            row.GeneratedOn,
            row.CreatedOn,
            Convert.ToBase64String(row.RowVersion),
            documents);
    }

    public async Task<SuretyBondQuoteListPage> GetListAsync(
        SuretyBondQuoteListQuery query,
        long actorId,
        CancellationToken cancellationToken)
    {
        var parameters = new DynamicParameters();
        parameters.Add("@ActorId", actorId, DbType.Int64);
        parameters.Add("@Page", query.Page, DbType.Int32);
        parameters.Add("@PageSize", query.PageSize, DbType.Int32);
        parameters.Add("@Search", query.Search, DbType.String, size: 200);
        parameters.Add("@BondType", query.BondType, DbType.String, size: 100);
        parameters.Add("@Status", query.Status, DbType.String, size: 20);
        parameters.Add("@CreatedFrom", query.CreatedFrom?.Date, DbType.Date);
        parameters.Add("@CreatedTo", query.CreatedTo?.Date, DbType.Date);
        parameters.Add("@SubmissionFrom", query.SubmissionFrom?.Date, DbType.Date);
        parameters.Add("@SubmissionTo", query.SubmissionTo?.Date, DbType.Date);

        await using var connection = new SqlConnection(_connectionString);
        using var results = await connection.QueryMultipleAsync(
            new CommandDefinition(
                StoredProcedureNames.SP_SURETY_BOND_QUOTE_LIST,
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        var totalCount = await results.ReadSingleAsync<long>();
        var rows = await results.ReadAsync<QuoteListRow>();
        var quotations = rows
            .Select(row => new SuretyBondQuoteListItem(
                row.QuoteId,
                row.QuotationId,
                row.QuoteNumber,
                row.TenderId,
                row.BiddingCompany,
                row.ContractValue,
                row.Beneficiary,
                row.BondType,
                row.BondValue,
                row.SubmissionDate,
                row.Status,
                row.CreatedOn,
                row.GeneratedOn))
            .AsList();
        return new SuretyBondQuoteListPage(query.Page, query.PageSize, totalCount, quotations);
    }

    public async Task<bool> ArchiveAsync(long quoteId, long actorId, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        try
        {
            await connection.ExecuteAsync(
                new CommandDefinition(
                    StoredProcedureNames.SP_SURETY_BOND_QUOTE_ARCHIVE,
                    new { QuoteId = quoteId, ActorId = actorId },
                    commandType: CommandType.StoredProcedure,
                    commandTimeout: CommandTimeoutSeconds,
                    cancellationToken: cancellationToken));
            return true;
        }
        catch (SqlException exception) when (exception.Number == 51106)
        {
            return false;
        }
    }

    public async Task<bool> MarkGeneratedAsync(long quoteId, long actorId, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        try
        {
            await connection.QuerySingleAsync(
                new CommandDefinition(
                    StoredProcedureNames.SP_SURETY_BOND_QUOTE_MARK_GENERATED,
                    new { QuoteId = quoteId, ActorId = actorId },
                    commandType: CommandType.StoredProcedure,
                    commandTimeout: CommandTimeoutSeconds,
                    cancellationToken: cancellationToken));
            return true;
        }
        catch (SqlException exception) when (exception.Number == 51106)
        {
            return false;
        }
    }

    public async Task<SuretyBondDocumentSaveResponse> AddDocumentAsync(
        long quoteId,
        string documentType,
        string fileName,
        string storageKey,
        string contentType,
        long fileSize,
        long actorId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        var result = await connection.QuerySingleAsync<DocumentSaveRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_SURETY_BOND_DOCUMENT_ADD,
                new
                {
                    QuoteId = quoteId,
                    DocumentType = documentType,
                    OriginalFileName = fileName,
                    StorageKey = storageKey,
                    ContentType = contentType,
                    FileSize = fileSize,
                    ActorId = actorId
                },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        return new SuretyBondDocumentSaveResponse(
            result.DocumentId,
            result.DocumentType,
            result.OriginalFileName,
            result.FileSize);
    }

    public async Task<IReadOnlyList<SuretyBondDocumentDto>> GetDocumentsAsync(
        long quoteId,
        long actorId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        var rows = await connection.QueryAsync<DocumentListRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_SURETY_BOND_DOCUMENT_LIST_BY_QUOTE_ID,
                new { QuoteId = quoteId, ActorId = actorId },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        return rows
            .Select(row => new SuretyBondDocumentDto(
                row.DocumentId,
                row.DocumentType,
                row.OriginalFileName,
                row.ContentType,
                row.FileSize,
                row.UploadedOn))
            .AsList();
    }

    public async Task<SuretyBondDocumentMetadata?> GetDocumentAsync(
        long quoteId,
        long documentId,
        long actorId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        var row = await connection.QuerySingleOrDefaultAsync<DocumentMetadataRow>(
            new CommandDefinition(
                StoredProcedureNames.SP_SURETY_BOND_DOCUMENT_GET_BY_ID,
                new { QuoteId = quoteId, DocumentId = documentId, ActorId = actorId },
                commandType: CommandType.StoredProcedure,
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
        return row is null
            ? null
            : new SuretyBondDocumentMetadata(
                row.DocumentId,
                row.QuoteId,
                row.DocumentType,
                row.OriginalFileName,
                row.StorageKey,
                row.ContentType,
                row.FileSize);
    }

    public async Task<bool> RemoveDocumentAsync(
        long quoteId,
        long documentId,
        long actorId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        try
        {
            await connection.ExecuteAsync(
                new CommandDefinition(
                    StoredProcedureNames.SP_SURETY_BOND_DOCUMENT_REMOVE,
                    new { QuoteId = quoteId, DocumentId = documentId, ActorId = actorId },
                    commandType: CommandType.StoredProcedure,
                    commandTimeout: CommandTimeoutSeconds,
                    cancellationToken: cancellationToken));
            return true;
        }
        catch (SqlException exception) when (exception.Number == 51112)
        {
            return false;
        }
    }

    private static DynamicParameters ToParameters(
        SuretyBondSaveRequest request,
        long actorId,
        bool includeStatus)
    {
        var parameters = new DynamicParameters();
        parameters.Add("@ProjectDetails", request.ProjectDetails?.Trim(), DbType.String);
        parameters.Add("@BiddingCompany", request.BiddingCompany?.Trim(), DbType.String, size: 300);
        parameters.Add("@Beneficiary", request.Beneficiary?.Trim(), DbType.String, size: 300);
        parameters.Add("@RfpLoaDetails", request.RfpLoaDetails?.Trim(), DbType.String);
        parameters.Add("@BeneficiaryAddress", request.BeneficiaryAddress?.Trim(), DbType.String);
        parameters.Add("@ContractValue", request.ContractValue, DbType.Decimal, precision: 19, scale: 4);
        parameters.Add("@ProjectTenor", request.ProjectTenor?.Trim(), DbType.String, size: 100);
        parameters.Add("@TenderId", request.TenderId?.Trim(), DbType.String, size: 100);
        parameters.Add("@BondType", request.BondType?.Trim(), DbType.String, size: 100);
        parameters.Add("@BondValue", request.BondValue, DbType.Decimal, precision: 19, scale: 4);
        parameters.Add("@BondTenor", request.BondTenor?.Trim(), DbType.String, size: 100);
        parameters.Add("@Notes", request.Notes?.Trim(), DbType.String);
        parameters.Add("@SubmissionDate", request.SubmissionDate?.Date, DbType.Date);
        parameters.Add("@StartDate", request.StartDate?.Date, DbType.Date);
        parameters.Add("@EndDate", request.EndDate?.Date, DbType.Date);
        parameters.Add("@ActorId", actorId, DbType.Int64);
        if (includeStatus)
        {
            parameters.Add("@QuotationId", request.QuotationId, DbType.Int64);
            parameters.Add("@Status", request.Status, DbType.String, size: 20);
        }
        return parameters;
    }

    private static SuretyBondSaveResponse ToSaveResponse(SaveRow row)
        => new(row.QuoteId, row.QuotationId, row.QuoteNumber, row.Status, Convert.ToBase64String(row.RowVersion));

    private sealed record SaveRow(long QuoteId, long QuotationId, string QuoteNumber, string Status, byte[] RowVersion);

    private sealed record QuoteRow(
        long QuoteId,
        long QuotationId,
        string QuoteNumber,
        string ProjectDetails,
        string BiddingCompany,
        string Beneficiary,
        string RfpLoaDetails,
        string BeneficiaryAddress,
        decimal? ContractValue,
        string ProjectTenor,
        string TenderId,
        string BondType,
        decimal? BondValue,
        string BondTenor,
        string? Notes,
        DateTime? SubmissionDate,
        DateTime? StartDate,
        DateTime? EndDate,
        string Status,
        DateTime? GeneratedOn,
        long? CreatedBy,
        DateTime CreatedOn,
        long? ModifiedBy,
        DateTime ModifiedOn,
        byte[] RowVersion);

    private sealed record QuoteListRow(
        long QuoteId,
        long QuotationId,
        string QuoteNumber,
        string TenderId,
        string BiddingCompany,
        decimal? ContractValue,
        string Beneficiary,
        string BondType,
        decimal? BondValue,
        DateTime? SubmissionDate,
        string Status,
        long? CreatedBy,
        DateTime CreatedOn,
        DateTime? GeneratedOn);

    private sealed record DocumentSaveRow(
        long DocumentId,
        long QuoteId,
        string DocumentType,
        string OriginalFileName,
        long FileSize);

    private sealed record DocumentListRow(
        long DocumentId,
        long QuoteId,
        string DocumentType,
        string OriginalFileName,
        string ContentType,
        long FileSize,
        long? UploadedBy,
        DateTime UploadedOn);

    private sealed record DocumentMetadataRow(
        long DocumentId,
        long QuoteId,
        string DocumentType,
        string OriginalFileName,
        string StorageKey,
        string ContentType,
        long FileSize,
        byte[]? Checksum);
}
