using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories;

public sealed class MarineQuoteRepository : IMarineQuoteRepository
{
    private const int MarineReadCommandTimeoutSeconds = 120;
    private const int MarineQuotePageSize = 20;
    private readonly string _connectionString;

    public MarineQuoteRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");
    }

    public async Task<MarineQuoteListPageDto> GetQuotationsAsync(
        long loginId,
        int loginType,
        int locationId,
        MarineQuoteListQuery query,
        CancellationToken cancellationToken = default)
    {
        var startRow = checked((query.Page - 1) * MarineQuotePageSize + 1);
        var endRow = checked(startRow + MarineQuotePageSize - 1);
        var quotations = new List<MarineQuoteListItemDto>();
        var totalCount = 0;
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(
            StoredProcedureNames.SP_GET_ALL_MARINE_QUOTATION_HEADER,
            connection)
        {
            CommandType = CommandType.StoredProcedure
        };
        command.Parameters.Add("@PK_Loginid", SqlDbType.BigInt).Value = loginId;
        command.Parameters.Add("@LoginType", SqlDbType.Int).Value = loginType;
        command.Parameters.Add("@Status", SqlDbType.Bit).Value = loginType != 6;
        command.Parameters.Add("@StartRow", SqlDbType.Int).Value = startRow;
        command.Parameters.Add("@EndRow", SqlDbType.Int).Value = endRow;
        command.Parameters.Add("@LocationID", SqlDbType.Int).Value = locationId;
        command.Parameters.Add("@ProductID", SqlDbType.Int).Value = query.ProductId ?? (object)DBNull.Value;
        command.Parameters.Add("@SearchMode", SqlDbType.NVarChar, 10).Value =
            query.SearchMode is null ? DBNull.Value : query.SearchMode;
        command.Parameters.Add("@Month", SqlDbType.Int).Value = query.Month ?? (object)DBNull.Value;
        command.Parameters.Add("@Year", SqlDbType.Int).Value = query.Year ?? (object)DBNull.Value;
        command.Parameters.Add("@InsuredName", SqlDbType.NVarChar, 200).Value =
            query.InsuredName is null ? DBNull.Value : query.InsuredName;
        command.Parameters.Add("@GenerateDate", SqlDbType.Date).Value =
            query.GenerateDate is { } generateDate
                ? generateDate.ToDateTime(TimeOnly.MinValue)
                : DBNull.Value;

        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                totalCount = GetNullableInt32(reader, "TotalRow") ?? 0;
                var createdOn = GetDateTimeOffset(reader, "Marine_Cdate")
                    ?? throw new InvalidOperationException("The Marine quotation list returned a row without a creation date.");
                quotations.Add(new MarineQuoteListItemDto(
                    GetInt64(reader, "Marine_QuoteId"),
                    "",
                    GetString(reader, "Marine_InsuredName"),
                    createdOn,
                    GetNullableInt32(reader, "ProductID"),
                    GetDateTimeOffset(reader, "ps_Cdate"),
                    GetDecimal(reader, "Marine_Premium_Payable"),
                    GetString(reader, "login_FirstName"),
                    GetBoolean(reader, "ps_isPrint") ||
                        string.Equals(
                            GetString(reader, "Generate_Slip_Status"),
                            "Yes",
                            StringComparison.OrdinalIgnoreCase),
                    GetBoolean(reader, "ps_isTransfer")));
            }
        }

        var quoteNumbers = await GetQuoteNumbersAsync(
            connection,
            quotations.Select(quotation => quotation.QuoteId).ToArray(),
            cancellationToken);
        var pageItems = quotations
            .Select(quotation => quotation with
            {
                QuoteNumber = quoteNumbers.GetValueOrDefault(quotation.QuoteId, "")
            })
            .ToArray();
        return new MarineQuoteListPageDto(
            query.Page,
            MarineQuotePageSize,
            totalCount,
            pageItems);
    }

    public async Task<MarineQuoteResponse?> GetQuotationAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(
            StoredProcedureNames.SP_GET_MARINE_QUOTATION_BY_QUOTATION_ID,
            connection)
        {
            CommandType = CommandType.StoredProcedure,
            CommandTimeout = MarineReadCommandTimeoutSeconds
        };
        command.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
        command.Parameters.Add("@quotationId", SqlDbType.BigInt).Value = quotationId;

        IReadOnlyDictionary<string, object?>? row;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            row = await reader.ReadAsync(cancellationToken)
                ? ReadRecord(reader)
                : null;
        }

        if (row is null)
            return null;

        var headerFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Marine_QuoteId", "Marine_Cdate", "Marine_InsuredName", "Marine_Dob",
            "Marine_Address", "Marine_IntermediatryName", "Marine_locationAddress",
            "Marine_InsurerBusiness", "Marine_ModifiedDate", "fk_LoginId", "Marine_Status",
            "Marine_clientType", "Marine_Mobile", "Marine_EmailID", "FK_ClientID",
            "FK_GroupID", "FK_PlantID", "ProductID", "OtherDetail", "FK_LocationID",
            "Marine_Entity", "Marine_Duty", "Marine_Notes"
        };
        var header = row.Where(pair => headerFields.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        header["Marine_QuoteNumber"] = await GetQuoteNumberAsync(
            connection,
            quoteId,
            cancellationToken);
        var details = row.Where(pair => !headerFields.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);

        var locations = await ReadRowsAsync(
            connection,
            """
            SELECT Marine_Location, Marine_Company_Name, Marine_Insured_Name, Address,
                   Marine_Import, Marine_Domestic, Marine_Exports_sales, Marine_Domestic_sales,
                   Marine_Total_Sum_Insured, Marine_Rate, Marine_Premium, Marine_Stamp_Duty,
                   Marine_Total_Premium, Marine_Gross_Premium, Marine_Service_Tax,
                   Marine_Premium_Payable, Marine_Amount
            FROM C358413_imguru.Marine_Insured_Details_Location_Wise
            WHERE Marine_QuoteId = @quoteId AND Marine_QuotationId = @quotationId
            ORDER BY Marine_Location_Wise_ID
            """,
            quoteId,
            quotationId,
            cancellationToken);
        var claims = await ReadRowsAsync(
            connection,
            """
            SELECT Company_Name, Year, Line_of_Business, Premium_paid_till, Claim_Paid,
                   Claim_Outstanding, Incurred_Claims, Claim_experience, Remarks
            FROM C358413_imguru.Marine_Claim_Exp
            WHERE QuoteId = @quoteId AND QuotationId = @quotationId
            ORDER BY Company_Name, Year
            """,
            quoteId,
            quotationId,
            cancellationToken);
        var conditions = await ReadRowsAsync(
            connection,
            """
            SELECT Policy_Type, Condition, Special_Requirements
            FROM dbo.MarineMaster_SpecialConditions_Data
            WHERE Quote_Id = @quoteId AND Quotation_Id = @quotationId
            ORDER BY ID
            """,
            quoteId,
            quotationId,
            cancellationToken);
        var freeformConditionRows = await ReadRowsAsync(
            connection,
            """
            SELECT Special_Conditions, SC_Value
            FROM dbo.EAR_Special_Conditions_Data
            WHERE Above_QuoteID = @quoteId
              AND Above_QuotationID = @quotationId
              AND ModuleName = 'MARINE'
            ORDER BY ID
            """,
            quoteId,
            quotationId,
            cancellationToken);
        var freeformConditions = freeformConditionRows
            .Select(condition => new MarineFreeformConditionDto(
                RecordString(condition, "Special_Conditions"),
                RecordString(condition, "SC_Value")))
            .Where(condition => !string.IsNullOrWhiteSpace(condition.Condition))
            .ToArray();

        return new MarineQuoteResponse(
            quoteId,
            quotationId,
            header,
            details,
            locations,
            claims,
            conditions,
            freeformConditions);
    }

    public async Task<bool> QuotationExistsAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(
            StoredProcedureNames.SP_GET_MARINE_QUOTATION_BY_QUOTATION_ID,
            connection)
        {
            CommandType = CommandType.StoredProcedure,
            CommandTimeout = MarineReadCommandTimeoutSeconds
        };
        command.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
        command.Parameters.Add("@quotationId", SqlDbType.BigInt).Value = quotationId;

        await using var reader = await command.ExecuteReaderAsync(
            CommandBehavior.SingleRow | CommandBehavior.SingleResult,
            cancellationToken);
        return await reader.ReadAsync(cancellationToken);
    }

    public async Task<MarineQuoteResponse?> GetLatestQuotationAsync(
        long quoteId,
        bool status,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(
            StoredProcedureNames.SP_GET_MARINE_QUOTATION_MASTER_BY_QUOTE_ID,
            connection)
        {
            CommandType = CommandType.StoredProcedure
        };
        command.Parameters.Add("@quoteid", SqlDbType.BigInt).Value = quoteId;
        command.Parameters.Add("@Status", SqlDbType.Bit).Value = status;

        long? quotationId = null;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            if (await reader.ReadAsync(cancellationToken))
                quotationId = GetNullableInt64(reader, "Marine_QuotationId");
        }

        return quotationId is > 0
            ? await GetQuotationAsync(quoteId, quotationId.Value, cancellationToken)
            : null;
    }

    // =====================================================================
    //  ADD TO COMPARE PAGE  (insurer responses to the Marine RFQ)
    //  Same tables as the PEEI comparison - the common insurance-company RFQ module (dbo schema):
    //  RFQ_InsuranceCompany_Assignment -> _Response -> _Response_Detail / _Response_Field.
    //  Nothing new is created; only the product filter differs (ProductCode like 'MARINE%').
    //  One entry per insurance company; when several recipients of one company were mailed,
    //  the answered assignment (latest response) is shown.
    // =====================================================================
    private const string RfqProductCodePattern = "MARINE%";

    private sealed class RfqHeadRow
    {
        public long AssignmentId; public int CompanyId; public string Email = ""; public DateTime? SentDate;
        public string AssignmentStatus = ""; public long ResponseId; public string ResponseStatus = "";
        public DateTime? ResponseDate;
    }

    public async Task<IReadOnlyList<MarineRfqCompanyDto>> GetRfqComparisonAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string headSql = """
            SELECT a.AssignmentId, a.Ins_CompanyId, a.RecipientEmail, a.SentDate, a.Status AS AssignmentStatus,
                   r.ResponseId, r.ResponseStatus, r.CreatedDate AS ResponseCreated, r.UpdatedDate AS ResponseUpdated
            FROM dbo.RFQ_InsuranceCompany_Assignment a
            LEFT JOIN dbo.RFQ_InsuranceCompany_Response r ON r.AssignmentId = a.AssignmentId
            WHERE (@Q = 0 OR a.QuoteId = @Q) AND a.QuotationId = @N AND a.ProductCode LIKE @P
            ORDER BY a.Ins_CompanyId, a.SentDate DESC, a.AssignmentId DESC
            """;

        var rows = await RfqQueryAsync(
            connection,
            headSql,
            parameters =>
            {
                parameters.Add("@Q", SqlDbType.BigInt).Value = quoteId;
                parameters.Add("@N", SqlDbType.BigInt).Value = quotationId;
                parameters.Add("@P", SqlDbType.NVarChar, 50).Value = RfqProductCodePattern;
            },
            reader => new RfqHeadRow
            {
                AssignmentId = RfqLong(reader, "AssignmentId"),
                CompanyId = (int)RfqLong(reader, "Ins_CompanyId"),
                Email = RfqString(reader, "RecipientEmail"),
                SentDate = RfqDate(reader, "SentDate"),
                AssignmentStatus = RfqString(reader, "AssignmentStatus"),
                ResponseId = RfqLong(reader, "ResponseId"),
                ResponseStatus = RfqString(reader, "ResponseStatus"),
                ResponseDate = RfqDate(reader, "ResponseUpdated") ?? RfqDate(reader, "ResponseCreated")
            },
            cancellationToken);

        var companies = new List<MarineRfqCompanyDto>();
        foreach (var group in rows.GroupBy(x => x.CompanyId).OrderBy(x => x.Key))
        {
            var best = group.Where(x => x.ResponseId > 0).OrderByDescending(x => x.ResponseDate).FirstOrDefault()
                ?? group.First();
            companies.Add(new MarineRfqCompanyDto
            {
                CompanyId = group.Key,
                AssignmentId = best.AssignmentId,
                ResponseId = best.ResponseId,
                ResponseStatus = best.ResponseId > 0 ? best.ResponseStatus : best.AssignmentStatus,
                SentDate = group.Min(x => x.SentDate),
                ResponseDate = best.ResponseId > 0 ? best.ResponseDate : null,
                RecipientEmails = string.Join(", ", group.Select(x => x.Email)
                    .Where(e => !string.IsNullOrWhiteSpace(e))
                    .Distinct(StringComparer.OrdinalIgnoreCase))
            });
        }

        var responseIds = companies.Where(c => c.ResponseId > 0).Select(c => c.ResponseId).Distinct().ToList();
        if (responseIds.Count == 0)
            return companies;

        var inList = string.Join(",", responseIds.Select((_, index) => "@R" + index));
        void BindIds(SqlParameterCollection parameters)
        {
            for (var index = 0; index < responseIds.Count; index++)
                parameters.Add("@R" + index, SqlDbType.BigInt).Value = responseIds[index];
        }

        var details = await RfqQueryAsync(
            connection,
            $"""
            SELECT ResponseId, SectionCode, ItemKey, ItemDescription, Agreed, Remark
            FROM dbo.RFQ_InsuranceCompany_Response_Detail
            WHERE ResponseId IN ({inList}) ORDER BY ResponseDetailId
            """,
            BindIds,
            reader =>
            {
                var agreed = RfqOrdinal(reader, "Agreed");
                return (ResponseId: RfqLong(reader, "ResponseId"),
                    Item: new MarineRfqDetailDto
                    {
                        SectionCode = RfqString(reader, "SectionCode"),
                        ItemKey = RfqString(reader, "ItemKey"),
                        ItemDescription = RfqString(reader, "ItemDescription"),
                        Agreed = agreed < 0 || reader.IsDBNull(agreed) ? null : Convert.ToBoolean(reader.GetValue(agreed)),
                        Remark = RfqString(reader, "Remark")
                    });
            },
            cancellationToken);

        var fields = await RfqQueryAsync(
            connection,
            $"""
            SELECT ResponseId, FieldCode, FieldValue
            FROM dbo.RFQ_InsuranceCompany_Response_Field WHERE ResponseId IN ({inList})
            """,
            BindIds,
            reader => (ResponseId: RfqLong(reader, "ResponseId"),
                Code: RfqString(reader, "FieldCode").ToUpperInvariant(),
                Value: RfqString(reader, "FieldValue")),
            cancellationToken);

        // The portal saves the Overall Remark on the response record itself (not as a response field).
        // Read whichever "...Remark..." column the response table has, preferring one named "overall".
        var headerRemarks = await RfqQueryAsync(
            connection,
            $"SELECT * FROM dbo.RFQ_InsuranceCompany_Response WHERE ResponseId IN ({inList})",
            BindIds,
            reader =>
            {
                var remark = "";
                for (var pass = 0; pass < 2 && remark == ""; pass++)
                {
                    for (var index = 0; index < reader.FieldCount && remark == ""; index++)
                    {
                        var name = reader.GetName(index);
                        var match = pass == 0
                            ? name.Contains("overall", StringComparison.OrdinalIgnoreCase) &&
                              name.Contains("remark", StringComparison.OrdinalIgnoreCase)
                            : name.Contains("remark", StringComparison.OrdinalIgnoreCase);
                        if (match && !reader.IsDBNull(index))
                            remark = (Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture) ?? "").Trim();
                    }
                }

                return (ResponseId: RfqLong(reader, "ResponseId"), Remark: remark);
            },
            cancellationToken);

        foreach (var company in companies.Where(x => x.ResponseId > 0))
        {
            company.Details = details.Where(d => d.ResponseId == company.ResponseId).Select(d => d.Item).ToList();
            string Field(params string[] codes) =>
                fields.Where(f => f.ResponseId == company.ResponseId && codes.Contains(f.Code))
                    .Select(f => f.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";

            company.PremiumInclGst = Field("PREMIUM_INCL_GST");
            company.Capacity = Field("BAGIC_CAPACITY", "CAPACITY", "YOUR_CAPACITY");
            var fieldRemark = Field("OVERALL_REMARK", "OVERALL_REMARKS");
            if (!string.IsNullOrWhiteSpace(fieldRemark))
                company.OverallRemark = fieldRemark;
            if (string.IsNullOrWhiteSpace(company.OverallRemark))
                company.OverallRemark = headerRemarks.Where(h => h.ResponseId == company.ResponseId)
                    .Select(h => h.Remark).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";
            company.Fields = fields.Where(f => f.ResponseId == company.ResponseId)
                .GroupBy(f => f.Code)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => x.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "",
                    StringComparer.OrdinalIgnoreCase);
        }

        return companies;
    }

    private static async Task<List<T>> RfqQueryAsync<T>(
        SqlConnection connection,
        string sql,
        Action<SqlParameterCollection> bind,
        Func<SqlDataReader, T> map,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = MarineReadCommandTimeoutSeconds };
        bind(command.Parameters);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var list = new List<T>();
        while (await reader.ReadAsync(cancellationToken))
            list.Add(map(reader));
        return list;
    }

    private static int RfqOrdinal(SqlDataReader reader, string name)
    {
        for (var index = 0; index < reader.FieldCount; index++)
            if (string.Equals(reader.GetName(index), name, StringComparison.OrdinalIgnoreCase))
                return index;
        return -1;
    }

    private static string RfqString(SqlDataReader reader, string name)
    {
        var index = RfqOrdinal(reader, name);
        return index < 0 || reader.IsDBNull(index)
            ? ""
            : Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture)!.Trim();
    }

    private static long RfqLong(SqlDataReader reader, string name)
    {
        var index = RfqOrdinal(reader, name);
        return index < 0 || reader.IsDBNull(index)
            ? 0L
            : Convert.ToInt64(reader.GetValue(index), CultureInfo.InvariantCulture);
    }

    private static DateTime? RfqDate(SqlDataReader reader, string name)
    {
        var index = RfqOrdinal(reader, name);
        return index < 0 || reader.IsDBNull(index)
            ? null
            : Convert.ToDateTime(reader.GetValue(index), CultureInfo.InvariantCulture);
    }

    public async Task<bool> DeleteQuoteAsync(
    long quoteId,
    CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        await using (var existsCommand = new SqlCommand(
            """
            SELECT 1
            FROM C358413_imguru.Marine_QuotationHeader_Master
            WHERE Marine_QuoteId = @quoteId AND Marine_Status = 1
            """,
            connection,
            transaction))
        {
            existsCommand.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
            if (await existsCommand.ExecuteScalarAsync(cancellationToken) is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }
        }

        // Same soft delete the legacy list page performed (Marine_Status = 0 on the header).
        await using (var deleteCommand = new SqlCommand(
            StoredProcedureNames.SP_DELETE_MARINE_QUOTATION_HEADER_MASTER,
            connection,
            transaction)
        {
            CommandType = CommandType.StoredProcedure
        })
        {
            deleteCommand.Parameters.Add("@Marine_QuoteId", SqlDbType.BigInt).Value = quoteId;
            deleteCommand.Parameters.Add("@Marine_Status", SqlDbType.Bit).Value = false;
            await deleteCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> MarkSlipGeneratedAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await using var quotationCommand = new SqlCommand(
            """
            UPDATE C358413_imguru.Marine_Quotation_master
            SET Generate_Slip_Status = N'Yes'
            OUTPUT INSERTED.Marine_QuotationId
            WHERE fk_Marine_QuoteId = @quoteId
              AND Marine_QuotationId = @quotationId
            """,
            connection,
            transaction);
        quotationCommand.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
        quotationCommand.Parameters.Add("@quotationId", SqlDbType.BigInt).Value = quotationId;

        var updatedQuotationId = await quotationCommand.ExecuteScalarAsync(cancellationToken);
        var quotationUpdated = updatedQuotationId is not null and not DBNull;
        if (!quotationUpdated)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        await using var placementCommand = new SqlCommand(
            """
            UPDATE C358413_imguru.PlacementSlip_master
            SET ps_isPrint = 1
            WHERE fk_quotationId = @quotationId
              AND ps_productInfo IN (N'Marine', N'ImportSpecific')
            """,
            connection,
            transaction);
        placementCommand.Parameters.Add("@quotationId", SqlDbType.BigInt).Value = quotationId;
        await placementCommand.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<MarineQuoteSaveResponse> SaveQuotationAsync(
        MarineQuoteSaveRequest request,
        long loginId,
        int locationId,
        string companyCode,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        var isUpdate = request.QuoteId.HasValue;
        var quoteId = request.QuoteId ?? await SaveHeaderAsync(
            connection,
            transaction,
            request,
            loginId,
            locationId,
            cancellationToken);
        var quoteNumber = await EnsureQuoteNumberAsync(
            connection,
            transaction,
            quoteId,
            companyCode,
            request.ProductId,
            cancellationToken);

        var quotationId = isUpdate
            ? request.QuotationId!.Value
            : await SaveDetailAsync(
                connection,
                transaction,
                request,
                quoteId,
                locationId,
                cancellationToken);

        if (isUpdate)
        {
            await UpdateHeaderAsync(
                connection,
                transaction,
                request,
                quoteId,
                loginId,
                locationId,
                cancellationToken);
            await UpdateDetailAsync(connection, transaction, request, quoteId, quotationId, locationId, cancellationToken);
            await DeleteRelatedRowsAsync(connection, transaction, quoteId, quotationId, cancellationToken);
        }

        await InsertLocationsAsync(connection, transaction, request, quoteId, quotationId, cancellationToken);
        await InsertClaimsAsync(connection, transaction, request, quoteId, quotationId, cancellationToken);
        await InsertConditionsAsync(connection, transaction, request, quoteId, quotationId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return new MarineQuoteSaveResponse(
            quoteId,
            quotationId,
            quoteNumber,
            isUpdate ? "Quotation updated successfully." : "Quotation saved successfully.");
    }

    private static async Task<string> EnsureQuoteNumberAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quoteId,
        string companyCode,
        int productId,
        CancellationToken cancellationToken)
    {
        await using var existingCommand = new SqlCommand(
            """
            SELECT Marine_QuoteNumber
            FROM C358413_imguru.Marine_QuotationHeader_Master WITH (UPDLOCK, HOLDLOCK)
            WHERE Marine_QuoteId = @quoteId
            """,
            connection,
            transaction);
        existingCommand.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
        var existingNumber = await existingCommand.ExecuteScalarAsync(cancellationToken);
        if (existingNumber is string existing && !string.IsNullOrWhiteSpace(existing))
            return existing;

        var generatedNumber = await GenerateUniqueQuoteNumberAsync(
            connection,
            transaction,
            companyCode,
            productId,
            cancellationToken);
        await using var updateCommand = new SqlCommand(
            """
            UPDATE C358413_imguru.Marine_QuotationHeader_Master
            SET Marine_QuoteNumber = @quoteNumber
            WHERE Marine_QuoteId = @quoteId
              AND (Marine_QuoteNumber IS NULL OR LTRIM(RTRIM(Marine_QuoteNumber)) = N'')
            """,
            connection,
            transaction);
        updateCommand.Parameters.Add("@quoteNumber", SqlDbType.NVarChar, 100).Value = generatedNumber;
        updateCommand.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
        await updateCommand.ExecuteNonQueryAsync(cancellationToken);

        await using var savedCommand = new SqlCommand(
            """
            SELECT Marine_QuoteNumber
            FROM C358413_imguru.Marine_QuotationHeader_Master
            WHERE Marine_QuoteId = @quoteId
            """,
            connection,
            transaction);
        savedCommand.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
        var savedNumber = await savedCommand.ExecuteScalarAsync(cancellationToken);
        if (savedNumber is not string saved || string.IsNullOrWhiteSpace(saved))
            throw new InvalidOperationException("The Marine quote number could not be saved.");

        return saved;
    }

    private static async Task<string> GenerateUniqueQuoteNumberAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string companyCode,
        int productId,
        CancellationToken cancellationToken)
    {
        var normalizedCompanyCode = companyCode.Trim().ToUpperInvariant();
        var productSuffix = productId switch
        {
            15 => "MARINEINLANDOPEN",
            16 => "MARINEEXPORTOPEN",
            17 => "MARINEIMPORTOPEN",
            18 => "MARINEINLANDSPECIFIC",
            19 => "MARINEEXPORTSPECIFIC",
            20 => "MARINEIMPORTSPECIFIC",
            21 => "MARINESTOP",
            _ => throw new ArgumentOutOfRangeException(nameof(productId), "Unsupported Marine product.")
        };
        if (normalizedCompanyCode.Length == 0 || normalizedCompanyCode.Length > 70)
            throw new ArgumentException("The selected company code cannot fit in a Marine quote number.");

        for (var attempt = 0; attempt < 10_000; attempt++)
        {
            var quoteNumber = string.Concat(
                DateTime.Now.Year.ToString(CultureInfo.InvariantCulture),
                "RE",
                normalizedCompanyCode,
                productSuffix,
                RandomNumberGenerator.GetInt32(0, 10_000).ToString("D4", CultureInfo.InvariantCulture));
            await using var command = new SqlCommand(
                """
                SELECT TOP (1) 1
                FROM C358413_imguru.Marine_QuotationHeader_Master WITH (UPDLOCK, HOLDLOCK)
                WHERE Marine_QuoteNumber = @quoteNumber
                """,
                connection,
                transaction);
            command.Parameters.Add("@quoteNumber", SqlDbType.NVarChar, 100).Value = quoteNumber;
            if (await command.ExecuteScalarAsync(cancellationToken) is null)
                return quoteNumber;
        }

        throw new InvalidOperationException(
            "Unable to generate an unused Marine quote number after repeated collisions.");
    }

    private static async Task<string> GetQuoteNumberAsync(
        SqlConnection connection,
        long quoteId,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(
            """
            SELECT Marine_QuoteNumber
            FROM C358413_imguru.Marine_QuotationHeader_Master
            WHERE Marine_QuoteId = @quoteId
            """,
            connection);
        command.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
        return Convert.ToString(
            await command.ExecuteScalarAsync(cancellationToken),
            CultureInfo.InvariantCulture) ?? "";
    }

    private static async Task<IReadOnlyDictionary<long, string>> GetQuoteNumbersAsync(
        SqlConnection connection,
        IReadOnlyList<long> quoteIds,
        CancellationToken cancellationToken)
    {
        if (quoteIds.Count == 0)
            return new Dictionary<long, string>();

        var parameterNames = quoteIds
            .Select((_, index) => $"@quoteId{index}")
            .ToArray();
        await using var command = new SqlCommand(
            $"""
            SELECT Marine_QuoteId, Marine_QuoteNumber
            FROM C358413_imguru.Marine_QuotationHeader_Master
            WHERE Marine_QuoteId IN ({string.Join(", ", parameterNames)})
            """,
            connection);
        for (var index = 0; index < quoteIds.Count; index++)
        {
            command.Parameters.Add(parameterNames[index], SqlDbType.BigInt).Value = quoteIds[index];
        }

        var numbers = new Dictionary<long, string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            numbers[GetInt64(reader, "Marine_QuoteId")] = GetString(reader, "Marine_QuoteNumber");
        }

        return numbers;
    }

    private static async Task<long> SaveHeaderAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        MarineQuoteSaveRequest request,
        long loginId,
        int locationId,
        CancellationToken cancellationToken)
    {
        var values = HeaderValues(request, loginId, locationId);
        await using var command = CreateDerivedProcedureCommand(
            connection,
            transaction,
            StoredProcedureNames.SP_INSERT_MARINE_QUOTATION_HEADER,
            values);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return GetReturnId(command);
    }

    private static async Task UpdateHeaderAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        MarineQuoteSaveRequest request,
        long quoteId,
        long loginId,
        int locationId,
        CancellationToken cancellationToken)
    {
        var values = HeaderValues(request, loginId, locationId);
        values["quoteid"] = quoteId;
        await using var command = CreateDerivedProcedureCommand(
            connection,
            transaction,
            StoredProcedureNames.SP_UPDATE_MARINE_QUOTATION_HEADER,
            values);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<long> SaveDetailAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        MarineQuoteSaveRequest request,
        long quoteId,
        int locationId,
        CancellationToken cancellationToken)
    {
        var values = DetailValues(request, quoteId, locationId);
        values["Renew_Status"] = false;
        values["Renew_Date"] = DBNull.Value;
        await using var command = CreateDerivedProcedureCommand(
            connection,
            transaction,
            StoredProcedureNames.SP_INSERT_MARINE_QUOTATION_DETAIL,
            values);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return GetReturnId(command);
    }

    private static async Task UpdateDetailAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        MarineQuoteSaveRequest request,
        long quoteId,
        long quotationId,
        int locationId,
        CancellationToken cancellationToken)
    {
        var values = DetailValues(request, quoteId, locationId);
        values["QuotationId"] = quotationId;
        await using var command = CreateDerivedProcedureCommand(
            connection,
            transaction,
            StoredProcedureNames.SP_UPDATE_MARINE_QUOTATION_DETAIL,
            values);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static Dictionary<string, object?> HeaderValues(
        MarineQuoteSaveRequest request,
        long loginId,
        int locationId)
        => new(StringComparer.OrdinalIgnoreCase)
        {
            ["Marine_Cdate"] = DateTime.Now,
            ["Marine_Entity"] = request.Entity,
            ["Marine_InsuredName"] = request.InsuredName,
            ["Marine_Dob"] = DateTime.Now,
            ["Marine_Address"] = request.Address,
            ["Marine_IntermediatryName"] = "",
            ["Marine_locationAddress"] = "",
            ["Marine_InsurerBusiness"] = "",
            ["Marine_ModifiedDate"] = DateTime.Now,
            ["fk_LoginId"] = loginId,
            ["Marine_Status"] = true,
            ["Marine_clientType"] = request.ClientType,
            ["Marine_Mobile"] = request.Mobile,
            ["Marine_EmailID"] = request.Email,
            ["FK_ClientID"] = 0L,
            ["FK_GroupID"] = 0L,
            ["FK_PlantID"] = 0L,
            ["ProductID"] = request.ProductId,
            ["OtherDetail"] = "",
            ["FK_LocationID"] = locationId
        };

    private static Dictionary<string, object?> DetailValues(
        MarineQuoteSaveRequest request,
        long quoteId,
        int locationId)
    {
        var clauses = request.ClauseIds.Count == 0
            ? ""
            : string.Join(",", request.ClauseIds) + ",";
        var stopSelections = string.Join(",", request.StopApply.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["fk_Marine_QuoteId"] = quoteId,
            ["Marine_Cdate"] = DateTime.Now,
            ["Marine_previous_policy"] = request.PreviousPolicyNumber,
            ["Marine_policy_period"] = request.PolicyStartDate!.Value.ToDateTime(TimeOnly.MinValue),
            ["Marine_policy_period_too"] = request.PolicyEndDate!.Value.ToDateTime(TimeOnly.MinValue),
            ["Marine_Type_of_policy"] = request.PolicyType,
            ["Marine_Conveyance"] = request.Conveyance,
            ["Marine_Conveyance_Other"] = request.OtherConveyance,
            ["Marine_Details_of_Packing"] = request.PackingDetails,
            ["Marine_Details_of_Paking_Other"] = request.OtherPackingDetails,
            ["Marine_Intermidiate_Storage"] = request.IntermediateStorage,
            ["Marine_Per_Sending_Limit"] = request.LimitPerLocation,
            ["Marine_Mode_of_Transit"] = request.ModeOfTransit,
            ["Marine_Mode_of_Transit_Other"] = request.OtherModeOfTransit,
            ["Marine_MOT_Journey_From"] = request.JourneyFrom,
            ["Marine_MOT_Journey_Too"] = request.JourneyTo,
            ["Marine_Description_of_Commodity"] = request.CommodityDescription,
            ["Marine_Basis_of_Valuation"] = request.BasisOfValuation,
            ["Marine_Basis_of_Valuation_Other"] = request.OtherBasisOfValuation,
            ["Marine_SI_in_INR"] = request.SumInsuredInrBasis,
            ["Marine_SI_in_USD"] = request.SumInsuredUsdBasis,
            ["Marine_SI_in_USD_Amount"] = request.SumInsuredUsd,
            ["Marine_Limit_Per_Location"] = request.LimitPerLocation,
            ["Marine_Per_Bottom_Limit"] = request.PerBottomLimit,
            ["Marine_InsuranceCompany"] = request.InsuranceCompanyId,
            ["Marine_Description"] = request.Description,
            ["Marine_Amount"] = request.SumInsured,
            ["Marine_Total_Sum_Insured"] = request.SumInsured,
            ["Marine_Rate"] = request.Rate,
            ["Marine_Premium"] = request.Premium,
            ["Marine_Stamp_Duty"] = request.StampDuty ? 1L : 0L,
            ["Marine_Total_Premium"] = request.TotalPremium,
            ["Marine_Gross_Premium"] = request.GrossPremium,
            ["Marine_Service_Tax"] = request.TaxAmount,
            ["Marine_Premium_Payable"] = request.PremiumPayable,
            ["Marine_Excess_Rate"] = request.ExcessRate,
            ["Marine_Excess_Premium"] = request.ExcessPremium,
            ["Marine_Clauses"] = clauses,
            ["Marine_Status"] = true,
            ["Marine_STaxPercent"] = request.TaxRate,
            ["Marine_STOPApply"] = stopSelections,
            ["Generate_Slip_Status"] = request.GenerateSlipStatus,
            ["Additional_Insured"] = "",
            ["Hypothecation"] = "",
            ["Occupation_Of_Insured"] = "",
            ["Domestic_Purchase"] = request.DomesticPurchase,
            ["Domestic_Sales"] = request.DomesticSales,
            ["Exports"] = request.Exports,
            ["Imports"] = request.Imports,
            ["CIF_Import"] = request.CifImport,
            ["Stock_Transfer"] = request.StockTransfer,
            ["Carrier_Info"] = request.CarrierInfo,
            ["Basic_Domestic_Valuation"] = request.DomesticValuation,
            ["Basic_Export_Valuation"] = request.ExportValuation,
            ["Basic_IGM_Valuation"] = request.IgmValuation,
            ["Basic_Import_Valuation"] = request.ImportValuation,
            ["Basic_Container_Valuation"] = request.ContainerValuation,
            ["Estimated_Turnover"] = request.EstimatedTurnover,
            ["Excess"] = request.Excess,
            ["Declaration"] = request.Declaration,
            ["Chk_Sales"] = request.CheckSales,
            ["Chk_Purchase"] = request.CheckPurchase,
            ["Chk_Cif"] = request.CheckCif,
            ["Marine_Duty"] = request.Deductibles,
            ["Marine_Notes"] = request.Notes,
            ["FK_LocationID"] = locationId
        };
    }

    private static SqlCommand CreateDerivedProcedureCommand(
        SqlConnection connection,
        SqlTransaction transaction,
        string procedureName,
        IReadOnlyDictionary<string, object?> values)
    {
        var command = new SqlCommand(procedureName, connection, transaction)
        {
            CommandType = CommandType.StoredProcedure
        };
        SqlCommandBuilder.DeriveParameters(command);
        foreach (SqlParameter parameter in command.Parameters)
        {
            if (parameter.Direction == ParameterDirection.ReturnValue)
                continue;

            var key = parameter.ParameterName.TrimStart('@');
            parameter.Value = values.TryGetValue(key, out var value)
                ? value ?? DBNull.Value
                : DBNull.Value;
        }

        return command;
    }

    private static long GetReturnId(SqlCommand command)
    {
        var returnValue = command.Parameters
            .Cast<SqlParameter>()
            .FirstOrDefault(parameter => parameter.Direction == ParameterDirection.ReturnValue);
        var id = returnValue?.Value is null or DBNull ? 0 : Convert.ToInt64(returnValue.Value);
        if (id <= 0)
            throw new InvalidOperationException("The Marine stored procedure did not return a valid ID.");
        return id;
    }

    private static async Task DeleteRelatedRowsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        foreach (var (table, quoteColumn, quotationColumn) in new[]
        {
            ("C358413_imguru.Marine_Insured_Details_Location_Wise", "Marine_QuoteId", "Marine_QuotationId"),
            ("C358413_imguru.Marine_Claim_Exp", "QuoteId", "QuotationId"),
            ("dbo.MarineMaster_SpecialConditions_Data", "Quote_Id", "Quotation_Id")
        })
        {
            await using var command = new SqlCommand(
                $"DELETE FROM {table} WHERE {quoteColumn} = @quoteId AND {quotationColumn} = @quotationId",
                connection,
                transaction);
            command.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
            command.Parameters.Add("@quotationId", SqlDbType.BigInt).Value = quotationId;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task InsertLocationsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        MarineQuoteSaveRequest request,
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        var grandTotalSumInsured = request.Locations.Sum(location =>
            location.Import + location.Domestic + location.ExportSales + location.DomesticSales);
        for (var index = 0; index < request.Locations.Count; index++)
        {
            var location = request.Locations[index];
            var sumInsured = location.Import + location.Domestic + location.ExportSales + location.DomesticSales;
            var share = grandTotalSumInsured > 0 ? sumInsured / grandTotalSumInsured : 0m;
            var premium = decimal.Round(request.Premium * share, 2);
            var totalPremium = decimal.Round(request.TotalPremium * share, 2);
            var gross = decimal.Round(request.GrossPremium * share, 2);
            var tax = decimal.Round(request.TaxAmount * share, 2);
            var payable = decimal.Round(request.PremiumPayable * share, 2);
            await using var command = new SqlCommand(
                """
                INSERT INTO C358413_imguru.Marine_Insured_Details_Location_Wise
                    (Marine_QuotationId, Marine_QuoteId, Marine_Location, Marine_Company_Name,
                     Marine_Insured_Name, Address, Marine_Import, Marine_Domestic,
                     Marine_Exports_sales, Marine_Domestic_sales, Marine_InsuranceCompany,
                     Marine_Total_Sum_Insured, Marine_Rate, Marine_Premium, Marine_Stamp_Duty,
                     Marine_Total_Premium, Marine_Gross_Premium, Marine_Service_Tax,
                     Marine_Premium_Payable, Marine_Excess_Rate, Marine_Excess_Premium,
                     Marine_Amount, Marine_Status)
                VALUES
                    (@quotationId, @quoteId, @locationNo, @company, @insuredName, @address,
                     @import, @domestic, @exportSales, @domesticSales, @insurer,
                     @sumInsured, @rate, @premium, @stamp, @totalPremium, @gross,
                     @tax, @payable, 0, 0, @amount, 1)
                """,
                connection,
                transaction);
            command.Parameters.Add("@quotationId", SqlDbType.BigInt).Value = quotationId;
            command.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
            command.Parameters.Add("@locationNo", SqlDbType.NVarChar, 50).Value = (index + 1).ToString();
            command.Parameters.Add("@company", SqlDbType.NVarChar, 500).Value = location.Company;
            command.Parameters.Add("@insuredName", SqlDbType.NVarChar, -1).Value = request.InsuredName;
            command.Parameters.Add("@address", SqlDbType.NVarChar, -1).Value = request.Address;
            command.Parameters.Add("@import", SqlDbType.Decimal).Value = location.Import;
            command.Parameters.Add("@domestic", SqlDbType.Decimal).Value = location.Domestic;
            command.Parameters.Add("@exportSales", SqlDbType.Decimal).Value = location.ExportSales;
            command.Parameters.Add("@domesticSales", SqlDbType.Decimal).Value = location.DomesticSales;
            command.Parameters.Add("@insurer", SqlDbType.BigInt).Value = request.InsuranceCompanyId;
            command.Parameters.Add("@sumInsured", SqlDbType.Decimal).Value = sumInsured;
            command.Parameters.Add("@rate", SqlDbType.Decimal).Value = request.Rate;
            command.Parameters.Add("@premium", SqlDbType.Decimal).Value = premium;
            command.Parameters.Add("@stamp", SqlDbType.BigInt).Value = request.StampDuty ? 1L : 0L;
            command.Parameters.Add("@totalPremium", SqlDbType.Decimal).Value = totalPremium;
            command.Parameters.Add("@gross", SqlDbType.Decimal).Value = gross;
            command.Parameters.Add("@tax", SqlDbType.Decimal).Value = tax;
            command.Parameters.Add("@payable", SqlDbType.Decimal).Value = payable;
            command.Parameters.Add("@amount", SqlDbType.Decimal).Value = sumInsured;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task InsertClaimsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        MarineQuoteSaveRequest request,
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        foreach (var claim in request.Claims)
        {
            await using var command = new SqlCommand(
                """
                INSERT INTO C358413_imguru.Marine_Claim_Exp
                    (QuotationId, QuoteId, Company_Name, Year, Line_of_Business,
                     Premium_paid_till, Claim_Paid, Claim_Outstanding, Incurred_Claims,
                     Claim_experience, Remarks)
                VALUES
                    (@quotationId, @quoteId, @company, @year, @lineOfBusiness,
                     @premium, @claimPaid, @outstanding, @incurred, @experience, @remarks)
                """,
                connection,
                transaction);
            command.Parameters.Add("@quotationId", SqlDbType.BigInt).Value = quotationId;
            command.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
            command.Parameters.Add("@company", SqlDbType.NVarChar, 500).Value = claim.Company;
            command.Parameters.Add("@year", SqlDbType.NVarChar, 50).Value = claim.Year;
            command.Parameters.Add("@lineOfBusiness", SqlDbType.NVarChar, -1).Value = claim.LineOfBusiness;
            command.Parameters.Add("@premium", SqlDbType.Decimal).Value = claim.Premium;
            command.Parameters.Add("@claimPaid", SqlDbType.Decimal).Value = claim.ClaimPaid;
            command.Parameters.Add("@outstanding", SqlDbType.Decimal).Value = claim.ClaimOutstanding;
            command.Parameters.Add("@incurred", SqlDbType.Decimal).Value = claim.Incurred;
            command.Parameters.Add("@experience", SqlDbType.Decimal).Value = claim.ClaimExperience;
            command.Parameters.Add("@remarks", SqlDbType.NVarChar, -1).Value = claim.Remarks;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task InsertConditionsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        MarineQuoteSaveRequest request,
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        foreach (var condition in request.SpecialConditions)
        {
            await using var command = new SqlCommand(
                """
                INSERT INTO dbo.MarineMaster_SpecialConditions_Data
                    (Quote_Id, Quotation_Id, Policy_Type, Condition, Special_Requirements)
                VALUES
                    (@quoteId, @quotationId, @policyType, @condition, @requirements)
                """,
                connection,
                transaction);
            command.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
            command.Parameters.Add("@quotationId", SqlDbType.BigInt).Value = quotationId;
            command.Parameters.Add("@policyType", SqlDbType.NVarChar, 50).Value = condition.Id.ToString();
            command.Parameters.Add("@condition", SqlDbType.NVarChar, -1).Value = condition.Condition;
            command.Parameters.Add("@requirements", SqlDbType.NVarChar, -1).Value = condition.SpecialRequirement;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ReadRowsAsync(
        SqlConnection connection,
        string query,
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(query, connection)
        {
            CommandTimeout = MarineReadCommandTimeoutSeconds
        };
        command.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
        command.Parameters.Add("@quotationId", SqlDbType.BigInt).Value = quotationId;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        while (await reader.ReadAsync(cancellationToken))
            rows.Add(ReadRecord(reader));
        return rows;
    }

    private static IReadOnlyDictionary<string, object?> ReadRecord(SqlDataReader reader)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < reader.FieldCount; index++)
            values[reader.GetName(index)] = reader.IsDBNull(index) ? null : reader.GetValue(index);
        return values;
    }

    private static string RecordString(
        IReadOnlyDictionary<string, object?> record,
        string fieldName)
        => record.TryGetValue(fieldName, out var value)
            ? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? ""
            : "";

    private static long GetInt64(IDataRecord reader, string columnName)
        => GetNullableInt64(reader, columnName) ?? 0;

    private static long? GetNullableInt64(IDataRecord reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : Convert.ToInt64(reader.GetValue(ordinal));
    }

    private static int? GetNullableInt32(IDataRecord reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : Convert.ToInt32(reader.GetValue(ordinal));
    }

    private static decimal GetDecimal(IDataRecord reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? 0 : Convert.ToDecimal(reader.GetValue(ordinal));
    }

    private static bool GetBoolean(IDataRecord reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return !reader.IsDBNull(ordinal) && Convert.ToBoolean(reader.GetValue(ordinal));
    }

    private static string GetString(IDataRecord reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? "" : Convert.ToString(reader.GetValue(ordinal)) ?? "";
    }

    private static DateTimeOffset? GetDateTimeOffset(IDataRecord reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        if (reader.IsDBNull(ordinal))
            return null;

        var dateTime = Convert.ToDateTime(reader.GetValue(ordinal));
        return new DateTimeOffset(DateTime.SpecifyKind(dateTime, DateTimeKind.Local));
    }
}