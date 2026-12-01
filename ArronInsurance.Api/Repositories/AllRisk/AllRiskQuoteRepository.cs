using System.Data;
using System.Diagnostics;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs.AllRisk;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.AllRisk;

public sealed class AllRiskQuoteRepository : IAllRiskQuoteRepository
{
    private const string Schema = "C358413_imguru";
    private static readonly HashSet<int> SupportedProductIds = [40, 41, 42, 50];
    private readonly string _connectionString;
    private readonly ILogger<AllRiskQuoteRepository> _logger;

    public AllRiskQuoteRepository(
        IConfiguration configuration,
        ILogger<AllRiskQuoteRepository> logger)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");
        _logger = logger;
    }

    public async Task<IReadOnlyList<AllRiskQuoteListItem>> GetQuotesAsync(
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken)
    {
        var rows = new List<(long QuoteId, string QuoteNumber, int ProductId, string InsuredName,
            decimal PremiumPayable, DateTimeOffset CreatedOn, DateTimeOffset? SlipGeneratedOn,
            string CreatedByName, bool SlipGenerated, bool IsTransferred)>();
        await using var connection = new SqlConnection(_connectionString);
        await using var command = new SqlCommand(
            StoredProcedureNames.SP_GET_ALL_RISK_DESC_DETAIL_HEADER_MASTER,
            connection)
        {
            CommandType = CommandType.StoredProcedure
        };
        command.Parameters.Add("@PK_Loginid", SqlDbType.BigInt).Value = loginId;
        command.Parameters.Add("@LoginType", SqlDbType.Int).Value = loginType;
        command.Parameters.Add("@Status", SqlDbType.Bit).Value = true;
        command.Parameters.Add("@StartRow", SqlDbType.Int).Value = 1;
        command.Parameters.Add("@EndRow", SqlDbType.Int).Value = 50000;
        command.Parameters.Add("@LocationID", SqlDbType.Int).Value = locationId;

        await connection.OpenAsync(cancellationToken);
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var productId = GetInt32(reader, "ProductID");
                if (!SupportedProductIds.Contains(productId))
                    continue;

                rows.Add((
                    GetInt64(reader, "PK_QuoteId"),
                    GetString(reader, "AllRisk_QuoteNumber"),
                    productId,
                    GetString(reader, "AllRisk_InsuredName"),
                    GetDecimal(reader, "AllRisk_Premium_Pay"),
                    GetDateTimeOffset(reader, "AllRisk_Cdate"),
                    GetNullableDateTimeOffset(reader, "ps_Cdate"),
                    GetString(reader, "login_FirstName"),
                    IsGenerated(GetString(reader, "Generate_Slip_Status")) ||
                        GetBoolean(reader, "ps_isPrint"),
                    GetBoolean(reader, "ps_isTransfer")));
            }
        }

        var quotationIds = await GetLatestQuotationIdsAsync(connection, cancellationToken);
        var quotes = new List<AllRiskQuoteListItem>(rows.Count);
        foreach (var row in rows)
        {
            quotationIds.TryGetValue(row.QuoteId, out var quotationId);
            quotes.Add(new AllRiskQuoteListItem(
                row.QuoteId,
                row.QuoteNumber,
                row.ProductId,
                row.InsuredName,
                row.PremiumPayable,
                row.CreatedOn,
                row.SlipGeneratedOn,
                row.CreatedByName,
                row.SlipGenerated,
                row.IsTransferred,
                quotationId));
        }
        return quotes;
    }

    public async Task<AllRiskQuoteResponse?> GetQuoteAsync(
        long quoteId,
        long? quotationId,
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();
        var phase = "open connection";
        try
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);
            LogSlowReadPhase(quoteId, quotationId, phase, timer.Elapsed);

            phase = "check quotation access";
            timer.Restart();
            if (!await IsQuoteAccessibleAsync(
                connection,
                quoteId,
                quotationId,
                loginId,
                loginType,
                locationId,
                cancellationToken))
                return null;
            LogSlowReadPhase(quoteId, quotationId, phase, timer.Elapsed);

            phase = "load quotation header";
            timer.Restart();
            AllRiskHeader? header;
            await using (var command = new SqlCommand(
                StoredProcedureNames.SP_GET_ALL_RISK_DESC_DETAIL_HEADER_BY_QUOTE_ID,
                connection)
            {
                CommandType = CommandType.StoredProcedure
            })
            {
                command.Parameters.Add("@PK_QuoteID", SqlDbType.BigInt).Value = quoteId;
                command.Parameters.Add("@Status", SqlDbType.Bit).Value = true;
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                if (!await reader.ReadAsync(cancellationToken))
                    return null;

                header = new AllRiskHeader(
                    GetInt32(reader, "ProductID"),
                    GetNullableInt64(reader, "FK_GroupID"),
                    GetString(reader, "AllRisk_QuoteNumber"),
                    GetString(reader, "AllRisk_InsuredName"),
                    GetNullableString(reader, "AllRisk_Mobile"),
                    GetNullableString(reader, "AllRisk_EmailID"),
                    GetString(reader, "AllRisk_TypeofPolicy"),
                    GetNullableInt64(reader, "FK_DeptID"),
                    GetNullableInt64(reader, "FK_ProductID"),
                    GetNullableString(reader, "OtherDetail"));
            }
            LogSlowReadPhase(quoteId, quotationId, phase, timer.Elapsed);

            if (!SupportedProductIds.Contains(header.ProductId))
                return null;

            phase = "load quotation detail";
            timer.Restart();
            var detail = await GetDetailAsync(connection, quoteId, quotationId, cancellationToken);
            if (detail is null)
                return null;
            LogSlowReadPhase(quoteId, quotationId, phase, timer.Elapsed);

            phase = "load selected companies";
            timer.Restart();
            var companies = await GetSelectedCompaniesAsync(connection, quoteId, cancellationToken);
            LogSlowReadPhase(quoteId, quotationId, phase, timer.Elapsed);

            phase = "load location details";
            timer.Restart();
            var locations = await GetLocationsAsync(connection, quoteId, cancellationToken);
            LogSlowReadPhase(quoteId, quotationId, phase, timer.Elapsed);

            return new AllRiskQuoteResponse(
                quoteId,
                header.QuoteNumber,
                detail.QuotationId,
                header.ProductId,
                header.GroupId,
                header.InsuredName,
                header.Mobile,
                header.Email,
                header.TypeOfPolicy,
                header.DepartmentId,
                header.AssociatedProductId,
                detail.InsuranceCompanyId,
                detail.InsuranceCompanyName,
                DateOnly.FromDateTime(detail.InceptionDate),
                DateOnly.FromDateTime(detail.ExpiryDate),
                detail.Occupancy,
                detail.SubjectMatterInsured,
                detail.Coverage,
                detail.Location,
                detail.SumInsured,
                detail.NetPremium,
                detail.StfiPremium,
                detail.EqPremium,
                detail.TerrorismPremium,
                detail.ErfPremium,
                detail.TotalPremium,
                detail.TaxAmount,
                detail.TaxPercent,
                detail.PremiumPayable,
                header.Notes,
                companies.Select(item => item.EntityMigrationMasterId).ToArray(),
                locations);
        }
        catch (SqlException exception)
        {
            _logger.LogError(
                exception,
                "SQL failure while reading AllRisk quotation {QuoteId}/{QuotationId} during {Phase} after {ElapsedMs} ms.",
                quoteId,
                quotationId,
                phase,
                timer.ElapsedMilliseconds);
            throw;
        }
    }

    public async Task<(long QuoteId, long QuotationId, string QuoteNumber)> SaveQuoteAsync(
        AllRiskQuoteSaveRequest request,
        string insuredName,
        string quoteNumberEntityName,
        string companyCode,
        long actingUserId,
        int locationId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        try
        {
            var quoteId = request.QuoteId;
            var quoteNumber = "";
            if (quoteId.HasValue)
            {
                var existingQuoteNumber = "";
                var existing = await ReadExistingQuoteAsync(
                    connection,
                    transaction,
                    quoteId.Value,
                    request.QuotationId!.Value,
                    cancellationToken);
                if (existing is null || !SupportedProductIds.Contains(existing.Value.ProductId))
                    throw new KeyNotFoundException("The AllRisk quotation was not found.");
                quoteNumber = existing.Value.QuoteNumber;
                existingQuoteNumber = quoteNumber;
                if (existing.Value.ProductId != request.ProductId)
                    throw new ArgumentException("The product on an existing quotation cannot be changed.");
                if (string.IsNullOrWhiteSpace(existingQuoteNumber))
                    quoteNumber = await GenerateUniqueQuoteNumberAsync(
                        connection,
                        transaction,
                        request.ProductId,
                        quoteNumberEntityName,
                        companyCode,
                        cancellationToken);
            }

            if (string.IsNullOrWhiteSpace(quoteNumber))
                quoteNumber = await GenerateUniqueQuoteNumberAsync(
                    connection,
                    transaction,
                    request.ProductId,
                    quoteNumberEntityName,
                    companyCode,
                    cancellationToken);

            var now = DateTime.UtcNow;
            if (quoteId.HasValue)
            {
                await SaveHeaderAsync(
                    connection,
                    transaction,
                    StoredProcedureNames.SP_UPDATE_ALL_RISK_DESC_DETAIL_HEADER_MASTER,
                    request,
                    insuredName,
                    actingUserId,
                    now,
                    quoteId.Value,
                    locationId,
                    cancellationToken);
                await using (var quoteNumberCommand = new SqlCommand(
                    $"""
                    UPDATE [{Schema}].[All_Risk_Desc_Detail_Header_Master]
                    SET [AllRisk_QuoteNumber] = @QuoteNumber
                    WHERE [PK_QuoteID] = @QuoteId;
                    """,
                    connection,
                    transaction))
                {
                    quoteNumberCommand.Parameters.Add("@QuoteNumber", SqlDbType.NVarChar, 100).Value = quoteNumber;
                    quoteNumberCommand.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId.Value;
                    await quoteNumberCommand.ExecuteNonQueryAsync(cancellationToken);
                }
                await SaveDetailAsync(
                    connection,
                    transaction,
                    StoredProcedureNames.SP_UPDATE_ALL_RISK_DESC_DETAIL_MASTER,
                    request,
                    quoteId.Value,
                    request.QuotationId!.Value,
                    locationId,
                    cancellationToken);
                await using (var locationCommand = new SqlCommand(
                    $"""
                    UPDATE [{Schema}].[All_Risk_Desc_Detail_Master]
                    SET [FK_LocationID] = @LocationId
                    WHERE [FK_QuoteId] = @QuoteId AND [PK_QuotationId] = @QuotationId;
                    """,
                    connection,
                    transaction))
                {
                    locationCommand.Parameters.Add("@LocationId", SqlDbType.Int).Value = locationId;
                    locationCommand.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId.Value;
                    locationCommand.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = request.QuotationId!.Value;
                    await locationCommand.ExecuteNonQueryAsync(cancellationToken);
                }
            }
            else
            {
                quoteId = await SaveHeaderAsync(
                    connection,
                    transaction,
                    StoredProcedureNames.SP_INSERT_ALL_RISK_DESC_DETAIL_HEADER_MASTER,
                    request,
                    insuredName,
                    actingUserId,
                    now,
                    null,
                    locationId,
                    cancellationToken);
                await using (var quoteNumberCommand = new SqlCommand(
                    $"""
                    UPDATE [{Schema}].[All_Risk_Desc_Detail_Header_Master]
                    SET [AllRisk_QuoteNumber] = @QuoteNumber
                    WHERE [PK_QuoteID] = @QuoteId;
                    """,
                    connection,
                    transaction))
                {
                    quoteNumberCommand.Parameters.Add("@QuoteNumber", SqlDbType.NVarChar, 100).Value = quoteNumber;
                    quoteNumberCommand.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId.Value;
                    await quoteNumberCommand.ExecuteNonQueryAsync(cancellationToken);
                }

                request = request with { QuoteId = quoteId };
                var insertedDetailId = await SaveDetailAsync(
                    connection,
                    transaction,
                    StoredProcedureNames.SP_INSERT_ALL_RISK_DESC_DETAIL_MASTER,
                    request,
                    quoteId.Value,
                    null,
                    locationId,
                    cancellationToken);
                request = request with { QuotationId = insertedDetailId };
            }

            await SaveCompaniesAndLocationsAsync(
                connection,
                transaction,
                request,
                quoteId!.Value,
                actingUserId,
                now,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return (quoteId.Value, request.QuotationId!.Value, quoteNumber);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<bool> MarkSlipGeneratedAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await using var command = new SqlCommand(
            $"""
            UPDATE D
            SET [Generate_Slip_Status] = N'Yes'
            FROM [{Schema}].[All_Risk_Desc_Detail_Master] AS D
            INNER JOIN [{Schema}].[All_Risk_Desc_Detail_Header_Master] AS H
                ON H.[PK_QuoteID] = D.[FK_QuoteId]
            WHERE D.[FK_QuoteId] = @QuoteId
              AND D.[PK_QuotationId] = @QuotationId
              AND D.[AllRisk_Status] = 1
              AND H.[AllRisk_Status] = 1
              AND H.[ProductID] IN (40, 41, 42, 50);
            """,
            connection);
        command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
        command.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
        await connection.OpenAsync(cancellationToken);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<bool> DeleteQuoteAsync(
        long quoteId,
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        try
        {
            if (!await IsQuoteAccessibleAsync(
                connection,
                quoteId,
                null,
                loginId,
                loginType,
                locationId,
                cancellationToken,
                transaction))
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            await using var command = new SqlCommand(
                StoredProcedureNames.SP_DELETE_ALL_RISK_DESC_HEADER_MASTER,
                connection,
                transaction)
            {
                CommandType = CommandType.StoredProcedure
            };
            command.Parameters.Add("@PK_QuoteID", SqlDbType.BigInt).Value = quoteId;
            command.Parameters.Add("@AllRisk_Status", SqlDbType.Bit).Value = false;
            var affectedRows = await command.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return affectedRows > 0;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static async Task<long> SaveHeaderAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string procedureName,
        AllRiskQuoteSaveRequest request,
        string insuredName,
        long actingUserId,
        DateTime now,
        long? quoteId,
        int locationId,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(procedureName, connection, transaction)
        {
            CommandType = CommandType.StoredProcedure
        };
        if (quoteId.HasValue)
            command.Parameters.Add("@PK_QuoteID", SqlDbType.BigInt).Value = quoteId.Value;
        command.Parameters.Add("@AllRisk_Cdate", SqlDbType.DateTime).Value = now;
        command.Parameters.Add("@AllRisk_ClientType", SqlDbType.NVarChar, 50).Value = "Corporate";
        command.Parameters.Add("@AllRisk_InsuredName", SqlDbType.NVarChar, 200).Value = insuredName;
        command.Parameters.Add("@AllRisk_Dob", SqlDbType.DateTime).Value = now.Date;
        command.Parameters.Add("@AllRisk_Address", SqlDbType.NVarChar, -1).Value = "";
        command.Parameters.Add("@AllRisk_IntermediatryName", SqlDbType.NVarChar, -1).Value = "";
        command.Parameters.Add("@AllRisk_locationAddress", SqlDbType.NVarChar, -1).Value =
            string.Join(Environment.NewLine, request.Locations.Select(location => location.Address)
                .Where(address => !string.IsNullOrWhiteSpace(address)));
        command.Parameters.Add("@AllRisk_InsurerBusiness", SqlDbType.NVarChar, 400).Value = "";
        command.Parameters.Add("@AllRisk_ModifiedDate", SqlDbType.DateTime).Value = now;
        command.Parameters.Add("@AllRisk_TypeofPolicy", SqlDbType.NVarChar, 100).Value =
            ResolvePolicyType(request);
        command.Parameters.Add("@fk_LoginId", SqlDbType.BigInt).Value = actingUserId;
        command.Parameters.Add("@AllRisk_Status", SqlDbType.Bit).Value = true;
        command.Parameters.Add("@AllRisk_Mobile", SqlDbType.NVarChar, 50).Value = DbValue(request.Mobile?.Trim());
        command.Parameters.Add("@AllRisk_EmailID", SqlDbType.NVarChar, 100).Value = DbValue(request.Email?.Trim());
        command.Parameters.Add("@FK_ClientID", SqlDbType.BigInt).Value = DBNull.Value;
        command.Parameters.Add("@FK_GroupID", SqlDbType.BigInt).Value = request.GroupId;
        command.Parameters.Add("@FK_PlantID", SqlDbType.BigInt).Value = DBNull.Value;
        command.Parameters.Add("@ProductID", SqlDbType.Int).Value = request.ProductId;
        command.Parameters.Add("@FK_DeptID", SqlDbType.Int).Value = DbValue(request.DepartmentId is null ? null : checked((int)request.DepartmentId.Value));
        command.Parameters.Add("@FK_ProductID", SqlDbType.Int).Value = DbValue(request.AssociatedProductId is null ? null : checked((int)request.AssociatedProductId.Value));
        command.Parameters.Add("@OtherDetail", SqlDbType.NVarChar, -1).Value = DbValue(request.Notes);

        if (!quoteId.HasValue)
            command.Parameters.Add("@FK_LocationID", SqlDbType.Int).Value = locationId;

        if (quoteId.HasValue)
        {
            await command.ExecuteNonQueryAsync(cancellationToken);
            return quoteId.Value;
        }

        var returnValue = command.Parameters.Add("@RETURN_VALUE", SqlDbType.Int);
        returnValue.Direction = ParameterDirection.ReturnValue;
        await command.ExecuteNonQueryAsync(cancellationToken);
        return Convert.ToInt64(returnValue.Value);
    }

    private static async Task<long> SaveDetailAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string procedureName,
        AllRiskQuoteSaveRequest request,
        long quoteId,
        long? quotationId,
        int locationId,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(procedureName, connection, transaction)
        {
            CommandType = CommandType.StoredProcedure
        };
        if (quotationId.HasValue)
            command.Parameters.Add("@PK_QuotationId", SqlDbType.BigInt).Value = quotationId.Value;
        command.Parameters.Add("@AllRisk_CDate", SqlDbType.DateTime).Value = DateTime.UtcNow;
        command.Parameters.Add("@FK_QuoteId", SqlDbType.BigInt).Value = quoteId;
        command.Parameters.Add("@FK_InsuranceCompID", SqlDbType.BigInt).Value = request.InsuranceCompanyId;
        command.Parameters.Add("@AllRisk_InceptionDate", SqlDbType.DateTime).Value = request.InceptionDate.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@AllRisk_ExpDate", SqlDbType.DateTime).Value = request.ExpiryDate.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@AllRisk_Occupancy", SqlDbType.NVarChar, -1).Value = DbValue(request.Occupancy);
        command.Parameters.Add("@AllRisk_SubjectMatterInsured", SqlDbType.NVarChar, -1)
            .Value = request.SubjectMatterInsured.Trim();
        command.Parameters.Add("@AllRisk_Coverage", SqlDbType.NVarChar, -1)
            .Value = request.Coverage.Trim();
        var locationText = string.Join(Environment.NewLine,
            request.Locations.Select(location => location.Address)
                .Where(address => !string.IsNullOrWhiteSpace(address)));
        command.Parameters.Add("@AllRisk_Location", SqlDbType.NVarChar, -1).Value = locationText;
        AddDecimalParameter(command, "@AllRisk_SumInsured", request.SumInsured);
        AddDecimalParameter(command, "@AllRisk_Net_Pre", request.NetPremium);
        AddDecimalParameter(command, "@AllRisk_STFI_Pre", request.StfiPremium);
        AddDecimalParameter(command, "@AllRisk_EQ_Pre", request.EqPremium);
        AddDecimalParameter(command, "@AllRisk_Terrorism_Pre", request.TerrorismPremium);
        AddDecimalParameter(command, "@AllRisk_ERF", request.ErfPremium);
        AddDecimalParameter(command, "@AllRisk_PaidUpCapital", request.Locations.FirstOrDefault()?.PaidUpCapital);
        AddDecimalParameter(command, "@AllRisk_Turnover", request.Locations.FirstOrDefault()?.Turnover);
        var taxablePremium = GetTotalPremium(request);
        var taxAmount = request.IsGstApplicable ? Math.Round(taxablePremium * 0.18m, 2) : 0m;
        AddDecimalParameter(command, "@AllRisk_Total_Pre", taxablePremium);
        AddDecimalParameter(command, "@AllRisk_STax_pre", taxAmount);
        AddDecimalParameter(command, "@AllRisk_Premium_Pay", taxablePremium + taxAmount);
        command.Parameters.Add("@AllRisk_Status", SqlDbType.Bit).Value = true;
        var taxPercentParameter = command.Parameters.Add("@AllRisk_STaxPercent", SqlDbType.Decimal);
        taxPercentParameter.Precision = 18;
        taxPercentParameter.Scale = 2;
        taxPercentParameter.Value = request.IsGstApplicable ? 18m : DBNull.Value;

        if (quotationId.HasValue)
        {
            command.Parameters.Add("@Generate_Slip_Status", SqlDbType.NVarChar, 10).Value = "No";
            await command.ExecuteNonQueryAsync(cancellationToken);
            return quotationId.Value;
        }

        command.Parameters.Add("@Renew_Status", SqlDbType.Bit).Value = false;
        command.Parameters.Add("@Renew_Date", SqlDbType.DateTime).Value = DBNull.Value;
        command.Parameters.Add("@FK_LocationID", SqlDbType.Int).Value = locationId;
        var returnValue = command.Parameters.Add("@RETURN_VALUE", SqlDbType.Int);
        returnValue.Direction = ParameterDirection.ReturnValue;
        await command.ExecuteNonQueryAsync(cancellationToken);
        return Convert.ToInt64(returnValue.Value);
    }

    private static async Task SaveCompaniesAndLocationsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        AllRiskQuoteSaveRequest request,
        long quoteId,
        long actingUserId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        await using (var deleteLocations = new SqlCommand(
            $"DELETE FROM [{Schema}].[AllRisk_Quote_Location_Detail] WHERE [QuoteId] = @QuoteId;",
            connection,
            transaction))
        {
            deleteLocations.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
            await deleteLocations.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var deleteCompanies = new SqlCommand(
            $"DELETE FROM [{Schema}].[AllRisk_Quote_Company] WHERE [QuoteId] = @QuoteId;",
            connection,
            transaction))
        {
            deleteCompanies.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
            await deleteCompanies.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var entityId in request.SelectedEntityIds.Distinct())
        {
            await using var command = new SqlCommand(
                $"""
                INSERT INTO [{Schema}].[AllRisk_Quote_Company]
                    ([QuoteId], [EntityMigrationMasterId], [CreatedBy], [CreatedOn])
                VALUES (@QuoteId, @EntityId, @CreatedBy, @CreatedOn);
                """,
                connection,
                transaction);
            command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
            command.Parameters.Add("@EntityId", SqlDbType.BigInt).Value = entityId;
            command.Parameters.Add("@CreatedBy", SqlDbType.NVarChar, 200).Value = actingUserId.ToString();
            command.Parameters.Add("@CreatedOn", SqlDbType.DateTime2).Value = now;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var location in request.Locations)
        {
            await using var command = new SqlCommand(
                $"""
                INSERT INTO [{Schema}].[AllRisk_Quote_Location_Detail]
                    ([QuoteId], [LocationNo], [EntityMigrationMasterId], [TypeOfPlant],
                     [PaidUpCapital], [Turnover], [LimitOfLiability], [AnnualTurnover],
                     [NetPremium], [StfiPremium], [EqPremium],
                     [Address], [Configuration], [CreatedBy], [CreatedOn])
                VALUES
                    (@QuoteId, @LocationNo, @EntityId, @TypeOfPlant, @PaidUpCapital,
                     @Turnover, @LimitOfLiability, @AnnualTurnover, @NetPremium,
                     @StfiPremium, @EqPremium, @Address,
                     @Configuration, @CreatedBy, @CreatedOn);
                """,
                connection,
                transaction);
            command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
            command.Parameters.Add("@LocationNo", SqlDbType.Int).Value = location.LocationNo;
            command.Parameters.Add("@EntityId", SqlDbType.BigInt).Value = location.EntityMigrationMasterId;
            command.Parameters.Add("@TypeOfPlant", SqlDbType.NVarChar, 200).Value = DbValue(location.TypeOfPlant);
            AddDecimalParameter(command, "@PaidUpCapital", location.PaidUpCapital);
            AddDecimalParameter(command, "@Turnover", location.Turnover);
            AddDecimalParameter(command, "@LimitOfLiability", location.LimitOfLiability);
            AddDecimalParameter(command, "@AnnualTurnover", location.AnnualTurnover);
            AddDecimalParameter(command, "@NetPremium", location.NetPremium);
            AddDecimalParameter(command, "@StfiPremium", location.StfiPremium);
            AddDecimalParameter(command, "@EqPremium", location.EqPremium);
            command.Parameters.Add("@Address", SqlDbType.NVarChar, -1).Value = DbValue(location.Address);
            command.Parameters.Add("@Configuration", SqlDbType.NVarChar, -1).Value = DbValue(location.Configuration);
            command.Parameters.Add("@CreatedBy", SqlDbType.NVarChar, 200).Value = actingUserId.ToString();
            command.Parameters.Add("@CreatedOn", SqlDbType.DateTime2).Value = now;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task<(int ProductId, string QuoteNumber)?> ReadExistingQuoteAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(
            $"""
            SELECT H.[ProductID], H.[AllRisk_QuoteNumber]
            FROM [{Schema}].[All_Risk_Desc_Detail_Header_Master] AS H WITH (UPDLOCK, HOLDLOCK)
            INNER JOIN [{Schema}].[All_Risk_Desc_Detail_Master] AS D WITH (UPDLOCK, HOLDLOCK)
                ON D.[FK_QuoteId] = H.[PK_QuoteID]
            WHERE H.[PK_QuoteID] = @QuoteId
              AND (@QuotationId IS NULL OR D.[PK_QuotationId] = @QuotationId)
              AND H.[AllRisk_Status] = 1
              AND D.[AllRisk_Status] = 1;
            """,
            connection,
            transaction);
        command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
        command.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? (GetInt32(reader, "ProductID"), GetString(reader, "AllRisk_QuoteNumber"))
            : null;
    }

    private static async Task<AllRiskDetail?> GetDetailAsync(
        SqlConnection connection,
        long quoteId,
        long? quotationId,
        CancellationToken cancellationToken)
    {
        var quotationFilter = quotationId.HasValue
            ? "AND D.[PK_QuotationId] = @QuotationId"
            : "";
        await using var command = new SqlCommand(
            $"""
            SELECT TOP (1)
                D.[PK_QuotationId], D.[FK_InsuranceCompID], I.[CompanyName],
                D.[AllRisk_InceptionDate], D.[AllRisk_ExpDate], D.[AllRisk_Occupancy],
                D.[AllRisk_SubjectMatterInsured], D.[AllRisk_Coverage],
                D.[AllRisk_Location], D.[AllRisk_SumInsured], D.[AllRisk_Net_Pre],
                D.[AllRisk_STFI_Pre], D.[AllRisk_EQ_Pre], D.[AllRisk_Terrorism_Pre],
                D.[AllRisk_ERF], D.[AllRisk_Total_Pre], D.[AllRisk_STax_pre],
                D.[AllRisk_STaxPercent], D.[AllRisk_Premium_Pay]
            FROM [{Schema}].[All_Risk_Desc_Detail_Master] AS D
            INNER JOIN [{Schema}].[Insurance_Company_Master_New] AS I
                ON I.[PK_CompanyID] = D.[FK_InsuranceCompID]
            WHERE D.[FK_QuoteId] = @QuoteId
              AND D.[AllRisk_Status] = 1
              {quotationFilter}
            ORDER BY D.[PK_QuotationId] DESC;
            """,
            connection);
        command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
        if (quotationId.HasValue)
            command.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId.Value;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            return null;

        return new AllRiskDetail(
            GetInt64(reader, "PK_QuotationId"),
            GetInt64(reader, "FK_InsuranceCompID"),
            GetString(reader, "CompanyName"),
            GetDateTime(reader, "AllRisk_InceptionDate"),
            GetDateTime(reader, "AllRisk_ExpDate"),
            GetString(reader, "AllRisk_Occupancy"),
            GetString(reader, "AllRisk_SubjectMatterInsured"),
            GetString(reader, "AllRisk_Coverage"),
            GetString(reader, "AllRisk_Location"),
            GetDecimal(reader, "AllRisk_SumInsured"),
            GetDecimal(reader, "AllRisk_Net_Pre"),
            GetDecimal(reader, "AllRisk_STFI_Pre"),
            GetDecimal(reader, "AllRisk_EQ_Pre"),
            GetDecimal(reader, "AllRisk_Terrorism_Pre"),
            GetDecimal(reader, "AllRisk_ERF"),
            GetDecimal(reader, "AllRisk_Total_Pre"),
            GetDecimal(reader, "AllRisk_STax_pre"),
            GetNullableDecimal(reader, "AllRisk_STaxPercent"),
            GetDecimal(reader, "AllRisk_Premium_Pay"));
    }

    private static async Task<bool> IsQuoteAccessibleAsync(
        SqlConnection connection,
        long quoteId,
        long? quotationId,
        long loginId,
        int loginType,
        int locationId,
        CancellationToken cancellationToken,
        SqlTransaction? transaction = null)
    {
        if (locationId < 0 || (loginType != 1 && locationId == 0))
            return false;

        var accessFilter = loginType == 1
            ? """
              AND (@LocationId = 0 OR D.[FK_LocationID] = @LocationId)
              """
            : """
              AND D.[FK_LocationID] = @LocationId
              AND H.[fk_LoginId] IN (SELECT [PK_Loginid] FROM UserHierarchy)
              """;
        var hierarchy = loginType == 1
            ? ""
            : """
              ;WITH UserHierarchy AS
              (
                  SELECT [PK_Loginid]
                  FROM [C358413_imguru].[User_Login_master]
                  WHERE [PK_Loginid] = @LoginId

                  UNION ALL

                  SELECT Child.[PK_Loginid]
                  FROM [C358413_imguru].[User_Login_master] AS Child
                  INNER JOIN UserHierarchy AS Parent
                      ON Parent.[PK_Loginid] = Child.[FK_underAccID]
              )
              """;
        var quotationFilter = quotationId.HasValue
            ? "AND D.[PK_QuotationId] = @QuotationId"
            : "";
        var commandText = $"""
            {hierarchy}
            SELECT CONVERT(bit, CASE WHEN EXISTS
            (
                SELECT 1
                FROM [{Schema}].[All_Risk_Desc_Detail_Header_Master] AS H
                INNER JOIN [{Schema}].[All_Risk_Desc_Detail_Master] AS D
                    ON D.[FK_QuoteId] = H.[PK_QuoteID]
                WHERE H.[PK_QuoteID] = @QuoteId
                  {quotationFilter}
                  AND H.[AllRisk_Status] = 1
                  AND D.[AllRisk_Status] = 1
                  AND H.[ProductID] IN (40, 41, 42, 50)
                  {accessFilter}
            ) THEN 1 ELSE 0 END);
            """;
        await using var command = new SqlCommand(commandText, connection, transaction);
        command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
        if (quotationId.HasValue)
            command.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId.Value;
        command.Parameters.Add("@LoginId", SqlDbType.BigInt).Value = loginId;
        command.Parameters.Add("@LoginType", SqlDbType.Int).Value = loginType;
        command.Parameters.Add("@LocationId", SqlDbType.Int).Value = locationId;
        return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
    }

    private static async Task<IReadOnlyList<AllRiskCompany>> GetSelectedCompaniesAsync(
        SqlConnection connection,
        long quoteId,
        CancellationToken cancellationToken)
    {
        var companies = new List<AllRiskCompany>();
        await using var command = new SqlCommand(
            $"""
            SELECT C.[EntityMigrationMasterId], E.[EntityName], E.[CoCode]
            FROM [{Schema}].[AllRisk_Quote_Company] AS C
            INNER JOIN [{Schema}].[EntityMigrationMaster] AS E
                ON E.[ID] = C.[EntityMigrationMasterId]
            WHERE C.[QuoteId] = @QuoteId
            ORDER BY E.[EntityName];
            """,
            connection);
        command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            companies.Add(new AllRiskCompany(
                GetInt64(reader, "EntityMigrationMasterId"),
                GetString(reader, "EntityName"),
                GetString(reader, "CoCode")));
        }
        return companies;
    }

    private static async Task<IReadOnlyList<AllRiskQuoteLocation>> GetLocationsAsync(
        SqlConnection connection,
        long quoteId,
        CancellationToken cancellationToken)
    {
        var locations = new List<AllRiskQuoteLocation>();
        await using var command = new SqlCommand(
            $"""
            SELECT L.[LocationNo], L.[EntityMigrationMasterId], E.[EntityName], E.[CoCode],
                L.[TypeOfPlant], L.[PaidUpCapital], L.[Turnover], L.[LimitOfLiability],
                L.[AnnualTurnover], L.[NetPremium], L.[StfiPremium], L.[EqPremium],
                L.[Address], L.[Configuration]
            FROM [{Schema}].[AllRisk_Quote_Location_Detail] AS L
            INNER JOIN [{Schema}].[EntityMigrationMaster] AS E
                ON E.[ID] = L.[EntityMigrationMasterId]
            WHERE L.[QuoteId] = @QuoteId
            ORDER BY L.[LocationNo];
            """,
            connection);
        command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            locations.Add(new AllRiskQuoteLocation(
                GetInt32(reader, "LocationNo"),
                GetInt64(reader, "EntityMigrationMasterId"),
                GetString(reader, "EntityName"),
                GetString(reader, "CoCode"),
                GetNullableString(reader, "TypeOfPlant"),
                GetNullableDecimal(reader, "PaidUpCapital"),
                GetNullableDecimal(reader, "Turnover"),
                GetNullableDecimal(reader, "LimitOfLiability"),
                GetNullableDecimal(reader, "AnnualTurnover"),
                GetNullableDecimal(reader, "NetPremium"),
                GetNullableDecimal(reader, "StfiPremium"),
                GetNullableDecimal(reader, "EqPremium"),
                GetNullableString(reader, "Address"),
                GetNullableString(reader, "Configuration")));
        }
        return locations;
    }

    private static async Task<Dictionary<long, long>> GetLatestQuotationIdsAsync(
        SqlConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(
            $"""
            SELECT [FK_QuoteId], MAX([PK_QuotationId]) AS [PK_QuotationId]
            FROM [{Schema}].[All_Risk_Desc_Detail_Master]
            WHERE [AllRisk_Status] = 1
            GROUP BY [FK_QuoteId];
            """,
            connection);
        var quotationIds = new Dictionary<long, long>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            quotationIds[GetInt64(reader, "FK_QuoteId")] = GetInt64(reader, "PK_QuotationId");
        return quotationIds;
    }

    private static async Task<string> GenerateUniqueQuoteNumberAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int productId,
        string entityName,
        string companyCode,
        CancellationToken cancellationToken)
    {
        var entitySegment = NormalizeSegment(entityName);
        var companySegment = NormalizeSegment(companyCode);
        if (entitySegment.Length == 0 || companySegment.Length == 0)
            throw new ArgumentException("The selected listed entity and company code must contain letters or numbers.");

        var productSegment = productId switch
        {
            40 => "PLI",
            41 => "PLN",
            42 => "PLA",
            50 => "AR",
            _ => throw new ArgumentOutOfRangeException(nameof(productId))
        };

        for (var attempt = 0; attempt < 10; attempt++)
        {
            var suffix = Random.Shared.Next(0, 1_000_000).ToString("D6");
            var number = $"{DateTime.UtcNow:yy}{entitySegment[..Math.Min(entitySegment.Length, 10)]}" +
                $"{companySegment[..Math.Min(companySegment.Length, 10)]}{productSegment}{suffix}";
            await using var command = new SqlCommand(
                $"""
                SELECT TOP (1) 1
                FROM [{Schema}].[All_Risk_Desc_Detail_Header_Master] WITH (UPDLOCK, HOLDLOCK)
                WHERE [AllRisk_QuoteNumber] = @QuoteNumber;
                """,
                connection,
                transaction);
            command.Parameters.Add("@QuoteNumber", SqlDbType.NVarChar, 100).Value = number;
            if (await command.ExecuteScalarAsync(cancellationToken) is null)
                return number;
        }

        throw new InvalidOperationException("Unable to allocate a unique AllRisk quotation number.");
    }

    private static string NormalizeSegment(string value) =>
        new string(value.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    private void LogSlowReadPhase(
        long quoteId,
        long? quotationId,
        string phase,
        TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.FromSeconds(1))
            return;

        _logger.LogWarning(
            "Slow AllRisk quotation read: {QuoteId}/{QuotationId}, phase {Phase} took {ElapsedMs} ms.",
            quoteId,
            quotationId,
            phase,
            elapsed.TotalMilliseconds);
    }

    private static string ResolvePolicyType(AllRiskQuoteSaveRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.TypeOfPolicy))
            return request.TypeOfPolicy.Trim();

        return request.ProductId switch
        {
            40 => "Public Liability Insurance - Industrial Policy",
            41 => "Public Liability Insurance - Non-industrial Policy",
            42 => "Public Liability Insurance - Act Policy",
            50 => "All Risk Insurance Policy",
            _ => throw new ArgumentOutOfRangeException(nameof(request.ProductId))
        };
    }

    private static decimal GetTotalPremium(AllRiskQuoteSaveRequest request) =>
        request.NetPremium + request.StfiPremium + request.EqPremium +
        request.TerrorismPremium + request.ErfPremium;

    private static bool IsGenerated(string value) =>
        value.Equals("Yes", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
        value == "1";

    private static void AddDecimalParameter(SqlCommand command, string name, decimal? value)
    {
        var parameter = command.Parameters.Add(name, SqlDbType.Decimal);
        parameter.Precision = 18;
        parameter.Scale = 6;
        parameter.Value = DbValue(value);
    }

    private static object DbValue(object? value) => value ?? DBNull.Value;

    private static int GetInt32(IDataRecord record, string name) =>
        record.IsDBNull(record.GetOrdinal(name)) ? 0 : Convert.ToInt32(record[name]);

    private static long GetInt64(IDataRecord record, string name) =>
        record.IsDBNull(record.GetOrdinal(name)) ? 0 : Convert.ToInt64(record[name]);

    private static long? GetNullableInt64(IDataRecord record, string name) =>
        record.IsDBNull(record.GetOrdinal(name)) ? null : Convert.ToInt64(record[name]);

    private static decimal GetDecimal(IDataRecord record, string name) =>
        record.IsDBNull(record.GetOrdinal(name)) ? 0m : Convert.ToDecimal(record[name]);

    private static decimal? GetNullableDecimal(IDataRecord record, string name) =>
        record.IsDBNull(record.GetOrdinal(name)) ? null : Convert.ToDecimal(record[name]);

    private static string GetString(IDataRecord record, string name) =>
        record.IsDBNull(record.GetOrdinal(name)) ? "" : Convert.ToString(record[name]) ?? "";

    private static string? GetNullableString(IDataRecord record, string name) =>
        record.IsDBNull(record.GetOrdinal(name)) ? null : Convert.ToString(record[name]);

    private static DateTime GetDateTime(IDataRecord record, string name) =>
        Convert.ToDateTime(record[record.GetOrdinal(name)]);

    private static DateTimeOffset GetDateTimeOffset(IDataRecord record, string name) =>
        new(GetDateTime(record, name), TimeSpan.Zero);

    private static DateTimeOffset? GetNullableDateTimeOffset(IDataRecord record, string name) =>
        record.IsDBNull(record.GetOrdinal(name)) ? null : GetDateTimeOffset(record, name);

    private static bool GetBoolean(IDataRecord record, string name) =>
        !record.IsDBNull(record.GetOrdinal(name)) && Convert.ToBoolean(record[name]);

    private sealed record AllRiskHeader(
        int ProductId,
        long? GroupId,
        string QuoteNumber,
        string InsuredName,
        string? Mobile,
        string? Email,
        string TypeOfPolicy,
        long? DepartmentId,
        long? AssociatedProductId,
        string? Notes);

    private sealed record AllRiskCompany(long EntityMigrationMasterId, string EntityName, string CoCode);

    private sealed record AllRiskDetail(
        long QuotationId,
        long InsuranceCompanyId,
        string InsuranceCompanyName,
        DateTime InceptionDate,
        DateTime ExpiryDate,
        string Occupancy,
        string SubjectMatterInsured,
        string Coverage,
        string Location,
        decimal SumInsured,
        decimal NetPremium,
        decimal StfiPremium,
        decimal EqPremium,
        decimal TerrorismPremium,
        decimal ErfPremium,
        decimal TotalPremium,
        decimal TaxAmount,
        decimal? TaxPercent,
        decimal PremiumPayable);
}
