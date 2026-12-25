using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.DTOs.InsuranceCompanyRfq;
using Microsoft.Data.SqlClient;
using System.Data;
using System.Net;
using System.Net.Mail;
namespace ArronInsurance.Api.Repositories;

public sealed class InsuranceCompanyQueryRepository : IInsuranceCompanyQueryRepository
{
    private readonly string _connectionString;
    private readonly IConfiguration _configuration;
    private readonly ILogger<InsuranceCompanyQueryRepository> _logger;
    public InsuranceCompanyQueryRepository(
     IConfiguration configuration,
     ILogger<InsuranceCompanyQueryRepository> logger)
    {
        _configuration = configuration;
        _logger = logger;

        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException(
                "InsuranceDb connection string is not configured.");
    }

    public async Task<(long QueryId, long MessageId)> CreateQueryAsync(
    //public async Task<long> CreateQueryAsync(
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

            //const string insertQuerySql = """
            //    INSERT INTO dbo.RFQ_InsuranceCompany_Query
            //    (
            //        AssignmentId, ResponseId, ProductCode,
            //        Subject, Status, CreatedByLoginId, CreatedByType
            //    )
            //    VALUES
            //    (
            //        @AssignmentId, @ResponseId, @ProductCode,
            //        @Subject, 'Open', @LoginId, 'InsuranceCompany'
            //    );

            //    SELECT CAST(SCOPE_IDENTITY() AS BIGINT);
            //    """;

            //long queryId;
            //await using (var command = new SqlCommand(insertQuerySql, connection, transaction))
            //{
            //    command.Parameters.Add("@AssignmentId", SqlDbType.BigInt).Value = assignmentId;
            //    command.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
            //    command.Parameters.Add("@ProductCode", SqlDbType.NVarChar, 20).Value = productCode;
            //    command.Parameters.Add("@Subject", SqlDbType.NVarChar, 250).Value = subject;
            //    command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

            //    queryId = Convert.ToInt64(
            //        await command.ExecuteScalarAsync(cancellationToken));
            //}

            long queryId;

            // Check whether an active conversation already exists
            const string existingQuerySql = """
    SELECT TOP (1) QueryId
    FROM dbo.RFQ_InsuranceCompany_Query WITH (UPDLOCK, HOLDLOCK)
    WHERE AssignmentId = @AssignmentId
      AND ResponseId = @ResponseId
      AND Status <> 'Closed'
    ORDER BY CreatedDate DESC, QueryId DESC;
    """;

            await using (var command = new SqlCommand(existingQuerySql, connection, transaction))
            {
                command.Parameters.Add("@AssignmentId", SqlDbType.BigInt).Value = assignmentId;
                command.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;

                var existingQueryId = await command.ExecuteScalarAsync(cancellationToken);

                if (existingQueryId != null && existingQueryId != DBNull.Value)
                {
                    // Reuse existing conversation
                    queryId = Convert.ToInt64(existingQueryId);

                    const string updateQuerySql = """
            UPDATE dbo.RFQ_InsuranceCompany_Query
            SET Status = 'Open',
                UpdatedDate = SYSUTCDATETIME()
            WHERE QueryId = @QueryId;
            """;

                    await using var updateCommand =
                        new SqlCommand(updateQuerySql, connection, transaction);

                    updateCommand.Parameters.Add("@QueryId", SqlDbType.BigInt).Value = queryId;

                    await updateCommand.ExecuteNonQueryAsync(cancellationToken);
                }
                else
                {
                    // Create a new conversation only when no active conversation exists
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

                    await using var insertCommand =
                        new SqlCommand(insertQuerySql, connection, transaction);

                    insertCommand.Parameters.Add("@AssignmentId", SqlDbType.BigInt).Value = assignmentId;
                    insertCommand.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
                    insertCommand.Parameters.Add("@ProductCode", SqlDbType.NVarChar, 20).Value = productCode;
                    insertCommand.Parameters.Add("@Subject", SqlDbType.NVarChar, 250).Value = subject;
                    insertCommand.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

                    queryId = Convert.ToInt64(
                        await insertCommand.ExecuteScalarAsync(cancellationToken));
                }
            }
            var messageId = await InsertMessageAsync(
    connection, transaction, queryId, loginId,
    "InsuranceCompany", message, cancellationToken);
            //await InsertMessageAsync(
            //    connection, transaction, queryId, loginId,
            //    "InsuranceCompany", message, cancellationToken);

            if (originalSenderLoginId > 0)
            {
                await InsertNotificationAsync(
                    connection, transaction, originalSenderLoginId, responseId,
                    "Insurance Company Query Received",
                    $"An insurance company has raised a query for {productCode}: {subject}",
                    cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            //return queryId;
            return (queryId, messageId);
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

        //foreach (var query in queries)
        //{
        //    await using var command = new SqlCommand(messagesSql, connection);
        //    command.Parameters.Add("@QueryId", SqlDbType.BigInt).Value = query.QueryId;

        //    await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        //    while (await reader.ReadAsync(cancellationToken))
        //    {
        //        query.Messages.Add(new InsuranceCompanyQueryMessageDto
        //        {
        //            MessageId = Convert.ToInt64(reader["MessageId"]),
        //            QueryId = Convert.ToInt64(reader["QueryId"]),
        //            SenderLoginId = Convert.ToInt32(reader["SenderLoginId"]),
        //            SenderType = Convert.ToString(reader["SenderType"]) ?? "",
        //            Message = Convert.ToString(reader["Message"]) ?? "",
        //            CreatedDate = Convert.ToDateTime(reader["CreatedDate"])
        //        });
        //    }
        //}

        //return queries;

        foreach (var query in queries)
        {
            await using (var command = new SqlCommand(messagesSql, connection))
            {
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

            const string attachmentsSql = """
                SELECT
                    AttachmentId,
                    MessageId,
                    FileName,
                    ContentType,
                    FileSize,
                    UploadedByLoginId,
                    UploadedByType,
                    CreatedDate
                FROM dbo.RFQ_InsuranceCompany_Query_Attachment
                WHERE MessageId = @MessageId
                ORDER BY CreatedDate, AttachmentId;
                """;

            foreach (var messageDto in query.Messages)
            {
                await using var attachmentCommand =
                    new SqlCommand(attachmentsSql, connection);

                attachmentCommand.Parameters.Add("@MessageId", SqlDbType.BigInt)
                    .Value = messageDto.MessageId;

                await using var attachmentReader =
                    await attachmentCommand.ExecuteReaderAsync(cancellationToken);

                while (await attachmentReader.ReadAsync(cancellationToken))
                {
                    messageDto.Attachments.Add(new QueryAttachmentDto
                    {
                        AttachmentId = Convert.ToInt64(attachmentReader["AttachmentId"]),
                        MessageId = Convert.ToInt64(attachmentReader["MessageId"]),
                        FileName = Convert.ToString(attachmentReader["FileName"]) ?? "",
                        ContentType = Convert.ToString(attachmentReader["ContentType"]) ?? "",
                        FileSize = Convert.ToInt64(attachmentReader["FileSize"]),
                        UploadedByLoginId = Convert.ToInt32(attachmentReader["UploadedByLoginId"]),
                        UploadedByType = Convert.ToString(attachmentReader["UploadedByType"]) ?? "",
                        CreatedDate = Convert.ToDateTime(attachmentReader["CreatedDate"])
                    });
                }
            }
        }

        return queries;
    }

    //public async Task<bool> ReplyAsync(
    public async Task<long> ReplyAsync(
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
                    Q.Subject,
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
            string querySubject;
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
                querySubject = Convert.ToString(reader["Subject"]) ?? "";
                originalSenderLoginId = Convert.ToInt32(reader["SentByLoginId"]);
                insuranceCompanyId = Convert.ToInt32(reader["Ins_CompanyId"]);
            }

            //await InsertMessageAsync(
            //    connection, transaction, queryId, loginId,
            //    senderType, message, cancellationToken);

            var messageId = await InsertMessageAsync(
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

            if (senderType == "Adani")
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

            //await transaction.CommitAsync(cancellationToken);
            //return true;
            await transaction.CommitAsync(cancellationToken);

            // Send email only when Adani side replies.
            if (senderType == "Arron")
            {
                try
                {
                    await SendAdaniReplyEmailAsync(
                        insuranceCompanyId,
                        responseId,
                        querySubject,
                        message,
                        cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Failed to send Adani reply email for QueryId {QueryId}",
                        queryId);
                }
            }

            return messageId;

        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }


    private async Task SendAdaniSmtpEmailAsync(
        MailMessage mail,
        CancellationToken cancellationToken)
    {
        using var smtp = new SmtpClient(
            _configuration["Smtp:Host"] ?? "smtp.adani.com",
            _configuration.GetValue<int>("Smtp:Port", 25))
        {
            EnableSsl = _configuration.GetValue<bool>("Smtp:EnableSsl", false),
            UseDefaultCredentials = false,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = 30000
        };

        string username =
            Environment.GetEnvironmentVariable("ARRON_SMTP_USERNAME")
            ?? _configuration["Smtp:Username"] ?? "";

        string password =
            Environment.GetEnvironmentVariable("ARRON_SMTP_PASSWORD")
            ?? _configuration["Smtp:Password"] ?? "";

        if (!string.IsNullOrWhiteSpace(username) &&
            !string.IsNullOrWhiteSpace(password))
        {
            smtp.Credentials = new NetworkCredential(username, password);
        }
        else
        {
            smtp.Credentials = null;
        }

        await smtp.SendMailAsync(mail, cancellationToken);
    }

    private async Task SendAdaniReplyEmailAsync(
        int insuranceCompanyId,
        long responseId,
        string querySubject,
        string replyMessage,
        CancellationToken cancellationToken)
    {
        // Get mapped Insurance Company email addresses
        var emailList = new List<string>();

        using (var connection = new SqlConnection(_connectionString))
        {
            await connection.OpenAsync(cancellationToken);

            using var command = new SqlCommand(@"
            SELECT DISTINCT U.login_Email
            FROM dbo.Insurance_Company_Login_Mapping M
            INNER JOIN C358413_imguru.User_Login_master U
                ON U.pk_LoginId = M.LoginId
            INNER JOIN C358413_imguru.Insurance_Company_Master_New C
                ON C.PK_CompanyID = M.Ins_CompanyId
            WHERE M.Ins_CompanyId = @InsCompanyId
              AND C.CompanyStatus = 1
              AND U.login_status = 1
              AND ISNULL(U.login_Email, '') <> ''",
                connection);

            command.Parameters.AddWithValue("@InsCompanyId", insuranceCompanyId);

            using var reader = await command.ExecuteReaderAsync(cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                emailList.Add(reader["login_Email"].ToString()!);
            }
        }

        if (!emailList.Any())
            return;

        string username =
            Environment.GetEnvironmentVariable("ARRON_SMTP_USERNAME")
            ?? _configuration["Smtp:Username"] ?? "";

        string password =
            Environment.GetEnvironmentVariable("ARRON_SMTP_PASSWORD")
            ?? _configuration["Smtp:Password"] ?? "";

        using var mail = new MailMessage();

        mail.From = new MailAddress(
            _configuration["Smtp:FromEmail"] ?? username,
            _configuration["Smtp:FromName"] ?? "Adani Insurance Portal");

        foreach (var email in emailList)
        {
            mail.To.Add(email);
        }

        mail.Subject = $"Adani has replied - {querySubject}";
        mail.IsBodyHtml = true;

        mail.Body = @"
    <!DOCTYPE html>
    <html>
    <body style='margin:0;padding:25px;background:#f4f6f9;
                 font-family:Segoe UI,Arial,sans-serif;'>

        <table width='100%' cellpadding='0' cellspacing='0'
               style='max-width:680px;margin:auto;background:#ffffff;'>

            <tr>
                <td align='center'
                    style='background:#063b70;color:#ffffff;
                           padding:25px;font-size:26px;font-weight:bold;'>
                    Adani Insurance Portal
                </td>
            </tr>

            <tr>
                <td style='padding:35px;color:#333333;'>

                    <p style='font-size:16px;'>Dear Insurance Company Team,</p>

                    <p style='font-size:16px;line-height:26px;'>
                        Adani has replied to your query. Please log in to the
                        Insurance Company Portal to review the response.
                    </p>

                    <table width='100%' cellpadding='10'
                           style='border-collapse:collapse;font-size:15px;'>

                        <tr>
                            <td style='background:#f2f5f9;width:150px;'>
                                <b>Response ID</b>
                            </td>
                            <td>" + responseId + @"</td>
                        </tr>

                        <tr>
                            <td style='background:#f2f5f9;'>
                                <b>Subject</b>
                            </td>
                            <td>" + WebUtility.HtmlEncode(querySubject) + @"</td>
                        </tr>

                        <tr>
                            <td style='background:#f2f5f9;'>
                                <b>Reply</b>
                            </td>
                            <td>" + WebUtility.HtmlEncode(replyMessage)
                                    .Replace("\r\n", "<br/>")
                                    .Replace("\n", "<br/>") + @"</td>
                        </tr>

                    </table>

                    <p style='margin-top:30px;font-size:15px;'>
                        Regards,<br/>
                        <b>Adani Insurance Portal</b>
                    </p>

                </td>
            </tr>

            <tr>
                <td align='center'
                    style='background:#f2f2f2;padding:15px;
                           color:#777777;font-size:12px;'>
                    This is an automatically generated email.
                    Please do not reply.
                </td>
            </tr>

        </table>
    </body>
    </html>";
        //Arron
        //using var smtp = new SmtpClient(
        //    _configuration["Smtp:Host"] ?? "smtp.office365.com",
        //    _configuration.GetValue<int>("Smtp:Port", 587))
        //{
        //    EnableSsl = _configuration.GetValue<bool>("Smtp:EnableSsl", true),
        //    UseDefaultCredentials = false,
        //    Credentials = new NetworkCredential(username, password)
        //};

        //await smtp.SendMailAsync(mail); //Arron

        await SendAdaniSmtpEmailAsync(mail, cancellationToken); //Adani
    }

    public async Task<long> AddAttachmentAsync(
        long messageId,
        string fileName,
        string storedFileName,
        string filePath,
        string contentType,
        long fileSize,
        int loginId,
        CancellationToken cancellationToken = default)
    {
        if (messageId <= 0 || loginId <= 0)
            throw new ArgumentException("Invalid MessageId or LoginId.");

        if (string.IsNullOrWhiteSpace(fileName) ||
            string.IsNullOrWhiteSpace(storedFileName) ||
            string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Attachment details are required.");

        if (fileSize <= 0)
            throw new ArgumentException("Invalid attachment size.");

        const string sql = """
        INSERT INTO dbo.RFQ_InsuranceCompany_Query_Attachment
        (
            MessageId,
            FileName,
            StoredFileName,
            FilePath,
            ContentType,
            FileSize,
            UploadedByLoginId,
            UploadedByType
        )
        OUTPUT INSERTED.AttachmentId
        SELECT
            M.MessageId,
            @FileName,
            @StoredFileName,
            @FilePath,
            @ContentType,
            @FileSize,
            @LoginId,
            CASE
                WHEN A.SentByLoginId = @LoginId THEN 'Adani'
                ELSE 'InsuranceCompany'
            END
        FROM dbo.RFQ_InsuranceCompany_Query_Message M
        INNER JOIN dbo.RFQ_InsuranceCompany_Query Q
            ON Q.QueryId = M.QueryId
        INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
            ON A.AssignmentId = Q.AssignmentId
        WHERE M.MessageId = @MessageId
          AND UPPER(LTRIM(RTRIM(Q.ProductCode))) =
              UPPER(LTRIM(RTRIM(A.ProductCode)))
          AND
          (
              A.SentByLoginId = @LoginId
              OR EXISTS
              (
                  SELECT 1
                  FROM dbo.Insurance_Company_Login_Mapping IC
                  WHERE IC.Ins_CompanyId = A.Ins_CompanyId
                    AND IC.LoginId = @LoginId
              )
          );
        """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);

        command.Parameters.Add("@MessageId", SqlDbType.BigInt).Value = messageId;
        command.Parameters.Add("@FileName", SqlDbType.NVarChar, 255).Value =
            Path.GetFileName(fileName);
        command.Parameters.Add("@StoredFileName", SqlDbType.NVarChar, 255).Value =
            storedFileName;
        command.Parameters.Add("@FilePath", SqlDbType.NVarChar, 1000).Value =
            filePath;
        command.Parameters.Add("@ContentType", SqlDbType.NVarChar, 150).Value =
            string.IsNullOrWhiteSpace(contentType) ? DBNull.Value : contentType;
        command.Parameters.Add("@FileSize", SqlDbType.BigInt).Value = fileSize;
        command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

        var result = await command.ExecuteScalarAsync(cancellationToken);

        if (result == null || result == DBNull.Value)
            throw new UnauthorizedAccessException(
                "You are not authorized to attach a file to this message.");

        return Convert.ToInt64(result);
    }


    public async Task<(string FileName, string ContentType, string FilePath)?>
        GetAttachmentForDownloadAsync(
            long attachmentId,
            int loginId,
            CancellationToken cancellationToken = default)
    {
        if (attachmentId <= 0 || loginId <= 0)
            throw new ArgumentException("Invalid AttachmentId or LoginId.");

        const string sql = """
        SELECT
            AT.FileName,
            AT.ContentType,
            AT.FilePath
        FROM dbo.RFQ_InsuranceCompany_Query_Attachment AT
        INNER JOIN dbo.RFQ_InsuranceCompany_Query_Message M
            ON M.MessageId = AT.MessageId
        INNER JOIN dbo.RFQ_InsuranceCompany_Query Q
            ON Q.QueryId = M.QueryId
        INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
            ON A.AssignmentId = Q.AssignmentId
        WHERE AT.AttachmentId = @AttachmentId
          AND UPPER(LTRIM(RTRIM(Q.ProductCode))) =
              UPPER(LTRIM(RTRIM(A.ProductCode)))
          AND
          (
              A.SentByLoginId = @LoginId
              OR EXISTS
              (
                  SELECT 1
                  FROM dbo.Insurance_Company_Login_Mapping IC
                  WHERE IC.Ins_CompanyId = A.Ins_CompanyId
                    AND IC.LoginId = @LoginId
              )
          );
        """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);

        command.Parameters.Add("@AttachmentId", SqlDbType.BigInt).Value =
            attachmentId;
        command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
            return null;

        return (
            Convert.ToString(reader["FileName"]) ?? "",
            Convert.ToString(reader["ContentType"]) ?? "application/octet-stream",
            Convert.ToString(reader["FilePath"]) ?? ""
        );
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


    private static async Task<long> InsertMessageAsync(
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

        SELECT CAST(SCOPE_IDENTITY() AS BIGINT);
        """;

        await using var command = new SqlCommand(sql, connection, transaction);

        command.Parameters.Add("@QueryId", SqlDbType.BigInt).Value = queryId;
        command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;
        command.Parameters.Add("@SenderType", SqlDbType.NVarChar, 20).Value = senderType;
        command.Parameters.Add("@Message", SqlDbType.NVarChar, 4000).Value = message;

        return Convert.ToInt64(
            await command.ExecuteScalarAsync(cancellationToken));
    }


    private static async Task InsertMessageAsyncOld(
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

                QuoteId = Convert.ToInt64(reader["Quote" +
                "" +
                "" +
                "Id"]),
                QuotationId = Convert.ToInt64(reader["QuotationId"]),

                InsuranceCompanyId = Convert.ToInt32(reader["InsuranceCompanyId"]),
                InsuranceCompanyName =
                    Convert.ToString(reader["InsuranceCompanyName"]) ?? ""
            });
        }

        return queries;
    }



}


