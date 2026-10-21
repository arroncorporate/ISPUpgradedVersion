using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs.CGL;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories;

public sealed class CglRepository : ICglRepository
{
    private readonly string _connectionString;

    public CglRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");
    }

    public async Task<IReadOnlyList<CglClauseDto>> GetClausesAsync(
        string itemType,
        CancellationToken cancellationToken = default)
    {
        var clauses = new List<CglClauseDto>();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = CreateCommand(
            connection,
            null,
            StoredProcedureNamesOld.SP_GETALL_CGL_CLAUSE_REQUIREMENT_MASTER);
        command.Parameters.Add("@ItemType", SqlDbType.NVarChar, 20).Value = itemType;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            clauses.Add(new CglClauseDto(
                GetInt64(reader, "Id"),
                GetString(reader, "ItemText")));
        }

        return clauses;
    }

    public async Task<IReadOnlyList<CglEmailRecipientDto>> SearchEmailRecipientsAsync(
        string searchTerm,
        CancellationToken cancellationToken = default)
    {
        var recipients = new List<CglEmailRecipientDto>();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = CreateCommand(
            connection,
            null,
            StoredProcedureNamesOld.SP_SEARCH_EMAILMASTER);
        command.Parameters.Add("@SearchTerm", SqlDbType.NVarChar, 400).Value = searchTerm;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            recipients.Add(new CglEmailRecipientDto(
                GetString(reader, "EmailAddress"),
                GetString(reader, "GroupName"),
                GetString(reader, "DisplayName")));
        }

        return recipients;
    }

    public async Task<IReadOnlyList<CglQuoteListItemDto>> GetQuotesAsync(
        CancellationToken cancellationToken = default)
    {
        var quotes = new List<CglQuoteListItemDto>();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = CreateCommand(
            connection,
            null,
            StoredProcedureNamesOld.SP_GETALL_CGL_QUOTATION_FOR_LIST);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            quotes.Add(new CglQuoteListItemDto(
                GetInt32(reader, "CGL_QuoteId"),
                GetString(reader, "QuoteNumber"),
                GetString(reader, "InsuredName"),
                GetDateTimeOffset(reader, "CreatedOn")!.Value,
                GetString(reader, "CreatedByName"),
                GetNullableInt32(reader, "CGL_QuotationId"),
                GetNullableDecimal(reader, "GrossPremiumPayable"),
                GetDateTimeOffset(reader, "SlipGeneratedOn")));
        }

        return quotes;
    }

    public async Task<bool> DeleteQuoteAsync(
        int quoteId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        await using (var existsCommand = connection.CreateCommand())
        {
            existsCommand.Transaction = transaction;
            existsCommand.CommandText = """
                SELECT 1
                FROM C358413_imguru.CGL_Quotation_Header_Master
                WHERE CGL_QuoteId = @CGL_QuoteId AND Status = 1
                """;
            existsCommand.Parameters.Add("@CGL_QuoteId", SqlDbType.Int).Value = quoteId;
            if (await existsCommand.ExecuteScalarAsync(cancellationToken) is null)
                return false;
        }

        await using (var deleteCommand = CreateCommand(
            connection,
            transaction,
            StoredProcedureNamesOld.SP_DELETE_CGL_QUOTATION_HEADER_MASTER))
        {
            deleteCommand.Parameters.Add("@CGL_QuoteId", SqlDbType.Int).Value = quoteId;
            deleteCommand.Parameters.Add("@Status", SqlDbType.Bit).Value = false;
            await deleteCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<CglQuoteResponse?> GetQuoteAsync(
        int quoteId,
        int? quotationId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var header = await GetHeaderAsync(connection, quoteId, cancellationToken);
        if (header is null)
            return null;

        await using var locationsConnection = new SqlConnection(_connectionString);
        await locationsConnection.OpenAsync(cancellationToken);
        var detailTask = GetDetailAsync(connection, quoteId, quotationId, cancellationToken);
        var locationsTask = GetLocationsAsync(locationsConnection, quoteId, cancellationToken);
        await Task.WhenAll(detailTask, locationsTask);
        var detail = await detailTask;
        var locations = await locationsTask;

        return new CglQuoteResponse(
            quoteId,
            header.QuoteNumber,
            detail?.QuotationId,
            header.GroupId,
            header.InsuredName,
            header.Address,
            header.EmailAddress,
            header.MobileNo,
            detail?.InsuranceCompanyId,
            detail?.Occupancy ?? "",
            detail?.InceptionDate,
            detail?.ExpiryDate,
            detail?.SumInsured ?? 0,
            detail?.NetPremium ?? 0,
            detail?.IsGSTApplicable ?? false,
            detail?.GSTPercent,
            detail?.GSTAmount ?? 0,
            detail?.GrossPremiumPayable ?? 0,
            detail?.Notes ?? "",
            detail?.ClauseIds ?? [],
            detail?.SpecialRequirementIds ?? [],
            detail?.SelectedEntityIds ?? [],
            locations);
    }

    public async Task<(int QuoteId, int QuotationId, string QuoteNumber)> SaveQuoteAsync(
        CglQuoteSaveRequest request,
        string actingUser,
        string companyCode,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        if (request.QuotationId.HasValue &&
            !await DetailBelongsToQuoteAsync(
                connection,
                transaction,
                request.QuoteId!.Value,
                request.QuotationId.Value,
                cancellationToken))
        {
            throw new ArgumentException("The selected quotation does not belong to this quote.");
        }

        var (quoteId, quoteNumber) = await SaveHeaderAsync(
            connection,
            transaction,
            request,
            actingUser,
            companyCode,
            cancellationToken);
        var quotationId = await SaveDetailAsync(
            connection,
            transaction,
            quoteId,
            request,
            actingUser,
            cancellationToken);
        await SaveLocationsAsync(
            connection,
            transaction,
            quoteId,
            request.Locations,
            request.SelectedEntityIds,
            actingUser,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return (quoteId, quotationId, quoteNumber);
    }

    public async Task MarkSlipGeneratedAsync(
        int quotationId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = CreateCommand(
            connection,
            null,
            StoredProcedureNamesOld.SP_MARK_CGL_QUOTATION_DETAIL_GENERATED);
        command.Parameters.Add("@CGL_QuotationId", SqlDbType.Int).Value = quotationId;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<CglQuoteHeader?> GetHeaderAsync(
        SqlConnection connection,
        int quoteId,
        CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(
            connection,
            null,
            StoredProcedureNamesOld.SP_GET_CGL_QUOTATION_HEADER_MASTER_BY_QUOTE_ID);
        command.Parameters.Add("@CGL_QuoteId", SqlDbType.Int).Value = quoteId;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            return null;

        return new CglQuoteHeader(
            GetString(reader, "QuoteNumber"),
            GetNullableInt64(reader, "GroupId"),
            GetString(reader, "InsuredName"),
            GetString(reader, "Address"),
            GetString(reader, "EmailAddress"),
            GetString(reader, "MobileNo"));
    }

    private async Task<CglQuoteDetail?> GetDetailAsync(
        SqlConnection connection,
        int quoteId,
        int? quotationId,
        CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(
            connection,
            null,
            StoredProcedureNamesOld.SP_GET_CGL_QUOTATION_DETAIL);
        command.Parameters.Add("@CGL_QuoteId", SqlDbType.Int).Value = quoteId;
        command.Parameters.Add("@CGL_QuotationId", SqlDbType.Int).Value = quotationId.HasValue
            ? quotationId.Value
            : DBNull.Value;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            return null;

        return new CglQuoteDetail(
            GetInt32(reader, "CGL_QuotationId"),
            GetNullableInt64(reader, "InsuranceCompanyId"),
            GetString(reader, "Occupancy"),
            GetDateOnly(reader, "InceptionDate"),
            GetDateOnly(reader, "ExpiryDate"),
            GetNullableDecimal(reader, "SumInsured"),
            GetNullableDecimal(reader, "NetPremium"),
            GetBoolean(reader, "IsGSTApplicable"),
            GetNullableDecimal(reader, "GSTPercent"),
            GetNullableDecimal(reader, "GSTAmount"),
            GetNullableDecimal(reader, "GrossPremiumPayable"),
            GetString(reader, "Notes"),
            ParseIds(GetString(reader, "ClauseIds")),
            ParseIds(GetString(reader, "SpecialRequirementIds")),
            ParseIds(GetString(reader, "SelectedEntityIds")));
    }

    private async Task<IReadOnlyList<CglLocationDto>> GetLocationsAsync(
        SqlConnection connection,
        int quoteId,
        CancellationToken cancellationToken)
    {
        var locations = new List<CglLocationDto>();

        await using var command = CreateCommand(
            connection,
            null,
            StoredProcedureNamesOld.SP_GETALL_CGL_QUOTATION_LOCATION_DETAIL_BY_QUOTE_ID);
        command.Parameters.Add("@CGL_QuoteId", SqlDbType.Int).Value = quoteId;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            locations.Add(new CglLocationDto(
                GetInt64(reader, "Id"),
                GetInt32(reader, "LocationNo"),
                GetInt64(reader, "EntityMigrationMasterId"),
                GetString(reader, "EntityName"),
                GetString(reader, "TypeOfPlant"),
                GetString(reader, "OpsProject"),
                GetString(reader, "Location"),
                GetString(reader, "Site"),
                GetNullableDecimal(reader, "MW_AC"),
                GetNullableDecimal(reader, "LimitInCr"),
                GetNullableDecimal(reader, "AnnualTurnoverInCr")));
        }

        return locations;
    }

    private async Task<bool> DetailBelongsToQuoteAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int quoteId,
        int quotationId,
        CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(
            connection,
            transaction,
            StoredProcedureNamesOld.SP_GET_CGL_QUOTATION_DETAIL);
        command.Parameters.Add("@CGL_QuoteId", SqlDbType.Int).Value = quoteId;
        command.Parameters.Add("@CGL_QuotationId", SqlDbType.Int).Value = quotationId;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken);
    }

    private static async Task<(int QuoteId, string QuoteNumber)> SaveHeaderAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        CglQuoteSaveRequest request,
        string actingUser,
        string companyCode,
        CancellationToken cancellationToken)
    {
        //var generatedQuoteNumber = request.QuoteId.HasValue
        //    ? null
        //    : await GenerateUniqueQuoteNumberAsync(
        //        connection,
        //        transaction,
        //        companyCode,
        //        cancellationToken); hz


        string? generatedQuoteNumber;

        if (request.QuoteId.HasValue)
        {
            generatedQuoteNumber = await GetQuoteNumberIfExistsAsync(
                connection,
                transaction,
                request.QuoteId.Value,
                cancellationToken);

            if (string.IsNullOrWhiteSpace(generatedQuoteNumber))
            {
                generatedQuoteNumber = await GenerateUniqueQuoteNumberAsync(
                    connection,
                    transaction,
                    companyCode,
                    cancellationToken);
            }
        }
        else
        {
            generatedQuoteNumber = await GenerateUniqueQuoteNumberAsync(
                connection,
                transaction,
                companyCode,
                cancellationToken);
        }


        await using var command = CreateCommand(
            connection,
            transaction,
            StoredProcedureNamesOld.SP_SAVE_CGL_QUOTATION_HEADER_MASTER);
        AddReturnValue(command);
        AddParameter(command, "@CGL_QuoteId", SqlDbType.Int, request.QuoteId);
        AddParameter(command, "@ClientType", SqlDbType.NVarChar, "Corporate", 50);
        AddParameter(command, "@ClientId", SqlDbType.BigInt, null);
        AddParameter(command, "@GroupId", SqlDbType.BigInt, request.GroupId);
        AddParameter(command, "@IntermediaryName", SqlDbType.NVarChar, null, 200);
        AddParameter(command, "@InsuredName", SqlDbType.NVarChar, request.InsuredName.Trim(), 300);
        AddParameter(command, "@Address", SqlDbType.NVarChar, request.Address.Trim());
        AddParameter(command, "@EmailAddress", SqlDbType.NVarChar, request.EmailAddress.Trim(), 200);
        AddParameter(command, "@MobileNo", SqlDbType.NVarChar, request.MobileNo.Trim(), 20);
        AddParameter(command, "@FK_DeptID", SqlDbType.BigInt, null);
        AddParameter(command, "@FK_ProductID", SqlDbType.BigInt, 44);
        AddParameter(command, "@Status", SqlDbType.Bit, true);
        AddParameter(command, "@QuoteNumber", SqlDbType.NVarChar, generatedQuoteNumber, 50);
        AddParameter(command, "@ActingUser", SqlDbType.NVarChar, actingUser, 100);

        await command.ExecuteNonQueryAsync(cancellationToken);
        var quoteId = GetReturnedId(command);
        var quoteNumber = generatedQuoteNumber
            ?? await GetQuoteNumberAsync(connection, transaction, quoteId, cancellationToken);

        return (quoteId, quoteNumber);
    }

    private static async Task<string> GenerateUniqueQuoteNumberAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string companyCode,
        CancellationToken cancellationToken)
    {
        var normalizedCompanyCode = companyCode.Trim();
        if (normalizedCompanyCode.Length > 37)
            throw new ArgumentException("The company code is too long to fit in a CGL quote number.");

        for (var attempt = 0; attempt < 10_000; attempt++)
        {
            var quoteNumber = string.Concat(
                DateTime.Now.Year.ToString(CultureInfo.InvariantCulture),
                "RE",
                normalizedCompanyCode,
                "CGL",
                RandomNumberGenerator.GetInt32(0, 10_000).ToString("D4", CultureInfo.InvariantCulture));

            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT TOP (1) 1
                FROM C358413_imguru.CGL_Quotation_Header_Master WITH (UPDLOCK, HOLDLOCK)
                WHERE QuoteNumber = @QuoteNumber;
                """;
            command.Parameters.Add("@QuoteNumber", SqlDbType.NVarChar, 50).Value = quoteNumber;

            if (await command.ExecuteScalarAsync(cancellationToken) is null)
                return quoteNumber;
        }

        throw new InvalidOperationException(
            "Unable to generate an unused CGL quote number after repeated random collisions.");
    }

    private static async Task<string> GetQuoteNumberAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int quoteId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT QuoteNumber
            FROM C358413_imguru.CGL_Quotation_Header_Master
            WHERE CGL_QuoteId = @CGL_QuoteId;
            """;
        command.Parameters.Add("@CGL_QuoteId", SqlDbType.Int).Value = quoteId;

        var quoteNumber = Convert.ToString(
            await command.ExecuteScalarAsync(cancellationToken),
            CultureInfo.InvariantCulture);
        return !string.IsNullOrWhiteSpace(quoteNumber)
            ? quoteNumber
            : throw new InvalidOperationException("The saved quote does not have a quote number.");
    }


    private static async Task<string?> GetQuoteNumberIfExistsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int quoteId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;

        command.CommandText = """
        SELECT NULLIF(LTRIM(RTRIM(QuoteNumber)), '')
        FROM C358413_imguru.CGL_Quotation_Header_Master
        WHERE CGL_QuoteId = @CGL_QuoteId;
        """;

        command.Parameters.Add("@CGL_QuoteId", SqlDbType.Int).Value = quoteId;

        var result = await command.ExecuteScalarAsync(cancellationToken);

        return result == null || result == DBNull.Value
            ? null
            : Convert.ToString(result, CultureInfo.InvariantCulture);
    }

    private static async Task<int> SaveDetailAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int quoteId,
        CglQuoteSaveRequest request,
        string actingUser,
        CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(
            connection,
            transaction,
            StoredProcedureNamesOld.SP_SAVE_CGL_QUOTATION_DETAIL_MASTER);
        AddReturnValue(command);
        AddParameter(command, "@CGL_QuotationId", SqlDbType.Int, request.QuotationId);
        AddParameter(command, "@CGL_QuoteId", SqlDbType.Int, quoteId);
        AddParameter(command, "@InsuranceCompanyId", SqlDbType.BigInt, request.InsuranceCompanyId);
        AddParameter(command, "@Occupancy", SqlDbType.NVarChar, request.Occupancy.Trim(), 500);
        AddParameter(command, "@InceptionDate", SqlDbType.DateTime, ToSqlDate(request.InceptionDate));
        AddParameter(command, "@ExpiryDate", SqlDbType.DateTime, ToSqlDate(request.ExpiryDate));
        AddParameter(command, "@SumInsured", SqlDbType.Decimal, request.SumInsured);
        AddParameter(command, "@NetPremium", SqlDbType.Decimal, request.NetPremium);
        AddParameter(command, "@IsGSTApplicable", SqlDbType.Bit, request.IsGSTApplicable);
        AddParameter(command, "@GSTPercent", SqlDbType.Decimal, request.GSTPercent);
        AddParameter(command, "@GSTAmount", SqlDbType.Decimal, request.GSTAmount);
        AddParameter(command, "@GrossPremiumPayable", SqlDbType.Decimal, request.GrossPremiumPayable);
        AddParameter(command, "@ClauseIds", SqlDbType.NVarChar, JoinIds(request.ClauseIds));
        AddParameter(command, "@SpecialRequirementIds", SqlDbType.NVarChar, JoinIds(request.SpecialRequirementIds));
        AddParameter(command, "@SelectedEntityIds", SqlDbType.NVarChar, JoinIds(request.SelectedEntityIds));
        AddParameter(command, "@Notes", SqlDbType.NVarChar, request.Notes.Trim());
        AddParameter(command, "@ActingUser", SqlDbType.NVarChar, actingUser, 100);

        await command.ExecuteNonQueryAsync(cancellationToken);
        return GetReturnedId(command);
    }

    private static async Task SaveLocationsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int quoteId,
        IReadOnlyList<CglLocationSaveRequest> locations,
        IReadOnlyCollection<long> selectedEntityIds,
        string actingUser,
        CancellationToken cancellationToken)
    {
        var currentIds = await GetCurrentLocationIdsAsync(
            connection,
            transaction,
            quoteId,
            cancellationToken);
        var submittedIds = locations
            .Where(location => location.Id.HasValue)
            .Select(location => location.Id!.Value)
            .ToHashSet();

        if (submittedIds.Any(id => !currentIds.Contains(id)))
            throw new ArgumentException("A location does not belong to this quote.");

        foreach (var removedId in currentIds.Except(submittedIds))
        {
            await using var deleteCommand = CreateCommand(
                connection,
                transaction,
                StoredProcedureNamesOld.SP_DELETE_CGL_QUOTATION_LOCATION_DETAIL);
            deleteCommand.Parameters.Add("@Id", SqlDbType.BigInt).Value = removedId;
            await deleteCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var location in locations)
        {
            if (!selectedEntityIds.Contains(location.EntityMigrationMasterId))
                throw new ArgumentException("Each location company must be selected in the company list.");

            await using var command = CreateCommand(
                connection,
                transaction,
                StoredProcedureNamesOld.SP_SAVE_CGL_QUOTATION_LOCATION_DETAIL);
            AddParameter(command, "@Id", SqlDbType.BigInt, location.Id);
            AddParameter(command, "@CGL_QuoteId", SqlDbType.Int, quoteId);
            AddParameter(command, "@LocationNo", SqlDbType.Int, location.LocationNo);
            AddParameter(command, "@EntityMigrationMasterId", SqlDbType.BigInt, location.EntityMigrationMasterId);
            AddParameter(command, "@TypeOfPlant", SqlDbType.NVarChar, location.TypeOfPlant.Trim(), 100);
            AddParameter(command, "@OpsProject", SqlDbType.NVarChar, location.OpsProject.Trim(), 100);
            AddParameter(command, "@Location", SqlDbType.NVarChar, location.Location.Trim(), 200);
            AddParameter(command, "@Site", SqlDbType.NVarChar, location.Site.Trim(), 200);
            AddParameter(command, "@MW_AC", SqlDbType.Decimal, location.MwAc);
            AddParameter(command, "@LimitInCr", SqlDbType.Decimal, location.LimitInCr);
            AddParameter(command, "@AnnualTurnoverInCr", SqlDbType.Decimal, location.AnnualTurnoverInCr);
            AddParameter(command, "@ActingUser", SqlDbType.NVarChar, actingUser, 100);
            var savedId = await command.ExecuteScalarAsync(cancellationToken);
            if (savedId is null || savedId == DBNull.Value ||
                Convert.ToInt64(savedId, CultureInfo.InvariantCulture) <= 0)
            {
                throw new InvalidOperationException("The location save procedure did not return a valid ID.");
            }
        }
    }

    private static async Task<HashSet<long>> GetCurrentLocationIdsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int quoteId,
        CancellationToken cancellationToken)
    {
        var ids = new HashSet<long>();
        await using var command = CreateCommand(
            connection,
            transaction,
            StoredProcedureNamesOld.SP_GETALL_CGL_QUOTATION_LOCATION_DETAIL_BY_QUOTE_ID);
        command.Parameters.Add("@CGL_QuoteId", SqlDbType.Int).Value = quoteId;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            ids.Add(GetInt64(reader, "Id"));

        return ids;
    }

    private static SqlCommand CreateCommand(
        SqlConnection connection,
        SqlTransaction? transaction,
        string procedureName)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = procedureName;
        command.CommandType = CommandType.StoredProcedure;
        return command;
    }

    private static void AddReturnValue(SqlCommand command)
    {
        command.Parameters.Add("@ReturnValue", SqlDbType.Int).Direction = ParameterDirection.ReturnValue;
    }

    private static void AddParameter(
        SqlCommand command,
        string name,
        SqlDbType type,
        object? value,
        int size = 0)
    {
        var parameter = size > 0
            ? command.Parameters.Add(name, type, size)
            : command.Parameters.Add(name, type);
        parameter.Value = value ?? DBNull.Value;
    }

    private static int GetReturnedId(SqlCommand command)
    {
        var id = Convert.ToInt32(command.Parameters["@ReturnValue"].Value, CultureInfo.InvariantCulture);
        return id > 0 ? id : throw new InvalidOperationException("The stored procedure did not return a valid ID.");
    }

    private static string JoinIds(IEnumerable<long> ids)
        => string.Join(",", ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));

    private static IReadOnlyList<long> ParseIds(string value)
        => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(id => long.Parse(id, CultureInfo.InvariantCulture))
            .ToArray();

    private static DateTime? ToSqlDate(DateOnly? value)
        => value?.ToDateTime(TimeOnly.MinValue);

    private static long GetInt64(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal) ? 0 : Convert.ToInt64(record.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    private static long? GetNullableInt64(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal) ? null : Convert.ToInt64(record.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    private static int GetInt32(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal) ? 0 : Convert.ToInt32(record.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    private static int? GetNullableInt32(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal)
            ? null
            : Convert.ToInt32(record.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    private static decimal? GetNullableDecimal(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal) ? null : Convert.ToDecimal(record.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    private static bool GetBoolean(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return !record.IsDBNull(ordinal) && Convert.ToBoolean(record.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    private static DateOnly? GetDateOnly(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal)
            ? null
            : DateOnly.FromDateTime(Convert.ToDateTime(record.GetValue(ordinal), CultureInfo.InvariantCulture));
    }

    private static DateTimeOffset? GetDateTimeOffset(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        if (record.IsDBNull(ordinal))
            return null;

        var value = Convert.ToDateTime(record.GetValue(ordinal), CultureInfo.InvariantCulture);
        return new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Local));
    }

    private static string GetString(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal) ? "" : Convert.ToString(record.GetValue(ordinal), CultureInfo.InvariantCulture) ?? "";
    }

    private sealed record CglQuoteHeader(
        string QuoteNumber,
        long? GroupId,
        string InsuredName,
        string Address,
        string EmailAddress,
        string MobileNo);

    private sealed record CglQuoteDetail(
        int QuotationId,
        long? InsuranceCompanyId,
        string Occupancy,
        DateOnly? InceptionDate,
        DateOnly? ExpiryDate,
        decimal? SumInsured,
        decimal? NetPremium,
        bool IsGSTApplicable,
        decimal? GSTPercent,
        decimal? GSTAmount,
        decimal? GrossPremiumPayable,
        string Notes,
        IReadOnlyList<long> ClauseIds,
        IReadOnlyList<long> SpecialRequirementIds,
        IReadOnlyList<long> SelectedEntityIds);
}
