using ArronInsurance.Api.DTOs.InsuranceCompanyRfq;
using Microsoft.Data.SqlClient;
using System.Data;

namespace ArronInsurance.Api.Repositories;

public sealed class InsuranceCompanyQueryRepository : IInsuranceCompanyQueryRepository
{
    private readonly string _connectionString;

    public InsuranceCompanyQueryRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException(
                "InsuranceDb connection string is not configured.");
    }

    public async Task<long> CreateQueryAsync(
        long responseId,
        InsuranceCompanyQueryCreateRequest request,
        int loginId,
        CancellationToken cancellationToken = default)
    {
        ValidateLoginAndResponse(responseId, loginId);

        if (request == null)
            throw new ArgumentException("Request data is required.");

        var subject = request.Subject?.Trim() ?? "";
        var message = request.Message?.Trim() ?? "";

        if (subject.Length == 0)
            throw new ArgumentException("Query subject is required.");
        if (subject.Length > 250)
            throw new ArgumentException("Query subject cannot exceed 250 characters.");
        ValidateMessage(message);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction =
            (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            // A query can only be raised by a mapped insurance-company user
            // against an already submitted response.
            const string verifySql = """
                SELECT
                    A.AssignmentId,
                    A.ProductCode,
                    A.SentByLoginId
                FROM dbo.RFQ_InsuranceCompany_Response R
                INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
                    ON A.AssignmentId = R.AssignmentId
                INNER JOIN dbo.Insurance_Company_Login_Mapping M
                    ON M.Ins_CompanyId = A.Ins_CompanyId
                WHERE R.ResponseId = @ResponseId
                  AND R.ResponseStatus = 'Submitted'
                  AND UPPER(LTRIM(RTRIM(R.ProductCode))) =
                      UPPER(LTRIM(RTRIM(A.ProductCode)))
                  AND M.LoginId = @LoginId;
                """;

            long assignmentId;
            string productCode;
            int originalSenderLoginId;

            await using (var command = new SqlCommand(verifySql, connection, transaction))
            {
                command.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
                command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

                await using var reader =
                    await command.ExecuteReaderAsync(cancellationToken);

                if (!await reader.ReadAsync(cancellationToken))
                    throw new UnauthorizedAccessException(
                        "Only the assigned insurance company can raise a query against its submitted response.");

                assignmentId = Convert.ToInt64(reader["AssignmentId"]);
                productCode = Convert.ToString(reader["ProductCode"])?.Trim() ?? "";
                originalSenderLoginId = Convert.ToInt32(reader["SentByLoginId"]);
            }

            if (string.IsNullOrWhiteSpace(productCode))
                throw new InvalidOperationException("ProductCode is missing for this RFQ assignment.");

            const string insertQuerySql = """
                INSERT INTO dbo.RFQ_InsuranceCompany_Query
                (
                    AssignmentId, ResponseId, ProductCode,
                    Subject, Status, CreatedByLoginId, CreatedByType
                )
                VALUES
                (
                    @AssignmentId, @ResponseId, @ProductCode,
                    @Subject, 'Open', @LoginId, 'InsuranceCompany'
                );

                SELECT CAST(SCOPE_IDENTITY() AS BIGINT);
                """;

            long queryId;
            await using (var command = new SqlCommand(insertQuerySql, connection, transaction))
            {
                command.Parameters.Add("@AssignmentId", SqlDbType.BigInt).Value = assignmentId;
                command.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
                command.Parameters.Add("@ProductCode", SqlDbType.NVarChar, 20).Value = productCode;
                command.Parameters.Add("@Subject", SqlDbType.NVarChar, 250).Value = subject;
                command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

                queryId = Convert.ToInt64(
                    await command.ExecuteScalarAsync(cancellationToken));
            }

            await InsertMessageAsync(
                connection, transaction, queryId, loginId,
                "InsuranceCompany", message, cancellationToken);

            if (originalSenderLoginId > 0)
            {
                await InsertNotificationAsync(
                    connection, transaction, originalSenderLoginId, responseId,
                    "Insurance Company Query Received",
                    $"An insurance company has raised a query for {productCode}: {subject}",
                    cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return queryId;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<IReadOnlyList<InsuranceCompanyQueryDto>> GetQueriesAsync(
        long responseId,
        int loginId,
        CancellationToken cancellationToken = default)
    {
        ValidateLoginAndResponse(responseId, loginId);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string accessSql = """
            SELECT COUNT(1)
            FROM dbo.RFQ_InsuranceCompany_Response R
            INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
                ON A.AssignmentId = R.AssignmentId
            WHERE R.ResponseId = @ResponseId
              AND UPPER(LTRIM(RTRIM(R.ProductCode))) =
                  UPPER(LTRIM(RTRIM(A.ProductCode)))
              AND
              (
                  A.SentByLoginId = @LoginId
                  OR EXISTS
                  (
                      SELECT 1
                      FROM dbo.Insurance_Company_Login_Mapping M
                      WHERE M.Ins_CompanyId = A.Ins_CompanyId
                        AND M.LoginId = @LoginId
                  )
              );
            """;

        await using (var command = new SqlCommand(accessSql, connection))
        {
            command.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
            command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

            var allowed = Convert.ToInt32(
                await command.ExecuteScalarAsync(cancellationToken));

            if (allowed == 0)
                throw new UnauthorizedAccessException(
                    "You are not authorized to view queries for this RFQ response.");
        }

        var queries = new List<InsuranceCompanyQueryDto>();

        const string sql = """
            SELECT
                QueryId, AssignmentId, ResponseId, ProductCode,
                Subject, Status, CreatedByLoginId, CreatedByType, CreatedDate
            FROM dbo.RFQ_InsuranceCompany_Query
            WHERE ResponseId = @ResponseId
            ORDER BY CreatedDate DESC, QueryId DESC;
            """;

        await using (var command = new SqlCommand(sql, connection))
        {
            command.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                queries.Add(new InsuranceCompanyQueryDto
                {
                    QueryId = Convert.ToInt64(reader["QueryId"]),
                    AssignmentId = Convert.ToInt64(reader["AssignmentId"]),
                    ResponseId = Convert.ToInt64(reader["ResponseId"]),
                    ProductCode = Convert.ToString(reader["ProductCode"]) ?? "",
                    Subject = Convert.ToString(reader["Subject"]) ?? "",
                    Status = Convert.ToString(reader["Status"]) ?? "",
                    CreatedByLoginId = Convert.ToInt32(reader["CreatedByLoginId"]),
                    CreatedByType = Convert.ToString(reader["CreatedByType"]) ?? "",
                    CreatedDate = Convert.ToDateTime(reader["CreatedDate"])
                });
            }
        }

        if (queries.Count == 0)
            return queries;

        const string messagesSql = """
            SELECT MessageId, QueryId, SenderLoginId, SenderType, Message, CreatedDate
            FROM dbo.RFQ_InsuranceCompany_Query_Message
            WHERE QueryId = @QueryId
            ORDER BY CreatedDate, MessageId;
            """;

        foreach (var query in queries)
        {
            await using var command = new SqlCommand(messagesSql, connection);
            command.Parameters.Add("@QueryId", SqlDbType.BigInt).Value = query.QueryId;

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                query.Messages.Add(new InsuranceCompanyQueryMessageDto
                {
                    MessageId = Convert.ToInt64(reader["MessageId"]),
                    QueryId = Convert.ToInt64(reader["QueryId"]),
                    SenderLoginId = Convert.ToInt32(reader["SenderLoginId"]),
                    SenderType = Convert.ToString(reader["SenderType"]) ?? "",
                    Message = Convert.ToString(reader["Message"]) ?? "",
                    CreatedDate = Convert.ToDateTime(reader["CreatedDate"])
                });
            }
        }

        return queries;
    }

    public async Task<bool> ReplyAsync(
        long queryId,
        InsuranceCompanyQueryReplyRequest request,
        int loginId,
        CancellationToken cancellationToken = default)
    {
        if (queryId <= 0 || loginId <= 0)
            throw new ArgumentException("Invalid QueryId or LoginId.");
        if (request == null)
            throw new ArgumentException("Request data is required.");

        var message = request.Message?.Trim() ?? "";
        ValidateMessage(message);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction =
            (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            // Lock the query row while checking authorization and writing the reply.
            const string verifySql = """
                SELECT
                    Q.ResponseId,
                    A.SentByLoginId,
                    A.Ins_CompanyId,
                    CASE
                        WHEN A.SentByLoginId = @LoginId THEN 'Arron'
                        WHEN EXISTS
                        (
                            SELECT 1
                            FROM dbo.Insurance_Company_Login_Mapping M
                            WHERE M.Ins_CompanyId = A.Ins_CompanyId
                              AND M.LoginId = @LoginId
                        ) THEN 'InsuranceCompany'
                        ELSE ''
                    END AS SenderType
                FROM dbo.RFQ_InsuranceCompany_Query Q WITH (UPDLOCK, HOLDLOCK)
                INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
                    ON A.AssignmentId = Q.AssignmentId
                WHERE Q.QueryId = @QueryId
                  AND UPPER(LTRIM(RTRIM(Q.ProductCode))) =
                      UPPER(LTRIM(RTRIM(A.ProductCode)))
                  AND Q.Status <> 'Closed';
                """;

            long responseId;
            int originalSenderLoginId;
            int insuranceCompanyId;
            string senderType;

            await using (var command = new SqlCommand(verifySql, connection, transaction))
            {
                command.Parameters.Add("@QueryId", SqlDbType.BigInt).Value = queryId;
                command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                if (!await reader.ReadAsync(cancellationToken))
                    throw new ArgumentException("Query was not found or is already closed.");

                senderType = Convert.ToString(reader["SenderType"]) ?? "";
                if (senderType.Length == 0)
                    throw new UnauthorizedAccessException("You are not authorized to reply to this query.");

                responseId = Convert.ToInt64(reader["ResponseId"]);
                originalSenderLoginId = Convert.ToInt32(reader["SentByLoginId"]);
                insuranceCompanyId = Convert.ToInt32(reader["Ins_CompanyId"]);
            }

            await InsertMessageAsync(
                connection, transaction, queryId, loginId,
                senderType, message, cancellationToken);

            const string updateStatusSql = """
                UPDATE dbo.RFQ_InsuranceCompany_Query
                SET Status = @Status,
                    UpdatedDate = SYSUTCDATETIME()
                WHERE QueryId = @QueryId;
                """;

            await using (var command = new SqlCommand(updateStatusSql, connection, transaction))
            {
                command.Parameters.Add("@QueryId", SqlDbType.BigInt).Value = queryId;
                command.Parameters.Add("@Status", SqlDbType.NVarChar, 20)
                    .Value = senderType == "Arron" ? "Replied" : "Open";
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            if (senderType == "Arron")
            {
                // Notify all mapped logins of the assigned insurance company.
                const string recipientsSql = """
                    SELECT DISTINCT LoginId
                    FROM dbo.Insurance_Company_Login_Mapping
                    WHERE Ins_CompanyId = @InsCompanyId;
                    """;

                var recipients = new List<int>();
                await using (var command = new SqlCommand(recipientsSql, connection, transaction))
                {
                    command.Parameters.Add("@InsCompanyId", SqlDbType.Int).Value = insuranceCompanyId;
                    await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                    while (await reader.ReadAsync(cancellationToken))
                        recipients.Add(Convert.ToInt32(reader["LoginId"]));
                }

                foreach (var recipientId in recipients)
                {
                    await InsertNotificationAsync(
                        connection, transaction, recipientId, responseId,
                        "Query Reply Received",
                        "Arron has replied to your insurance company query.",
                        cancellationToken);
                }
            }
            else if (originalSenderLoginId > 0)
            {
                await InsertNotificationAsync(
                    connection, transaction, originalSenderLoginId, responseId,
                    "Query Reply Received",
                    "The insurance company has replied to your query.",
                    cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static void ValidateLoginAndResponse(long responseId, int loginId)
    {
        if (responseId <= 0 || loginId <= 0)
            throw new ArgumentException("Invalid ResponseId or LoginId.");
    }

    private static void ValidateMessage(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            throw new ArgumentException("Message is required.");
        if (message.Length > 4000)
            throw new ArgumentException("Message cannot exceed 4000 characters.");
    }

    private static async Task InsertMessageAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long queryId,
        int loginId,
        string senderType,
        string message,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO dbo.RFQ_InsuranceCompany_Query_Message
                (QueryId, SenderLoginId, SenderType, Message)
            VALUES
                (@QueryId, @LoginId, @SenderType, @Message);
            """;

        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.Add("@QueryId", SqlDbType.BigInt).Value = queryId;
        command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;
        command.Parameters.Add("@SenderType", SqlDbType.NVarChar, 20).Value = senderType;
        command.Parameters.Add("@Message", SqlDbType.NVarChar, 4000).Value = message;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertNotificationAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int recipientLoginId,
        long responseId,
        string title,
        string message,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO dbo.Portal_Notification
            (
                RecipientLoginId, ResponseId,
                NotificationTitle, NotificationMessage
            )
            VALUES
            (
                @RecipientLoginId, @ResponseId,
                @Title, @Message
            );
            """;

        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.Add("@RecipientLoginId", SqlDbType.Int).Value = recipientLoginId;
        command.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
        command.Parameters.Add("@Title", SqlDbType.NVarChar, 200).Value = title;
        command.Parameters.Add("@Message", SqlDbType.NVarChar, 1000).Value = message;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }



    public async Task<bool> CloseQueryAsync(
        long queryId,
        int loginId,
        CancellationToken cancellationToken = default)
    {
        if (queryId <= 0 || loginId <= 0)
            throw new ArgumentException("Invalid QueryId or LoginId.");

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction =
            (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            // Authorization is restricted to the original Arron sender.
            // The update is atomic and cannot close another user's query.
            const string sql = """
                UPDATE Q
                SET Q.Status = 'Closed',
                    Q.UpdatedDate = SYSUTCDATETIME()
                FROM dbo.RFQ_InsuranceCompany_Query Q
                INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
                    ON A.AssignmentId = Q.AssignmentId
                WHERE Q.QueryId = @QueryId
                  AND A.SentByLoginId = @LoginId
                  AND Q.Status <> 'Closed';

                SELECT @@ROWCOUNT;
                """;

            int affected;
            await using (var command = new SqlCommand(sql, connection, transaction))
            {
                command.Parameters.Add("@QueryId", SqlDbType.BigInt).Value = queryId;
                command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;
                affected = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
            }

            if (affected == 0)
            {
                // Distinguish an unauthorized attempt from a missing/already-closed query.
                const string ownershipSql = """
                    SELECT COUNT(1)
                    FROM dbo.RFQ_InsuranceCompany_Query Q
                    INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
                        ON A.AssignmentId = Q.AssignmentId
                    WHERE Q.QueryId = @QueryId
                      AND A.SentByLoginId = @LoginId;
                    """;

                await using var command = new SqlCommand(ownershipSql, connection, transaction);
                command.Parameters.Add("@QueryId", SqlDbType.BigInt).Value = queryId;
                command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;
                var isOwner = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));

                if (isOwner == 0)
                    throw new UnauthorizedAccessException(
                        "Only the original Arron RFQ sender can close this query.");
            }

            await transaction.CommitAsync(cancellationToken);
            return affected > 0;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }


    public async Task<IReadOnlyList<QueryManagementListDto>> GetMyOpenQueriesAsync(
        int loginId,
        CancellationToken cancellationToken = default)
    {
        if (loginId <= 0)
            throw new ArgumentException("Invalid LoginId.");

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string sql = """
        SELECT
            Q.QueryId,
            Q.AssignmentId,
            Q.ResponseId,
            Q.ProductCode,
            Q.Subject,
            Q.Status,
            Q.CreatedByLoginId,
            Q.CreatedByType,
            Q.CreatedDate,

            COALESCE(NULLIF(R.QuoteId, 0), NULLIF(A.QuoteId, 0), 0) AS QuoteId,
            COALESCE(NULLIF(R.QuotationId, 0), NULLIF(A.QuotationId, 0), 0) AS QuotationId,

            CASE UPPER(LTRIM(RTRIM(A.ProductCode)))

                WHEN 'IAR' THEN
                    (SELECT TOP 1 I.UniqueNumber
                     FROM C358413_imguru.IAR_QuotationHeader_Master I
                     WHERE I.IAR_QuoteId = A.QuoteId)

                WHEN 'SAT' THEN
                    (SELECT TOP 1 S.QuoteNumber
                     FROM C358413_imguru.SAT_Quotation_Master S
                     WHERE S.QuotationId = A.QuotationId)

                WHEN 'CGL' THEN
                    (SELECT TOP 1 C.QuoteNumber
                     FROM C358413_imguru.CGL_Quotation_Header_Master C
                     WHERE C.CGL_QuoteId = A.QuoteId)

                WHEN 'EAR' THEN
                    (SELECT TOP 1 E.UniqueNumber
                     FROM C358413_imguru.Engineering_Above_Risk_Desc_Header_Master E
                     WHERE E.PK_Above_QuoteID = A.QuoteId)

                WHEN 'ENGINEERING' THEN
                    (SELECT TOP 1 E.UniqueNumber
                     FROM C358413_imguru.Engineering_Above_Risk_Desc_Header_Master E
                     WHERE E.PK_Above_QuoteID = A.QuoteId)

                WHEN 'PEEI' THEN
                    (SELECT TOP 1 P.QuoteNumber
                     FROM C358413_imguru.PEEI_QuotationHeader_Master P
                     WHERE P.PEEI_QuoteId = A.QuoteId)

                WHEN 'CRIME' THEN
                    (SELECT TOP 1 CR.QuoteNumber
                     FROM C358413_imguru.Crime_QuotationHeader_Master CR
                     WHERE CR.Crime_QuoteId = A.QuoteId)

                WHEN 'MARINE' THEN
                    (SELECT TOP 1 M.Marine_QuoteNumber
                     FROM C358413_imguru.Marine_QuotationHeader_Master M
                     WHERE M.Marine_QuoteId = A.QuoteId)

                WHEN 'ALLRISK' THEN
                    (SELECT TOP 1 AR.AllRisk_QuoteNumber
                     FROM C358413_imguru.All_Risk_Desc_Detail_Header_Master AR
                     WHERE AR.PK_QuoteID = A.QuoteId)

                ELSE ''
            END AS RfqNumber,

            A.Ins_CompanyId AS InsuranceCompanyId,

            COALESCE(
                NULLIF(IC.CompanyName, ''),
                NULLIF(IC.CompanyShortName, ''),
                'Insurance Company'
            ) AS InsuranceCompanyName

        FROM dbo.RFQ_InsuranceCompany_Query Q

        INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
            ON A.AssignmentId = Q.AssignmentId

        LEFT JOIN dbo.RFQ_InsuranceCompany_Response R
            ON R.ResponseId = Q.ResponseId
            AND R.AssignmentId = Q.AssignmentId

        LEFT JOIN C358413_imguru.Insurance_Company_Master_New IC
            ON IC.PK_CompanyID = A.Ins_CompanyId

        WHERE A.SentByLoginId = @LoginId
          AND UPPER(LTRIM(RTRIM(Q.Status))) <> 'CLOSED'

        ORDER BY
            CASE
                WHEN UPPER(LTRIM(RTRIM(Q.Status))) = 'OPEN' THEN 0
                ELSE 1
            END,
            Q.CreatedDate DESC,
            Q.QueryId DESC;
        """;

        var queries = new List<QueryManagementListDto>();

        await using var command = new SqlCommand(sql, connection);

        command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            queries.Add(new QueryManagementListDto
            {
                QueryId = Convert.ToInt64(reader["QueryId"]),
                AssignmentId = Convert.ToInt64(reader["AssignmentId"]),
                ResponseId = Convert.ToInt64(reader["ResponseId"]),

                ProductCode = Convert.ToString(reader["ProductCode"]) ?? "",
                Subject = Convert.ToString(reader["Subject"]) ?? "",
                Status = Convert.ToString(reader["Status"]) ?? "",

                CreatedByLoginId = Convert.ToInt32(reader["CreatedByLoginId"]),
                CreatedByType = Convert.ToString(reader["CreatedByType"]) ?? "",
                CreatedDate = Convert.ToDateTime(reader["CreatedDate"]),

                QuoteId = Convert.ToInt64(reader["QuoteId"]),
                QuotationId = Convert.ToInt64(reader["QuotationId"]),

                RfqNumber = reader["RfqNumber"] == DBNull.Value
                    ? ""
                    : Convert.ToString(reader["RfqNumber"]) ?? "",

                InsuranceCompanyId = Convert.ToInt32(reader["InsuranceCompanyId"]),
                InsuranceCompanyName =
                    Convert.ToString(reader["InsuranceCompanyName"]) ?? ""
            });
        }

        return queries;
    }


    public async Task<IReadOnlyList<QueryManagementListDto>> GetMyOpenQueriesAsyncOLD(
    int loginId,
    CancellationToken cancellationToken = default)
    {
        if (loginId <= 0)
            throw new ArgumentException("Invalid LoginId.");

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string sql = """
        SELECT
            Q.QueryId,
            Q.AssignmentId,
            Q.ResponseId,
            Q.ProductCode,
            Q.Subject,
            Q.Status,
            Q.CreatedByLoginId,
            Q.CreatedByType,
            Q.CreatedDate,

            COALESCE(NULLIF(R.QuoteId, 0), NULLIF(A.QuoteId, 0), 0) AS QuoteId,
            COALESCE(NULLIF(R.QuotationId, 0), NULLIF(A.QuotationId, 0), 0) AS QuotationId,


            A.Ins_CompanyId AS InsuranceCompanyId,

            COALESCE(
                NULLIF(IC.CompanyName, ''),
                NULLIF(IC.CompanyShortName, ''),
                'Insurance Company'
            ) AS InsuranceCompanyName

        FROM dbo.RFQ_InsuranceCompany_Query Q

        INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
            ON A.AssignmentId = Q.AssignmentId

        LEFT JOIN dbo.RFQ_InsuranceCompany_Response R
            ON R.ResponseId = Q.ResponseId
            AND R.AssignmentId = Q.AssignmentId

        LEFT JOIN C358413_imguru.Insurance_Company_Master_New IC
            ON IC.PK_CompanyID = A.Ins_CompanyId

        WHERE A.SentByLoginId = @LoginId
          AND UPPER(LTRIM(RTRIM(Q.Status))) <> 'CLOSED'

        ORDER BY
            CASE
                WHEN UPPER(LTRIM(RTRIM(Q.Status))) = 'OPEN' THEN 0
                ELSE 1
            END,
            Q.CreatedDate DESC,
            Q.QueryId DESC;
        """;

        var queries = new List<QueryManagementListDto>();

        await using var command = new SqlCommand(sql, connection);

        command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            queries.Add(new QueryManagementListDto
            {
                QueryId = Convert.ToInt64(reader["QueryId"]),
                AssignmentId = Convert.ToInt64(reader["AssignmentId"]),
                ResponseId = Convert.ToInt64(reader["ResponseId"]),

                ProductCode = Convert.ToString(reader["ProductCode"]) ?? "",
                Subject = Convert.ToString(reader["Subject"]) ?? "",
                Status = Convert.ToString(reader["Status"]) ?? "",

                CreatedByLoginId = Convert.ToInt32(reader["CreatedByLoginId"]),
                CreatedByType = Convert.ToString(reader["CreatedByType"]) ?? "",
                CreatedDate = Convert.ToDateTime(reader["CreatedDate"]),

                QuoteId = Convert.ToInt64(reader["QuoteId"]),
                QuotationId = Convert.ToInt64(reader["QuotationId"]),

                InsuranceCompanyId = Convert.ToInt32(reader["InsuranceCompanyId"]),
                InsuranceCompanyName =
                    Convert.ToString(reader["InsuranceCompanyName"]) ?? ""
            });
        }

        return queries;
    }



}


