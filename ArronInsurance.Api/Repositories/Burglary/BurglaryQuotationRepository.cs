using System.Data;
using ArronInsurance.Api.DTOs.Burglary;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.Burglary;

public sealed class BurglaryQuotationRepository : IBurglaryQuotationRepository
{
    private const string Schema = "C358413_imguru";
    private const int CommandTimeoutSeconds = 60;
    private const int BurglaryProductId = 48;
    private static readonly IReadOnlyDictionary<string, string> ClauseNames =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["first-loss-25"] = "First Loss Basis @25%",
            ["first-loss-50"] = "First Loss Basis @50%",
            ["theft-cover"] = "Theft Cover",
            ["rsmd-cover"] = "RSMD Cover",
            ["larceny"] = "Larceny",
            ["robbery-cover"] = "Robbery Cover",
            ["local-public-authorities"] = "Local/Public Authorities Clause",
            ["designation-property"] = "Designation of Property Clause",
            ["held-in-trust"] = "Held In Trust Clause",
            ["agreed-bank"] = "Agreed Bank Clause",
            ["floater-cover"] = "Floater Cover",
            ["declaration"] = "Declaration Clause"
        };

    private readonly string _connectionString;

    public BurglaryQuotationRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");
    }

    public async Task<BurglaryQuotationListPage> GetQuotationsAsync(
        BurglaryQuotationListQuery query,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        var (filterSql, filterParameters) = BuildListFilter(query);
        var accountTree = loginType == 1
            ? ""
            : """
              AccountTree AS
              (
                  SELECT [PK_Loginid]
                  FROM [C358413_imguru].[User_Login_master]
                  WHERE [PK_Loginid] = @ActingUserId

                  UNION ALL

                  SELECT Child.[PK_Loginid]
                  FROM [C358413_imguru].[User_Login_master] AS Child
                  INNER JOIN AccountTree AS Parent
                      ON Parent.[PK_Loginid] = Child.[FK_underAccID]
              ),
              """;
        var accountFilter = loginType == 1
            ? ""
            : "AND H.fk_LoginId IN (SELECT [PK_Loginid] FROM AccountTree)";
        var cte = $"""
            WITH {accountTree}
            RankedQuotations AS
            (
                SELECT H.PK_QuoteId AS QuoteId,
                       C.PK_QuotationId AS QuotationId,
                       H.FK_LocationID AS LocationId,
                       ISNULL(H.Burglary_QuoteNumber, N'') AS QuoteNumber,
                       ISNULL(H.Burglary_InsuredName, N'') AS InsuredName,
                       ISNULL(U.login_FirstName, N'') AS CreatedByName,
                       H.Burglary_Cdate AS CreatedOn,
                       C.Burglary_Premium_Pay AS PremiumPayable,
                       CASE WHEN UPPER(ISNULL(C.Generate_Slip_Status, N'')) = N'YES'
                            THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END AS SlipGenerated,
                       ROW_NUMBER() OVER
                       (
                           PARTITION BY H.PK_QuoteId
                           ORDER BY C.PK_QuotationId DESC
                       ) AS RowNumber
                FROM [{Schema}].[Burglary_Risk_Desc_Header_Master] H
                INNER JOIN [{Schema}].[Burglary_Risk_Desc_Calc_Master] C
                    ON C.FK_QuoteId = H.PK_QuoteId
                LEFT JOIN [{Schema}].[User_Login_master] U
                    ON U.PK_Loginid = H.fk_LoginId
                WHERE H.Burglary_Status = 1
                  AND C.Burglary_Status = 1
                  AND (@OfficeLocationId = 0 OR H.FK_LocationID = @OfficeLocationId)
                  {accountFilter}
            )
            """;

        var totalCount = 0;
        var quotations = new List<BurglaryQuotationListItem>();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using (var countCommand = new SqlCommand(
            $"{cte} SELECT COUNT(*) FROM RankedQuotations WHERE RowNumber = 1{filterSql};",
            connection))
        {
            AddListParameters(countCommand, actingUserId, officeLocationId, filterParameters);
            totalCount = Convert.ToInt32(await countCommand.ExecuteScalarAsync(cancellationToken));
        }

        var pageCount = (int)Math.Max(1L, (totalCount + 19L) / 20);
        var page = Math.Min(query.Page, pageCount);
        await using (var command = new SqlCommand(
            $"""
            {cte}
            SELECT QuoteId, QuotationId, LocationId, QuoteNumber, InsuredName, CreatedOn,
                   CreatedByName, PremiumPayable, SlipGenerated
            FROM RankedQuotations
            WHERE RowNumber = 1{filterSql}
            ORDER BY CreatedOn DESC, QuoteId DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
            """,
            connection))
        {
            AddListParameters(command, actingUserId, officeLocationId, filterParameters);
            command.Parameters.Add("@Offset", SqlDbType.Int).Value = (page - 1) * 20;
            command.Parameters.Add("@PageSize", SqlDbType.Int).Value = 20;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                quotations.Add(new BurglaryQuotationListItem(
                    GetInt64(reader, "QuoteId"),
                    GetInt64(reader, "QuotationId"),
                    GetInt32(reader, "LocationId"),
                    GetString(reader, "QuoteNumber"),
                    GetString(reader, "InsuredName"),
                    GetNullableDateTimeOffset(reader, "CreatedOn"),
                    GetString(reader, "CreatedByName"),
                    GetDecimal(reader, "PremiumPayable"),
                    GetBoolean(reader, "SlipGenerated")));
            }
        }

        return new BurglaryQuotationListPage(page, 20, totalCount, quotations);
    }

    public async Task<bool> DeleteAsync(
        long quoteId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var accountTree = loginType == 1
            ? ""
            : """
              WITH AccountTree AS
              (
                  SELECT [PK_Loginid]
                  FROM [C358413_imguru].[User_Login_master]
                  WHERE [PK_Loginid] = @ActingUserId

                  UNION ALL

                  SELECT Child.[PK_Loginid]
                  FROM [C358413_imguru].[User_Login_master] AS Child
                  INNER JOIN AccountTree AS Parent
                      ON Parent.[PK_Loginid] = Child.[FK_underAccID]
              )
              """;
        var accountFilter = loginType == 1
            ? ""
            : "AND H.fk_LoginId IN (SELECT [PK_Loginid] FROM AccountTree)";
        await using (var headerCommand = new SqlCommand($"""
            DECLARE @DeletedQuote TABLE (QuoteId bigint);
            {accountTree}
            UPDATE H
            SET H.Burglary_Status = 0
            OUTPUT INSERTED.PK_QuoteId INTO @DeletedQuote
            FROM [{Schema}].[Burglary_Risk_Desc_Header_Master] H
            WHERE H.PK_QuoteId = @QuoteId
              AND H.Burglary_Status = 1
              AND H.FK_LocationID = @OfficeLocationId
              {accountFilter}
              AND EXISTS
              (
                  SELECT 1
                  FROM [{Schema}].[Burglary_Risk_Desc_Calc_Master] C
                  WHERE C.FK_QuoteId = H.PK_QuoteId
                    AND C.Burglary_Status = 1
              );
            SELECT TOP (1) QuoteId FROM @DeletedQuote;
            """, connection, transaction))
        {
            AddDeleteParameters(headerCommand, quoteId, actingUserId, officeLocationId);
            if (await headerCommand.ExecuteScalarAsync(cancellationToken) is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }
        }

        await using (var calculationCommand = new SqlCommand($"""
            UPDATE [{Schema}].[Burglary_Risk_Desc_Calc_Master]
            SET Burglary_Status = 0
            WHERE FK_QuoteId = @QuoteId AND Burglary_Status = 1;
            """, connection, transaction))
        {
            calculationCommand.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
            await calculationCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<BurglaryQuotationSaveResponse> SaveAsync(
        BurglaryQuotationSaveRequest request,
        long? quoteId,
        long? quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        var totals = CalculateTotals(request);
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        try
        {
            var clauseIds = await ResolveClauseIdsAsync(connection, transaction, request.Clauses, cancellationToken);
            ValidateLegacyDelimiter(request.Hypothecations.Select(row => row.Text), "Hypothecations");
            var existing = quoteId.HasValue
                ? await GetExistingForUpdateAsync(
                    connection, transaction, quoteId.Value, quotationId!.Value,
                    actingUserId, loginType, officeLocationId, cancellationToken)
                : null;
            var quoteNumber = quoteId.HasValue
                ? await GetQuoteNumberAsync(connection, transaction, quoteId.Value, cancellationToken) ?? ""
                : "";
            if (string.IsNullOrWhiteSpace(quoteNumber) ||
                quoteNumber.StartsWith("BRG-", StringComparison.OrdinalIgnoreCase))
            {
                var primaryCompany = request.SelectedCompanies
                    .OrderBy(company => company.SortOrder)
                    .ThenBy(company => company.Id)
                    .First();
                quoteNumber = await GenerateUniqueQuoteNumberAsync(
                    connection,
                    transaction,
                    request.EntityName,
                    primaryCompany.CoCode,
                    cancellationToken);
            }

            var currentQuoteId = quoteId ?? await InsertHeaderAsync(
                connection, transaction, request, actingUserId, officeLocationId, cancellationToken);

            if (quoteId.HasValue)
            {
                await UpdateHeaderAsync(
                    connection, transaction, currentQuoteId, request, actingUserId, officeLocationId, cancellationToken);
            }
            else
                await UpdateModernHeaderFieldsAsync(
                    connection, transaction, currentQuoteId, request, officeLocationId, cancellationToken);
            await SaveQuoteNumberAsync(
                connection, transaction, currentQuoteId, quoteNumber, cancellationToken);

            var currentQuotationId = quotationId ?? await InsertCalculationAsync(
                connection, transaction, currentQuoteId, request, totals, officeLocationId, clauseIds,
                cancellationToken);

            if (quotationId.HasValue)
            {
                await UpdateCalculationAsync(
                    connection, transaction, currentQuoteId, currentQuotationId, request, totals,
                    officeLocationId, clauseIds, existing!, cancellationToken);
            }

            if (quotationId.HasValue)
                await DeleteLocationsAsync(
                    connection, transaction, currentQuotationId, cancellationToken);
            await ReplaceCompaniesAsync(
                connection, transaction, currentQuoteId, currentQuotationId, request, cancellationToken);
            await ReplaceLocationsAsync(
                connection, transaction, currentQuoteId, currentQuotationId, request, cancellationToken);
            await ReplaceConditionsAsync(
                connection, transaction, currentQuoteId, currentQuotationId, request.Conditions, cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new BurglaryQuotationSaveResponse(
                currentQuoteId,
                currentQuotationId,
                quoteNumber,
                totals.SumInsured,
                totals.BasePremium,
                totals.FloaterPremium,
                totals.GrossPremium,
                totals.TaxAmount,
                totals.PremiumPayable,
                quoteId.HasValue ? "Quotation updated successfully." : "Quotation saved successfully.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static (string Sql, List<(string Name, SqlDbType Type, object Value)> Parameters)
        BuildListFilter(BurglaryQuotationListQuery query)
    {
        var parameters = new List<(string Name, SqlDbType Type, object Value)>();
        var predicates = new List<string>();
        switch (query.SearchMode)
        {
            case "month":
                parameters.Add(("@MonthStart", SqlDbType.Date, new DateTime(query.Year!.Value, query.Month!.Value, 1)));
                predicates.Add("CreatedOn >= @MonthStart AND CreatedOn < DATEADD(month, 1, @MonthStart)");
                break;
            case "name":
                parameters.Add(("@InsuredName", SqlDbType.NVarChar, $"%{EscapeLikeValue(query.InsuredName!)}%"));
                predicates.Add("InsuredName LIKE @InsuredName");
                break;
            case "date":
                parameters.Add(("@GenerateDate", SqlDbType.Date, query.GenerateDate!.Value.ToDateTime(TimeOnly.MinValue)));
                predicates.Add("CONVERT(date, CreatedOn) = @GenerateDate");
                break;
            case "all":
                parameters.Add(("@MonthStart", SqlDbType.Date, new DateTime(query.Year!.Value, query.Month!.Value, 1)));
                parameters.Add(("@InsuredName", SqlDbType.NVarChar, $"%{EscapeLikeValue(query.InsuredName!)}%"));
                parameters.Add(("@GenerateDate", SqlDbType.Date, query.GenerateDate!.Value.ToDateTime(TimeOnly.MinValue)));
                predicates.Add("CreatedOn >= @MonthStart AND CreatedOn < DATEADD(month, 1, @MonthStart)");
                predicates.Add("InsuredName LIKE @InsuredName");
                predicates.Add("CONVERT(date, CreatedOn) = @GenerateDate");
                break;
        }

        return (predicates.Count == 0 ? "" : $" AND {string.Join(" AND ", predicates)}", parameters);
    }

    private static string EscapeLikeValue(string value)
        => value.Replace("[", "[[]", StringComparison.Ordinal)
            .Replace("%", "[%]", StringComparison.Ordinal)
            .Replace("_", "[_]", StringComparison.Ordinal);

    private static void AddListParameters(
        SqlCommand command,
        long actingUserId,
        int officeLocationId,
        IEnumerable<(string Name, SqlDbType Type, object Value)> filterParameters)
    {
        command.Parameters.Add("@ActingUserId", SqlDbType.BigInt).Value = actingUserId;
        command.Parameters.Add("@OfficeLocationId", SqlDbType.Int).Value = officeLocationId;
        foreach (var (name, type, value) in filterParameters)
        {
            var parameter = command.Parameters.Add(name, type);
            if (type == SqlDbType.NVarChar)
                parameter.Size = 602;
            parameter.Value = value;
        }
    }

    private static void AddDeleteParameters(
        SqlCommand command,
        long quoteId,
        long actingUserId,
        int officeLocationId)
    {
        command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
        command.Parameters.Add("@ActingUserId", SqlDbType.BigInt).Value = actingUserId;
        command.Parameters.Add("@OfficeLocationId", SqlDbType.Int).Value = officeLocationId;
    }

    public async Task<BurglaryQuotationResponse?> GetAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        if (!await IsAccessibleAsync(
                connection, null, quoteId, quotationId, actingUserId, loginType,
                officeLocationId, cancellationToken))
            return null;

        BurglaryHeader? header;
        await using (var command = CreateProcedure(
            connection, null, $"{Schema}.SP_Get_Burglary_Risk_Desc_Header_Master_ByQuoteID"))
        {
            command.Parameters.Add("@PK_QuoteId", SqlDbType.BigInt).Value = quoteId;
            command.Parameters.Add("@Status", SqlDbType.Bit).Value = true;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
                return null;
            header = ReadHeader(reader);
        }

        BurglaryCalculation calculation;
        string clauseIds;
        string clauseValues;
        string hypothecations;
        string? fileName;
        await using (var command = CreateProcedure(
            connection, null, $"{Schema}.SP_Get_Burglary_Risk_Desc_Calc_Master_ByQuoteID_ByQuotationID"))
        {
            command.Parameters.Add("@PK_QuotationId", SqlDbType.BigInt).Value = quotationId;
            command.Parameters.Add("@FK_QuoteId", SqlDbType.BigInt).Value = quoteId;
            command.Parameters.Add("@Status", SqlDbType.Bit).Value = true;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
                return null;

            calculation = ReadCalculation(reader);
            clauseIds = GetString(reader, "Burglary_Clauses");
            clauseValues = GetString(reader, "Burglary_ClauseValue");
            hypothecations = GetString(reader, "Burglary_Hypothication");
            fileName = GetNullableString(reader, "Burglary_LocationFileName");
        }

        var companies = await GetCompaniesAsync(connection, quoteId, quotationId, cancellationToken);
        var locations = await GetLocationsAsync(connection, quotationId, cancellationToken);
        var clauses = await GetClausesAsync(connection, clauseIds, clauseValues, cancellationToken);
        var conditions = await GetConditionsAsync(connection, quoteId, quotationId, cancellationToken);
        var quoteNumber = await GetQuoteNumberAsync(connection, null, quoteId, cancellationToken)
            ?? $"BRG-{quoteId}";

        return new BurglaryQuotationResponse(
            quoteId,
            quotationId,
            quoteNumber,
            header.ListedEntityId,
            header.EntityName,
            companies,
            companies.Count > 0
                ? string.Join(", ", companies.Select(company => company.EntityName))
                : header.InsuredName,
            header.Email,
            header.Mobile,
            header.OtherDetail,
            calculation.InsuranceCompanyId,
            calculation.InsuranceCompanyName,
            calculation.PolicyNumber,
            calculation.InceptionDate,
            calculation.ExpiryDate,
            calculation.ShortPeriodInsurance,
            calculation.Occupancy,
            calculation.PremiumRate,
            calculation.FloaterEnabled,
            calculation.SumInsured,
            calculation.BasePremium,
            calculation.FloaterPremium,
            calculation.GrossPremium,
            calculation.TaxAmount,
            calculation.PremiumPayable,
            calculation.NormalExcessEnabled,
            calculation.NormalExcess,
            calculation.TheftExcessEnabled,
            calculation.TheftExcess,
            locations,
            clauses,
            conditions,
            SplitLegacyText(hypothecations),
            calculation.Notes,
            string.IsNullOrEmpty(fileName) ? null : fileName);
    }

    public async Task<bool> MarkSlipGeneratedAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        try
        {
            if (!await IsAccessibleAsync(
                    connection, transaction, quoteId, quotationId, actingUserId, loginType,
                    officeLocationId, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            await using var command = new SqlCommand($"""
                UPDATE [{Schema}].[Burglary_Risk_Desc_Calc_Master]
                SET [Generate_Slip_Status] = N'Yes'
                WHERE [PK_QuotationId] = @QuotationId
                  AND [FK_QuoteId] = @QuoteId
                  AND [Burglary_Status] = 1;
                """, connection, transaction);
            AddQuoteKeys(command, quoteId, quotationId);
            var updated = await command.ExecuteNonQueryAsync(cancellationToken) == 1;
            await transaction.CommitAsync(cancellationToken);
            return updated;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<BurglaryStoredFile?> GetLocationFileAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        if (!await IsAccessibleAsync(
                connection, null, quoteId, quotationId, actingUserId, loginType,
                officeLocationId, cancellationToken))
            return null;

        await using var command = new SqlCommand($"""
            SELECT C.Burglary_LocationFileName AS FileName,
                   C.Burglary_LocationStorageName AS StorageName,
                   C.Burglary_LocationFileLength AS [Length]
            FROM [{Schema}].[Burglary_Risk_Desc_Calc_Master] C
            WHERE C.PK_QuotationId = @QuotationId AND C.FK_QuoteId = @QuoteId
              AND C.Burglary_Status = 1 AND NULLIF(C.Burglary_LocationStorageName, N'') IS NOT NULL;
            """, connection);
        AddQuoteKeys(command, quoteId, quotationId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadStoredFile(reader) : null;
    }

    public async Task<string?> SaveLocationFileMetadataAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        string fileName,
        string storageName,
        string contentType,
        long length,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        if (!await IsAccessibleAsync(
                connection, transaction, quoteId, quotationId, actingUserId, loginType,
                officeLocationId, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new KeyNotFoundException("The Burglary quotation was not found or is outside your access.");
        }

        await using var command = new SqlCommand($"""
            UPDATE [{Schema}].[Burglary_Risk_Desc_Calc_Master]
            SET Burglary_LocationFileName = @FileName,
                Burglary_LocationStorageName = @StorageName,
                Burglary_LocationFileLength = @Length,
                Burglary_LocationFile = @StorageName
            OUTPUT deleted.Burglary_LocationStorageName
            WHERE PK_QuotationId = @QuotationId AND FK_QuoteId = @QuoteId;
            """, connection, transaction);
        AddQuoteKeys(command, quoteId, quotationId);
        command.Parameters.Add("@FileName", SqlDbType.NVarChar, 255).Value = fileName;
        command.Parameters.Add("@StorageName", SqlDbType.NVarChar, 200).Value = storageName;
        command.Parameters.Add("@Length", SqlDbType.BigInt).Value = length;
        var previousStorageName = await command.ExecuteScalarAsync(cancellationToken) as string;
        await transaction.CommitAsync(cancellationToken);
        return previousStorageName;
    }

    public async Task<BurglaryStoredFile?> DeleteLocationFileMetadataAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        if (!await IsAccessibleAsync(
                connection, transaction, quoteId, quotationId, actingUserId, loginType,
                officeLocationId, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        await using var command = new SqlCommand($"""
            UPDATE [{Schema}].[Burglary_Risk_Desc_Calc_Master]
            SET Burglary_LocationFileName = NULL,
                Burglary_LocationStorageName = NULL,
                Burglary_LocationFileLength = NULL,
                Burglary_LocationFile = NULL
            OUTPUT deleted.Burglary_LocationFileName AS FileName,
                   deleted.Burglary_LocationStorageName AS StorageName,
                   deleted.Burglary_LocationFileLength AS [Length]
            WHERE PK_QuotationId = @QuotationId AND FK_QuoteId = @QuoteId
              AND NULLIF(Burglary_LocationStorageName, N'') IS NOT NULL;
            """, connection, transaction);
        AddQuoteKeys(command, quoteId, quotationId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        BurglaryStoredFile? file = null;
        if (await reader.ReadAsync(cancellationToken))
            file = ReadStoredFile(reader);
        await reader.DisposeAsync();
        await transaction.CommitAsync(cancellationToken);
        return file;
    }

    private async Task<long> InsertHeaderAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        BurglaryQuotationSaveRequest request,
        long actingUserId,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        await using var command = CreateProcedure(
            connection, transaction, $"{Schema}.SP_Insert_Burglary_Risk_Desc_Header_Master");
        AddHeaderParameters(command, request, actingUserId, officeLocationId, DateTime.UtcNow);
        var returnValue = command.Parameters.Add("@RETURN_VALUE", SqlDbType.Int);
        returnValue.Direction = ParameterDirection.ReturnValue;
        await command.ExecuteNonQueryAsync(cancellationToken);
        return Convert.ToInt64(returnValue.Value);
    }

    private static async Task<string?> GetQuoteNumberAsync(
        SqlConnection connection,
        SqlTransaction? transaction,
        long quoteId,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand($"""
            SELECT [Burglary_QuoteNumber]
            FROM [{Schema}].[Burglary_Risk_Desc_Header_Master]
                {(transaction is null ? "" : "WITH (UPDLOCK, HOLDLOCK)")}
            WHERE [PK_QuoteId] = @QuoteId;
            """, connection, transaction);
        command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is null or DBNull ? null : Convert.ToString(result);
    }

    private static async Task SaveQuoteNumberAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quoteId,
        string quoteNumber,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand($"""
            UPDATE [{Schema}].[Burglary_Risk_Desc_Header_Master]
            SET [Burglary_QuoteNumber] = @QuoteNumber
            WHERE [PK_QuoteId] = @QuoteId;
            """, connection, transaction);
        command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
        command.Parameters.Add("@QuoteNumber", SqlDbType.NVarChar, 100).Value = quoteNumber;
        if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
            throw new InvalidOperationException("The Burglary quotation number could not be saved.");
    }

    private static async Task<string> GenerateUniqueQuoteNumberAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string entityName,
        string companyCode,
        CancellationToken cancellationToken)
    {
        var entitySegment = NormalizeQuoteSegment(entityName);
        var companySegment = NormalizeQuoteSegment(companyCode);
        if (entitySegment.Length == 0 || companySegment.Length == 0)
            throw new ArgumentException("The selected entity and company code must contain letters or numbers.");

        for (var attempt = 0; attempt < 10; attempt++)
        {
            var suffix = Random.Shared.Next(0, 1_000_000).ToString("D6");
            var number =
                $"{DateTime.UtcNow:yy}{entitySegment[..Math.Min(entitySegment.Length, 10)]}" +
                $"{companySegment[..Math.Min(companySegment.Length, 10)]}BRG{suffix}";
            await using var command = new SqlCommand($"""
                SELECT TOP (1) 1
                FROM [{Schema}].[Burglary_Risk_Desc_Header_Master] WITH (UPDLOCK, HOLDLOCK)
                WHERE [Burglary_QuoteNumber] = @QuoteNumber;
                """, connection, transaction);
            command.Parameters.Add("@QuoteNumber", SqlDbType.NVarChar, 100).Value = number;
            if (await command.ExecuteScalarAsync(cancellationToken) is null)
                return number;
        }

        throw new InvalidOperationException("Unable to allocate a unique Burglary quotation number.");
    }

    private static string NormalizeQuoteSegment(string value) =>
        new string(value.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    private async Task UpdateHeaderAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quoteId,
        BurglaryQuotationSaveRequest request,
        long actingUserId,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        await using var command = CreateProcedure(
            connection, transaction, $"{Schema}.SP_Update_Burglary_Risk_Desc_Header_Master");
        command.Parameters.Add("@PK_QuoteId", SqlDbType.BigInt).Value = quoteId;
        AddHeaderParameters(
            command, request, actingUserId, officeLocationId, DateTime.UtcNow,
            includeLocation: false, includeCreatedDate: false);
        await command.ExecuteNonQueryAsync(cancellationToken);
        await UpdateModernHeaderFieldsAsync(
            connection, transaction, quoteId, request, officeLocationId, cancellationToken);
    }

    private static void AddHeaderParameters(
        SqlCommand command,
        BurglaryQuotationSaveRequest request,
        long actingUserId,
        int officeLocationId,
        DateTime modifiedAt,
        bool includeLocation = true,
        bool includeCreatedDate = true)
    {
        if (includeCreatedDate)
            command.Parameters.Add("@Burglary_Cdate", SqlDbType.DateTime).Value = modifiedAt;
        command.Parameters.Add("@Burglary_InsuredName", SqlDbType.NVarChar, 200).Value =
            request.InsuredName.Length <= 200 ? request.InsuredName : request.InsuredName[..200];
        command.Parameters.Add("@Burglary_Dob", SqlDbType.DateTime).Value = new DateTime(1900, 1, 1);
        command.Parameters.Add("@Burglary_Address", SqlDbType.NVarChar, -1).Value = string.Join(
            Environment.NewLine, request.Locations.Select(location => location.Address).Distinct());
        command.Parameters.Add("@Burglary_IntermediatryName", SqlDbType.NVarChar, -1).Value = "";
        command.Parameters.Add("@Burglary_locationAddress", SqlDbType.NVarChar, -1).Value =
            string.Join(" | ", request.Locations.Select(location => location.PremisesName));
        command.Parameters.Add("@Burglary_InsurerBusiness", SqlDbType.NVarChar, 400).Value = request.EntityName;
        command.Parameters.Add("@Burglary_ModifiedDate", SqlDbType.DateTime).Value = modifiedAt;
        command.Parameters.Add("@fk_LoginId", SqlDbType.BigInt).Value = actingUserId;
        command.Parameters.Add("@Burglary_Status", SqlDbType.Bit).Value = true;
        command.Parameters.Add("@Burglary_clientType", SqlDbType.NVarChar, 50).Value = "Company";
        command.Parameters.Add("@Burglary_Mobile", SqlDbType.NVarChar, 50).Value = request.Mobile;
        command.Parameters.Add("@Burglary_EmailID", SqlDbType.NVarChar, 100).Value = request.Email;
        command.Parameters.Add("@FK_ClientID", SqlDbType.BigInt).Value = 0L;
        command.Parameters.Add("@FK_GroupID", SqlDbType.BigInt).Value = 0L;
        command.Parameters.Add("@FK_PlantID", SqlDbType.BigInt).Value = 0L;
        command.Parameters.Add("@ProductID", SqlDbType.Int).Value = BurglaryProductId;
        command.Parameters.Add("@OtherDetail", SqlDbType.NVarChar, -1).Value = request.OtherDetail;
        if (includeLocation)
            command.Parameters.Add("@FK_LocationID", SqlDbType.Int).Value = officeLocationId;
    }

    private static async Task UpdateModernHeaderFieldsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quoteId,
        BurglaryQuotationSaveRequest request,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand($"""
            UPDATE [{Schema}].[Burglary_Risk_Desc_Header_Master]
            SET Burglary_ListedEntityId = @ListedEntityId,
                Burglary_ListedEntityName = @EntityName,
                FK_LocationID = @OfficeLocationId,
                OtherDetail = @OtherDetail
            WHERE PK_QuoteId = @QuoteId;
            """, connection, transaction);
        command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
        command.Parameters.Add("@ListedEntityId", SqlDbType.Int).Value = request.ListedEntityId;
        command.Parameters.Add("@EntityName", SqlDbType.NVarChar, 200).Value = request.EntityName;
        command.Parameters.Add("@OfficeLocationId", SqlDbType.Int).Value = officeLocationId;
        command.Parameters.Add("@OtherDetail", SqlDbType.NVarChar, -1).Value = request.OtherDetail;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<long> InsertCalculationAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quoteId,
        BurglaryQuotationSaveRequest request,
        CalculationTotals totals,
        int officeLocationId,
        string clauseIds,
        CancellationToken cancellationToken)
    {
        await using var command = CreateProcedure(
            connection, transaction, $"{Schema}.SP_Insert_Burglary_Risk_Desc_Calc_Master");
        AddCalculationParameters(
            command, quoteId, request, totals, officeLocationId,
            DateTime.UtcNow, null, includeInsertFields: true, clauseIds);
        var returnValue = command.Parameters.Add("@RETURN_VALUE", SqlDbType.Int);
        returnValue.Direction = ParameterDirection.ReturnValue;
        await command.ExecuteNonQueryAsync(cancellationToken);
        var quotationId = Convert.ToInt64(returnValue.Value);
        await UpdateModernCalculationFieldsAsync(
            connection, transaction, quotationId, request, cancellationToken);
        return quotationId;
    }

    private async Task UpdateCalculationAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quoteId,
        long quotationId,
        BurglaryQuotationSaveRequest request,
        CalculationTotals totals,
        int officeLocationId,
        string clauseIds,
        ExistingCalculation existing,
        CancellationToken cancellationToken)
    {
        await using var command = CreateProcedure(
            connection, transaction, $"{Schema}.SP_Update_Burglary_Risk_Desc_Calc_Master");
        command.Parameters.Add("@PK_QuotationId", SqlDbType.BigInt).Value = quotationId;
        AddCalculationParameters(
            command, quoteId, request, totals, officeLocationId,
            null,
            existing.SlipStatus,
            includeInsertFields: false,
            clauseIds,
            existing.StorageName ?? existing.LegacyFilePath,
            existing.PreviousPolicy);
        await command.ExecuteNonQueryAsync(cancellationToken);
        await UpdateModernCalculationFieldsAsync(
            connection, transaction, quotationId, request, cancellationToken);
    }

    private static void AddCalculationParameters(
        SqlCommand command,
        long quoteId,
        BurglaryQuotationSaveRequest request,
        CalculationTotals totals,
        int officeLocationId,
        DateTime? createdAt,
        string? slipStatus,
        bool includeInsertFields,
        string clauseIds,
        string? existingStorageName = null,
        string previousPolicy = "")
    {
        if (includeInsertFields)
            command.Parameters.Add("@Burglary_CDate", SqlDbType.DateTime).Value = createdAt!.Value;
        command.Parameters.Add("@FK_QuoteId", SqlDbType.BigInt).Value = quoteId;
        command.Parameters.Add("@FK_InsuranceCompID", SqlDbType.BigInt).Value = request.InsuranceCompanyId;
        command.Parameters.Add("@Burglary_InceptionDate", SqlDbType.DateTime).Value = request.InceptionDate.Date;
        command.Parameters.Add("@Burglary_ExpDate", SqlDbType.DateTime).Value = request.ExpiryDate.Date;
        command.Parameters.Add("@Burglary_Occpation", SqlDbType.NVarChar, -1).Value = request.Occupancy;
        command.Parameters.Add("@Burglary_Location", SqlDbType.NVarChar, -1).Value =
            string.Join(" | ", request.Locations.Select(location => $"{location.PremisesName}: {location.Address}"));
        AddDecimal(command, "@Burglary_SumInsured", totals.SumInsured);
        AddDecimal(command, "@Burglary_Rate", request.PremiumRate);
        AddDecimal(command, "@Burglary_TotalPremium", totals.BasePremium);
        AddDecimal(command, "@Burglary_STax", 18m);
        AddDecimal(command, "@Burglary_STax_Premium", totals.TaxAmount);
        AddDecimal(command, "@Burglary_Premium_Pay", totals.PremiumPayable);
        command.Parameters.Add("@Burglary_Status", SqlDbType.Bit).Value = true;
        AddDecimal(command, "@Burglary_Floter_Rate", request.FloaterEnabled ? 10m : 0m);
        AddDecimal(command, "@Burglary_Floter_Premium", totals.FloaterPremium);
        AddDecimal(command, "@Burglary_Gross_Premium", totals.GrossPremium);
        command.Parameters.Add("@Burglary_LocationFile", SqlDbType.NVarChar, 200).Value =
            existingStorageName ?? "";
        command.Parameters.Add("@Burglary_SI_Title", SqlDbType.NVarChar, 500).Value =
            totals.SumInsured.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        if (includeInsertFields)
        {
            command.Parameters.Add("@Renew_Status", SqlDbType.Bit).Value = false;
            command.Parameters.Add("@Renew_Date", SqlDbType.DateTime).Value = new DateTime(1900, 1, 1);
            command.Parameters.Add("@FK_LocationID", SqlDbType.Int).Value = officeLocationId;
        }
        else
        {
            command.Parameters.Add("@Generate_Slip_Status", SqlDbType.NVarChar, 10).Value = slipStatus ?? "";
        }

        command.Parameters.Add("@Burglary_Clauses", SqlDbType.NVarChar, -1).Value = clauseIds;
        command.Parameters.Add("@Burglary_PreviosPolicy", SqlDbType.NVarChar, -1).Value = previousPolicy;
        command.Parameters.Add("@Burglary_ShortPeriodInsur", SqlDbType.BigInt).Value =
            request.ShortPeriodInsurance ?? 0;
        command.Parameters.Add("@Burglary_LocationInsured", SqlDbType.NVarChar, -1).Value =
            string.Join("|", request.Locations.Select(location => location.PremisesName)) + "|";
        command.Parameters.Add("@Burglary_OccupancyID", SqlDbType.BigInt).Value = 0L;
        command.Parameters.Add("@Burglary_OccupancyDetails", SqlDbType.NVarChar, -1).Value = request.Occupancy;
        AddDecimal(command, "@Burglary_OccupancyRate", 0m);

        var components = request.Locations.SelectMany(location => location.Components)
            .Where(component => component.Enabled)
            .ToArray();
        var pm = components.Where(component => component.Key == "pm").ToArray();
        var stock = components.Where(component => component.Key == "stock").ToArray();
        var contents = components.Where(component => component.Key == "contents").ToArray();
        var other = components.Where(component => component.Key == "other").ToArray();
        command.Parameters.Add("@Burglary_Other_One", SqlDbType.NVarChar, -1).Value =
            other.FirstOrDefault()?.Name ?? "";
        command.Parameters.Add("@Burglary_Other_Two", SqlDbType.NVarChar, -1).Value = "";
        AddDecimal(command, "@Burglary_PMAmount", pm.Sum(component => component.Amount));
        AddDecimal(command, "@Burglary_StockAmount", stock.Sum(component => component.Amount));
        AddDecimal(command, "@Burglary_ContentsAmount", contents.Sum(component => component.Amount));
        AddDecimal(command, "@Burglary_OtherOneAmount", other.Sum(component => component.Amount));
        AddDecimal(command, "@Burglary_OtherTwoAmount", 0m);
        command.Parameters.Add("@Burglary_Excess_Deductible", SqlDbType.NVarChar, -1).Value =
            string.Join(",", new[]
            {
                request.NormalExcessEnabled ? "Normal Excess" : "",
                request.TheftExcessEnabled ? "Theft Excess" : ""
            }.Where(value => value.Length > 0));
        command.Parameters.Add("@Burglary_ExcessDeductible_Details", SqlDbType.NVarChar, -1).Value =
            string.Join(",", new[]
            {
                request.NormalExcessEnabled ? request.NormalExcess : "",
                request.TheftExcessEnabled ? request.TheftExcess : ""
            }.Where(value => value.Length > 0));
        command.Parameters.Add("@Burglary_PlantAndMachinery_Desc", SqlDbType.NVarChar, -1).Value =
            string.Join("|", pm.Select(component => component.Description));
        command.Parameters.Add("@Burglary_Stock_Desc", SqlDbType.NVarChar, -1).Value =
            string.Join("|", stock.Select(component => component.Description));
        command.Parameters.Add("@Burglary_Content_Desc", SqlDbType.NVarChar, -1).Value =
            string.Join("|", contents.Select(component => component.Description));
        command.Parameters.Add("@Burglary_OtherContentOne_Desc", SqlDbType.NVarChar, -1).Value =
            string.Join("|", other.Select(component => component.Description));
        command.Parameters.Add("@Burglary_OtherContentTwo_Desc", SqlDbType.NVarChar, -1).Value = "";
        command.Parameters.Add("@Burglary_ClauseValue", SqlDbType.NVarChar, -1).Value =
            BuildClauseValues(request.Clauses);
        command.Parameters.Add("@Burglary_Hypothication", SqlDbType.NVarChar, -1).Value =
            string.Join("|", request.Hypothecations.Select(row => row.Text)) +
            (request.Hypothecations.Count > 0 ? "|" : "");
    }

    private static async Task UpdateModernCalculationFieldsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quotationId,
        BurglaryQuotationSaveRequest request,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand($"""
            UPDATE [{Schema}].[Burglary_Risk_Desc_Calc_Master]
            SET Burglary_PolicyNumber = @PolicyNumber,
                Burglary_InsuranceCompanyName = @InsuranceCompanyName,
                Burglary_Notes = @Notes,
                Burglary_NormalExcessEnabled = @NormalExcessEnabled,
                Burglary_NormalExcess = @NormalExcess,
                Burglary_TheftExcessEnabled = @TheftExcessEnabled,
                Burglary_TheftExcess = @TheftExcess
            WHERE PK_QuotationId = @QuotationId;
            """, connection, transaction);
        command.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
        command.Parameters.Add("@PolicyNumber", SqlDbType.NVarChar, 200).Value = request.PolicyNumber;
        command.Parameters.Add("@InsuranceCompanyName", SqlDbType.NVarChar, 200).Value = request.InsuranceCompanyName;
        command.Parameters.Add("@Notes", SqlDbType.NVarChar, 4000).Value = request.Notes;
        command.Parameters.Add("@NormalExcessEnabled", SqlDbType.Bit).Value = request.NormalExcessEnabled;
        command.Parameters.Add("@NormalExcess", SqlDbType.NVarChar, 2000).Value = request.NormalExcess;
        command.Parameters.Add("@TheftExcessEnabled", SqlDbType.Bit).Value = request.TheftExcessEnabled;
        command.Parameters.Add("@TheftExcess", SqlDbType.NVarChar, 2000).Value = request.TheftExcess;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task ReplaceCompaniesAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quoteId,
        long quotationId,
        BurglaryQuotationSaveRequest request,
        CancellationToken cancellationToken)
    {
        await using (var delete = new SqlCommand(
            $"DELETE FROM [{Schema}].[Burglary_LegacyQuoteCompany] WHERE Burglary_QuoteId = @QuoteId AND Burglary_QuotationId = @QuotationId;",
            connection, transaction))
        {
            AddQuoteKeys(delete, quoteId, quotationId);
            await delete.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var company in request.SelectedCompanies)
        {
            await using var insert = new SqlCommand($"""
                INSERT INTO [{Schema}].[Burglary_LegacyQuoteCompany]
                    (Burglary_QuoteId, Burglary_QuotationId, Burglary_CompanyId,
                     Burglary_EntityName, Burglary_CoCode, Burglary_SortOrder)
                VALUES (@QuoteId, @QuotationId, @CompanyId, @EntityName, @CoCode, @SortOrder);
                """, connection, transaction);
            AddQuoteKeys(insert, quoteId, quotationId);
            insert.Parameters.Add("@CompanyId", SqlDbType.BigInt).Value = company.Id;
            insert.Parameters.Add("@EntityName", SqlDbType.NVarChar, 200).Value = company.EntityName;
            insert.Parameters.Add("@CoCode", SqlDbType.NVarChar, 100).Value = company.CoCode;
            insert.Parameters.Add("@SortOrder", SqlDbType.Int).Value = company.SortOrder;
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private async Task ReplaceLocationsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quoteId,
        long quotationId,
        BurglaryQuotationSaveRequest request,
        CancellationToken cancellationToken)
    {
        foreach (var location in request.Locations)
        {
            long locationId;
            await using (var insertLocation = new SqlCommand($"""
                INSERT INTO [{Schema}].[Burglary_LegacyLocation]
                    (Burglary_QuoteId, Burglary_QuotationId, Burglary_LocationNumber,
                     Burglary_CompanyId, Burglary_CompanyName, Burglary_PremisesName, Burglary_Address)
                OUTPUT INSERTED.Burglary_LocationId
                VALUES (@QuoteId, @QuotationId, @LocationNumber, @CompanyId, @CompanyName, @PremisesName, @Address);
                """, connection, transaction))
            {
                insertLocation.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
                insertLocation.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
                insertLocation.Parameters.Add("@LocationNumber", SqlDbType.Int).Value = location.LocationNumber;
                insertLocation.Parameters.Add("@CompanyId", SqlDbType.BigInt).Value = location.CompanyId;
                insertLocation.Parameters.Add("@CompanyName", SqlDbType.NVarChar, 200).Value = location.CompanyName;
                insertLocation.Parameters.Add("@PremisesName", SqlDbType.NVarChar, 200).Value = location.PremisesName;
                insertLocation.Parameters.Add("@Address", SqlDbType.NVarChar, 2000).Value = location.Address;
                locationId = Convert.ToInt64(await insertLocation.ExecuteScalarAsync(cancellationToken));
            }

            foreach (var component in location.Components)
            {
                await using var insertComponent = new SqlCommand($"""
                    INSERT INTO [{Schema}].[Burglary_LegacyLocationComponent]
                        (Burglary_LocationId, Burglary_ComponentKey, Burglary_ComponentName,
                         Burglary_Description, Burglary_Enabled, Burglary_Amount)
                    VALUES (@LocationId, @ComponentKey, @ComponentName, @Description, @Enabled, @Amount);
                    """, connection, transaction);
                insertComponent.Parameters.Add("@LocationId", SqlDbType.BigInt).Value = locationId;
                insertComponent.Parameters.Add("@ComponentKey", SqlDbType.NVarChar, 20).Value = component.Key;
                insertComponent.Parameters.Add("@ComponentName", SqlDbType.NVarChar, 100).Value = component.Name;
                insertComponent.Parameters.Add("@Description", SqlDbType.NVarChar, 2000).Value = component.Description;
                insertComponent.Parameters.Add("@Enabled", SqlDbType.Bit).Value = component.Enabled;
                AddDecimal(insertComponent, "@Amount", component.Amount);
                await insertComponent.ExecuteNonQueryAsync(cancellationToken);
            }
        }
    }

    private static async Task DeleteLocationsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quotationId,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand($"""
            DELETE C
            FROM [{Schema}].[Burglary_LegacyLocationComponent] C
            INNER JOIN [{Schema}].[Burglary_LegacyLocation] L
                ON L.Burglary_LocationId = C.Burglary_LocationId
            WHERE L.Burglary_QuotationId = @QuotationId;
            DELETE FROM [{Schema}].[Burglary_LegacyLocation]
            WHERE Burglary_QuotationId = @QuotationId;
            """, connection, transaction);
        command.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task ReplaceConditionsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quoteId,
        long quotationId,
        IReadOnlyList<BurglaryTextSectionRequest> conditions,
        CancellationToken cancellationToken)
    {
        await using (var delete = new SqlCommand("""
            DELETE FROM dbo.EAR_Special_Conditions_Data
            WHERE Above_QuoteID = @QuoteId AND Above_QuotationID = @QuotationId
              AND ModuleName = 'Burglary';
            """, connection, transaction))
        {
            AddQuoteKeys(delete, quoteId, quotationId);
            await delete.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var condition in conditions)
        {
            await using var insert = new SqlCommand("""
                INSERT INTO dbo.EAR_Special_Conditions_Data
                    (Above_QuoteID, Above_QuotationID, Above_SC_ID, Special_Conditions, SC_Value, ModuleName)
                VALUES (@QuoteId, @QuotationId, 0, @Condition, N'', 'Burglary');
                """, connection, transaction);
            AddQuoteKeys(insert, quoteId, quotationId);
            insert.Parameters.Add("@Condition", SqlDbType.NVarChar, -1).Value = condition.Text;
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private async Task<ExistingCalculation> GetExistingForUpdateAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        if (!await IsAccessibleAsync(
                connection, transaction, quoteId, quotationId, actingUserId, loginType,
                officeLocationId, cancellationToken))
            throw new KeyNotFoundException("The Burglary quotation was not found or is outside your access.");

        await using var command = new SqlCommand($"""
            SELECT C.Generate_Slip_Status, C.Burglary_LocationStorageName,
                   C.Burglary_LocationFile, C.Burglary_PreviosPolicy
            FROM [{Schema}].[Burglary_Risk_Desc_Calc_Master] C WITH (UPDLOCK, HOLDLOCK)
            WHERE C.PK_QuotationId = @QuotationId AND C.FK_QuoteId = @QuoteId;
            """, connection, transaction);
        AddQuoteKeys(command, quoteId, quotationId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            throw new KeyNotFoundException("The Burglary quotation was not found or is outside your access.");
        return new ExistingCalculation(
            GetString(reader, "Generate_Slip_Status"),
            GetNullableString(reader, "Burglary_LocationStorageName"),
            GetString(reader, "Burglary_LocationFile"),
            GetString(reader, "Burglary_PreviosPolicy"));
    }

    private static async Task<bool> IsAccessibleAsync(
        SqlConnection connection,
        SqlTransaction? transaction,
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken)
    {
        var accountTree = loginType == 1
            ? ""
            : """
              WITH AccountTree AS
              (
                  SELECT [PK_Loginid]
                  FROM [C358413_imguru].[User_Login_master]
                  WHERE [PK_Loginid] = @ActingUserId

                  UNION ALL

                  SELECT Child.[PK_Loginid]
                  FROM [C358413_imguru].[User_Login_master] AS Child
                  INNER JOIN AccountTree AS Parent
                      ON Parent.[PK_Loginid] = Child.[FK_underAccID]
              )
              """;
        var accountFilter = loginType == 1
            ? ""
            : "AND H.fk_LoginId IN (SELECT [PK_Loginid] FROM AccountTree)";
        await using var command = new SqlCommand($"""
            {accountTree}
            SELECT CASE WHEN EXISTS
            (
                SELECT 1
                FROM [{Schema}].[Burglary_Risk_Desc_Header_Master] H
                INNER JOIN [{Schema}].[Burglary_Risk_Desc_Calc_Master] C
                    ON C.FK_QuoteId = H.PK_QuoteId
                WHERE H.PK_QuoteId = @QuoteId
                  AND C.PK_QuotationId = @QuotationId
                  AND H.Burglary_Status = 1 AND C.Burglary_Status = 1
                  AND H.FK_LocationID = @OfficeLocationId
                  {accountFilter}
            ) THEN 1 ELSE 0 END;
            """, connection, transaction);
        AddQuoteKeys(command, quoteId, quotationId);
        command.Parameters.Add("@ActingUserId", SqlDbType.BigInt).Value = actingUserId;
        command.Parameters.Add("@LoginType", SqlDbType.Int).Value = loginType;
        command.Parameters.Add("@OfficeLocationId", SqlDbType.Int).Value = officeLocationId;
        return Convert.ToBoolean(await command.ExecuteScalarAsync(cancellationToken));
    }

    private static async Task<IReadOnlyList<BurglarySelectedCompanyResponse>> GetCompaniesAsync(
        SqlConnection connection,
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        var companies = new List<BurglarySelectedCompanyResponse>();
        await using var command = new SqlCommand($"""
            SELECT Burglary_CompanyId AS CompanyId, Burglary_EntityName AS EntityName,
                   Burglary_CoCode AS CoCode
            FROM [{Schema}].[Burglary_LegacyQuoteCompany]
            WHERE Burglary_QuoteId = @QuoteId AND Burglary_QuotationId = @QuotationId
            ORDER BY Burglary_SortOrder, Burglary_CompanyId;
            """, connection);
        AddQuoteKeys(command, quoteId, quotationId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            companies.Add(new BurglarySelectedCompanyResponse(
                GetInt64(reader, "CompanyId"),
                GetString(reader, "EntityName"),
                GetString(reader, "CoCode")));
        return companies;
    }

    private static async Task<IReadOnlyList<BurglaryLocationResponse>> GetLocationsAsync(
        SqlConnection connection,
        long quotationId,
        CancellationToken cancellationToken)
    {
        var locations = new List<BurglaryLocationResponse>();
        await using var command = new SqlCommand($"""
            SELECT L.Burglary_LocationNumber AS LocationNumber,
                   L.Burglary_CompanyId AS CompanyId, L.Burglary_CompanyName AS CompanyName,
                   L.Burglary_PremisesName AS PremisesName, L.Burglary_Address AS Address,
                   C.Burglary_ComponentKey AS ComponentKey, C.Burglary_ComponentName AS ComponentName,
                   C.Burglary_Description AS [Description], C.Burglary_Enabled AS Enabled,
                   C.Burglary_Amount AS Amount
            FROM [{Schema}].[Burglary_LegacyLocation] L
            LEFT JOIN [{Schema}].[Burglary_LegacyLocationComponent] C
                ON C.Burglary_LocationId = L.Burglary_LocationId
            WHERE L.Burglary_QuotationId = @QuotationId
            ORDER BY L.Burglary_LocationNumber, C.Burglary_ComponentKey;
            """, connection);
        command.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var key = GetNullableString(reader, "ComponentKey");
            var components = new List<BurglaryComponentResponse>();
            if (key is not null)
            {
                components.Add(new BurglaryComponentResponse(
                    key,
                    GetString(reader, "ComponentName"),
                    GetString(reader, "Description"),
                    GetBoolean(reader, "Enabled"),
                    GetDecimal(reader, "Amount")));
            }

            var number = GetInt32(reader, "LocationNumber");
            var existing = locations.FindIndex(location => location.LocationNumber == number);
            if (existing < 0)
            {
                locations.Add(new BurglaryLocationResponse(
                    number,
                    GetInt64(reader, "CompanyId"),
                    GetString(reader, "CompanyName"),
                    GetString(reader, "PremisesName"),
                    GetString(reader, "Address"),
                    components.Sum(component => component.Enabled ? component.Amount : 0),
                    components));
            }
            else
            {
                var location = locations[existing];
                var allComponents = location.Components.Concat(components).ToArray();
                locations[existing] = location with
                {
                    Components = allComponents,
                    SumInsured = allComponents.Where(component => component.Enabled).Sum(component => component.Amount)
                };
            }
        }
        return locations;
    }

    private static async Task<IReadOnlyList<BurglaryClauseResponse>> GetClausesAsync(
        SqlConnection connection,
        string clauseIds,
        string clauseValues,
        CancellationToken cancellationToken)
    {
        var ids = clauseIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => int.TryParse(value, out var id) ? id : 0)
            .Where(id => id > 0)
            .ToArray();
        if (ids.Length == 0)
            return [];

        var namesById = new Dictionary<int, string>();
        await using (var command = new SqlCommand($"""
            SELECT Burglary_ClauseId, Burglary_ClauseName
            FROM [{Schema}].[Burglary_Clauses_master]
            WHERE Burglary_Status = 1;
            """, connection))
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                namesById[GetInt32(reader, "Burglary_ClauseId")] = GetString(reader, "Burglary_ClauseName");
        }

        var values = SplitLegacyText(clauseValues);
        var result = new List<BurglaryClauseResponse>();
        for (var index = 0; index < ids.Length; index++)
        {
            if (!namesById.TryGetValue(ids[index], out var name))
                continue;
            var code = ClauseNames.FirstOrDefault(pair => pair.Value == name).Key;
            result.Add(new BurglaryClauseResponse(
                string.IsNullOrEmpty(code) ? $"legacy-{ids[index]}" : code,
                name,
                index < values.Count ? values[index].Text : "",
                index));
        }
        return result;
    }

    private static async Task<IReadOnlyList<BurglaryTextSectionResponse>> GetConditionsAsync(
        SqlConnection connection,
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        var rows = new List<BurglaryTextSectionResponse>();
        await using var command = new SqlCommand("""
            SELECT Special_Conditions
            FROM dbo.EAR_Special_Conditions_Data
            WHERE Above_QuoteID = @QuoteId AND Above_QuotationID = @QuotationId
              AND ModuleName = 'Burglary'
            ORDER BY ID;
            """, connection);
        AddQuoteKeys(command, quoteId, quotationId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            rows.Add(new BurglaryTextSectionResponse(GetString(reader, "Special_Conditions"), rows.Count));
        return rows;
    }

    private static BurglaryHeader ReadHeader(IDataRecord reader)
        => new(
            GetInt32OrZero(reader, "Burglary_ListedEntityId"),
            GetNullableString(reader, "Burglary_ListedEntityName") ??
                GetString(reader, "Burglary_InsurerBusiness"),
            GetString(reader, "Burglary_InsuredName"),
            GetString(reader, "Burglary_EmailID"),
            GetString(reader, "Burglary_Mobile"),
            GetString(reader, "OtherDetail"));

    private static BurglaryCalculation ReadCalculation(IDataRecord reader)
    {
        var policyNumber = GetString(reader, "Burglary_PolicyNumber");
        return new BurglaryCalculation(
            GetInt64(reader, "FK_InsuranceCompID"),
            GetString(reader, "Burglary_OccupancyDetails"),
            GetDateTimeOffset(reader, "Burglary_InceptionDate"),
            GetDateTimeOffset(reader, "Burglary_ExpDate"),
            GetInt32OrNull(reader, "Burglary_ShortPeriodInsur"),
            GetDecimal(reader, "Burglary_Rate"),
            GetDecimal(reader, "Burglary_SumInsured"),
            GetDecimal(reader, "Burglary_TotalPremium"),
            GetDecimal(reader, "Burglary_Floter_Premium"),
            GetDecimal(reader, "Burglary_Gross_Premium"),
            GetDecimal(reader, "Burglary_STax_Premium"),
            GetDecimal(reader, "Burglary_Premium_Pay"),
            GetDecimal(reader, "Burglary_Floter_Rate") > 0,
            GetBoolean(reader, "Burglary_NormalExcessEnabled"),
            GetString(reader, "Burglary_NormalExcess"),
            GetBoolean(reader, "Burglary_TheftExcessEnabled"),
            GetString(reader, "Burglary_TheftExcess"),
            GetString(reader, "Burglary_Notes"),
            GetString(reader, "Burglary_InsuranceCompanyName"),
            policyNumber);
    }

    private static async Task<string> ResolveClauseIdsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        IReadOnlyList<BurglaryClauseRequest> clauses,
        CancellationToken cancellationToken)
    {
        ValidateLegacyDelimiter(clauses.Select(clause => clause.Value), "Clause values");
        var idsByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        await using (var command = new SqlCommand($"""
            SELECT Burglary_ClauseId, Burglary_ClauseName
            FROM [{Schema}].[Burglary_Clauses_master]
            WHERE Burglary_Status = 1 AND Burglary_AddonId = 0;
            """, connection, transaction))
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                idsByName[GetString(reader, "Burglary_ClauseName")] =
                    GetInt32(reader, "Burglary_ClauseId");
        }

        var ids = new List<string>(clauses.Count);
        foreach (var clause in clauses.OrderBy(clause => clause.SortOrder))
        {
            if (!ClauseNames.TryGetValue(clause.Code, out var name) ||
                !idsByName.TryGetValue(name, out var id))
                throw new ArgumentException($"The selected Burglary clause '{clause.Code}' is not available.");
            ids.Add(id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        return ids.Count == 0 ? "" : string.Join(",", ids) + ",";
    }

    private static string BuildClauseValues(IReadOnlyList<BurglaryClauseRequest> clauses)
    {
        ValidateLegacyDelimiter(clauses.Select(clause => clause.Value), "Clause values");
        return string.Join("", clauses.OrderBy(clause => clause.SortOrder)
            .Select(clause => $"{clause.Value}|"));
    }

    private static IReadOnlyList<BurglaryTextSectionResponse> SplitLegacyText(string text)
    {
        var values = text.Split('|', StringSplitOptions.None).ToList();
        if (values.Count > 0 && values[^1].Length == 0)
            values.RemoveAt(values.Count - 1);
        return values.Select((value, index) => new BurglaryTextSectionResponse(value, index)).ToArray();
    }

    private static void ValidateLegacyDelimiter(IEnumerable<string> values, string fieldName)
    {
        if (values.Any(value => value.Contains('|', StringComparison.Ordinal)))
            throw new ArgumentException($"{fieldName} cannot contain the legacy '|' separator.");
    }

    private static CalculationTotals CalculateTotals(BurglaryQuotationSaveRequest request)
    {
        var sumInsured = request.Locations.SelectMany(location => location.Components)
            .Where(component => component.Enabled)
            .Sum(component => component.Amount);
        var basePremium = decimal.Round(sumInsured * request.PremiumRate / 100m, 2, MidpointRounding.AwayFromZero);
        var floaterPremium = request.FloaterEnabled
            ? decimal.Round(basePremium * 0.10m, 2, MidpointRounding.AwayFromZero)
            : 0m;
        var grossPremium = basePremium + floaterPremium;
        var taxAmount = decimal.Round(grossPremium * 0.18m, 2, MidpointRounding.AwayFromZero);
        return new CalculationTotals(sumInsured, basePremium, floaterPremium, grossPremium, taxAmount, grossPremium + taxAmount);
    }

    private static BurglaryStoredFile ReadStoredFile(IDataRecord reader)
    {
        var storageName = GetString(reader, "StorageName");
        return new BurglaryStoredFile(
            GetString(reader, "FileName"),
            storageName,
            ContentTypeFromStorageName(storageName),
            GetInt64OrZero(reader, "Length"));
    }

    private static string ContentTypeFromStorageName(string? storageName)
        => Path.GetExtension(storageName ?? "").ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".xls" => "application/vnd.ms-excel",
            _ => "application/octet-stream"
        };

    private static SqlCommand CreateProcedure(SqlConnection connection, SqlTransaction? transaction, string name)
        => new(name, connection, transaction)
        {
            CommandType = CommandType.StoredProcedure,
            CommandTimeout = CommandTimeoutSeconds
        };

    private static void AddDecimal(SqlCommand command, string name, decimal value)
    {
        var parameter = command.Parameters.Add(name, SqlDbType.Decimal);
        parameter.Precision = 18;
        parameter.Scale = 6;
        parameter.Value = value;
    }

    private static void AddQuoteKeys(SqlCommand command, long quoteId, long quotationId)
    {
        command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
        command.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
    }

    private static int GetInt32(IDataRecord record, string name)
        => Convert.ToInt32(record.GetValue(record.GetOrdinal(name)));

    private static int GetInt32OrZero(IDataRecord record, string name)
    {
        var ordinal = record.GetOrdinal(name);
        return record.IsDBNull(ordinal) ? 0 : Convert.ToInt32(record.GetValue(ordinal));
    }

    private static int? GetInt32OrNull(IDataRecord record, string name)
    {
        var ordinal = record.GetOrdinal(name);
        return record.IsDBNull(ordinal) ? null : Convert.ToInt32(record.GetValue(ordinal));
    }

    private static long GetInt64(IDataRecord record, string name)
        => Convert.ToInt64(record.GetValue(record.GetOrdinal(name)));

    private static long GetInt64OrZero(IDataRecord record, string name)
    {
        var ordinal = record.GetOrdinal(name);
        return record.IsDBNull(ordinal) ? 0 : Convert.ToInt64(record.GetValue(ordinal));
    }

    private static decimal GetDecimal(IDataRecord record, string name)
    {
        var ordinal = record.GetOrdinal(name);
        return record.IsDBNull(ordinal) ? 0m : Convert.ToDecimal(record.GetValue(ordinal));
    }

    private static bool GetBoolean(IDataRecord record, string name)
    {
        var ordinal = record.GetOrdinal(name);
        return !record.IsDBNull(ordinal) && Convert.ToBoolean(record.GetValue(ordinal));
    }

    private static string GetString(IDataRecord record, string name)
    {
        var ordinal = record.GetOrdinal(name);
        return record.IsDBNull(ordinal) ? "" : Convert.ToString(record.GetValue(ordinal)) ?? "";
    }

    private static string? GetNullableString(IDataRecord record, string name)
    {
        var ordinal = record.GetOrdinal(name);
        return record.IsDBNull(ordinal) ? null : Convert.ToString(record.GetValue(ordinal));
    }

    private static DateTimeOffset GetDateTimeOffset(IDataRecord record, string name)
    {
        var date = Convert.ToDateTime(record.GetValue(record.GetOrdinal(name)));
        return new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc));
    }

    private static DateTimeOffset? GetNullableDateTimeOffset(IDataRecord record, string name)
    {
        var ordinal = record.GetOrdinal(name);
        if (record.IsDBNull(ordinal))
            return null;

        var date = Convert.ToDateTime(record.GetValue(ordinal));
        return new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc));
    }

    private sealed record BurglaryHeader(
        int ListedEntityId,
        string EntityName,
        string InsuredName,
        string Email,
        string Mobile,
        string OtherDetail);

    private sealed record BurglaryCalculation(
        long InsuranceCompanyId,
        string Occupancy,
        DateTimeOffset InceptionDate,
        DateTimeOffset ExpiryDate,
        int? ShortPeriodInsurance,
        decimal PremiumRate,
        decimal SumInsured,
        decimal BasePremium,
        decimal FloaterPremium,
        decimal GrossPremium,
        decimal TaxAmount,
        decimal PremiumPayable,
        bool FloaterEnabled,
        bool NormalExcessEnabled,
        string NormalExcess,
        bool TheftExcessEnabled,
        string TheftExcess,
        string Notes,
        string InsuranceCompanyName,
        string PolicyNumber);

    private sealed record CalculationTotals(
        decimal SumInsured,
        decimal BasePremium,
        decimal FloaterPremium,
        decimal GrossPremium,
        decimal TaxAmount,
        decimal PremiumPayable);

    private sealed record ExistingCalculation(
        string SlipStatus,
        string? StorageName,
        string LegacyFilePath,
        string PreviousPolicy);
}
