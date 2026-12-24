
using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.DTOs.InsuranceCompanyRfq;
using DocumentFormat.OpenXml.Drawing.Charts;
using IAR.MVC10.Data;
using IAR.MVC10.Services.IAR;
using Microsoft.Data.SqlClient;
using System.Data;
using System.Net.NetworkInformation;
namespace ArronInsurance.Api.Repositories
{
    public sealed class InsuranceCompanyRfqRepository
        : IInsuranceCompanyRfqRepository
    {
        private readonly IConfiguration _configuration;
        private readonly IIARRepository _iarRepository;
        private readonly ICglRepository _cglRepository;
        public InsuranceCompanyRfqRepository(IConfiguration configuration, IIARRepository iarRepository, ICglRepository cglRepository)
        {
            _configuration = configuration;
            _iarRepository = iarRepository;
            _cglRepository = cglRepository;
        }

        private string ConnectionString =>
            _configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException(
                "InsuranceDb connection string is missing.");

        public async Task<List<ArronInsurance.Api.DTOs.InsuranceCompanyRfq.InsuranceCompanyDto>> GetCompaniesAsync()
        {
            const string sql = @"
                SELECT
                    PK_CompanyID AS CompanyId,
                    CompanyName,
                    NewShortName AS CompanyShortName
                FROM C358413_imguru.Insurance_Company_Master_New
                WHERE CompanyStatus = 1
                ORDER BY CompanyName;";

            var companies = new List<ArronInsurance.Api.DTOs.InsuranceCompanyRfq.InsuranceCompanyDto>();

            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync();

            await using var command = new SqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                companies.Add(new ArronInsurance.Api.DTOs.InsuranceCompanyRfq.InsuranceCompanyDto
                {
                    CompanyId = Convert.ToInt64(reader["CompanyId"]),
                    CompanyName = reader["CompanyName"]?.ToString() ?? "",
                    CompanyShortName =
                        reader["CompanyShortName"] == DBNull.Value
                            ? null
                            : reader["CompanyShortName"].ToString()
                });
            }

            return companies;
        }

        public async Task<List<InsuranceCompanyRecipientDto>>
            GetRecipientsAsync(long companyId)
        {
            const string sql = @"
                SELECT
                    U.pk_LoginId AS LoginId,
                    U.login_Name AS UserName,
                    U.login_Email AS Email,
                    U.login_Password AS LoginPassword
                FROM dbo.Insurance_Company_Login_Mapping M
                INNER JOIN C358413_imguru.User_Login_master U
                    ON U.pk_LoginId = M.LoginId
                INNER JOIN C358413_imguru.Insurance_Company_Master_New C
                    ON C.PK_CompanyID = M.Ins_CompanyId
                WHERE M.Ins_CompanyId = @CompanyId
                  AND C.CompanyStatus = 1
                  AND U.login_status = 1
                  AND ISNULL(U.login_Email, '') <> ''
                ORDER BY U.login_Name;";

            var recipients = new List<InsuranceCompanyRecipientDto>();

            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync();

            await using var command = new SqlCommand(sql, connection);

            command.Parameters.Add("@CompanyId", SqlDbType.BigInt)
                .Value = companyId;

            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                recipients.Add(new InsuranceCompanyRecipientDto
                {
                    LoginId = Convert.ToInt64(reader["LoginId"]),
                    UserName = reader["UserName"]?.ToString(),
                    Email = reader["Email"]?.ToString() ?? "",
                    PortalUrl = _configuration["InsuranceCompanyPortal:Url"],
                    LoginPassword = reader["LoginPassword"] == DBNull.Value ? null : reader["LoginPassword"].ToString()
                });
            }

            return recipients;
        }

        public async Task<bool> SaveAssignmentAsync(
            InsuranceCompanyRfqAssignmentRequest request,
            int loginId)
        {
            const string recipientSql = @"
                SELECT U.login_Email
                FROM dbo.Insurance_Company_Login_Mapping M
                INNER JOIN C358413_imguru.User_Login_master U
                    ON U.pk_LoginId = M.LoginId
                INNER JOIN C358413_imguru.Insurance_Company_Master_New C
                    ON C.PK_CompanyID = M.Ins_CompanyId
                WHERE M.Ins_CompanyId = @CompanyId
                  AND M.LoginId = @RecipientLoginId
                  AND C.CompanyStatus = 1
                  AND U.login_status = 1
                  AND ISNULL(U.login_Email, '') <> '';";

            const string insertSql = @"
                INSERT INTO dbo.RFQ_InsuranceCompany_Assignment
                (
                    QuoteId,
                    QuotationId,
                    ProductCode,
                    Ins_CompanyId,
                    RecipientEmail,
                    SentByLoginId,
                    SentDate,
                    Status
                )
                VALUES
                (
                    @QuoteId,
                    @QuotationId,
                    @ProductCode,
                    @CompanyId,
                    @RecipientEmail,
                    @LoginId,
                    GETDATE(),
                    'Sent'
                );";

            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync();

            using var transaction = connection.BeginTransaction();
            try
            {
                foreach (var recipientLoginId in
                    request.RecipientLoginIds.Distinct())
                {
                    string? email;

                    await using (var recipientCommand =
                        new SqlCommand(recipientSql, connection, transaction))
                    {
                        recipientCommand.Parameters
                            .Add("@CompanyId", SqlDbType.BigInt)
                            .Value = request.CompanyId;

                        recipientCommand.Parameters
                            .Add("@RecipientLoginId", SqlDbType.BigInt)
                            .Value = recipientLoginId;

                        var result =
                            await recipientCommand.ExecuteScalarAsync();

                        email = result == null || result == DBNull.Value
                            ? null
                            : result.ToString();
                    }

                    if (string.IsNullOrWhiteSpace(email))
                    {
                        throw new ArgumentException(
                            "One or more selected recipients are not mapped to this insurance company.");
                    }

                    await using var insertCommand =
                        new SqlCommand(insertSql, connection, transaction);

                    insertCommand.Parameters
                        .Add("@QuoteId", SqlDbType.BigInt)
                        .Value = request.QuoteId;

                    insertCommand.Parameters
                        .Add("@QuotationId", SqlDbType.BigInt)
                        .Value = request.QuotationId;

                    insertCommand.Parameters
                        .Add("@ProductCode", SqlDbType.NVarChar, 20)
                        .Value = request.ProductCode;

                    insertCommand.Parameters
                        .Add("@CompanyId", SqlDbType.Int)
                        .Value = checked((int)request.CompanyId);

                    insertCommand.Parameters
                        .Add("@RecipientEmail", SqlDbType.NVarChar, 500)
                        .Value = email;

                    insertCommand.Parameters
                        .Add("@LoginId", SqlDbType.Int)
                        .Value = loginId;

                    await insertCommand.ExecuteNonQueryAsync();
                }

                await transaction.CommitAsync();
                return true;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }



        public async Task<IReadOnlyList<InsuranceCompanyRfqDto>>
            GetInsuranceCompanyRfqsAsync(
                int loginId,
                string productCode,
                CancellationToken cancellationToken = default)
        {
            if (loginId <= 0)
                throw new ArgumentException("Invalid login ID.", nameof(loginId));

            productCode = productCode?.Trim().ToUpperInvariant() ?? "";

            if (productCode != "CGL" &&
                productCode != "IAR" &&
                productCode != "EAR" &&
                productCode != "PEEI" &&
                productCode != "MARINE" &&
                productCode != "SAT" &&
                productCode != "ALL")
                throw new ArgumentException("Invalid product code.");

            var rfqs = new List<InsuranceCompanyRfqDto>();

            const string sql = @"
;WITH LatestAssignment AS
(
    SELECT
        A.AssignmentId,
        A.QuoteId,
        A.QuotationId,
        A.ProductCode,
        A.SentDate,
        A.Status,
        ROW_NUMBER() OVER
        (
            PARTITION BY
                A.QuoteId,
                A.QuotationId,
                A.Ins_CompanyId,
                A.ProductCode
            ORDER BY A.SentDate DESC, A.AssignmentId DESC
        ) AS RowNum
    FROM dbo.RFQ_InsuranceCompany_Assignment A
    INNER JOIN dbo.Insurance_Company_Login_Mapping M
        ON M.Ins_CompanyId = A.Ins_CompanyId
    WHERE M.LoginId = @LoginId
      AND (@ProductCode = 'ALL' OR A.ProductCode = @ProductCode)
      AND A.Status IN ('Sent')
)
SELECT
    AssignmentId,
    QuoteId,
    QuotationId,
    ProductCode,
    SentDate,
    Status
FROM LatestAssignment
WHERE RowNum = 1
ORDER BY SentDate DESC;";

            var assignedQuotes = new List<(
                long AssignmentId,
                long QuoteId,
                long QuotationId,
                string ProductCode,
                DateTime? SentDate,
                string Status
            )>();

            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync(cancellationToken);

            await using (var command = new SqlCommand(sql, connection))
            {
                command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;
                command.Parameters.Add("@ProductCode", SqlDbType.NVarChar, 20)
                    .Value = productCode;

                await using var reader =
                    await command.ExecuteReaderAsync(cancellationToken);

                while (await reader.ReadAsync(cancellationToken))
                {
                    assignedQuotes.Add((
                        Convert.ToInt64(reader["AssignmentId"]),
                        Convert.ToInt64(reader["QuoteId"]),
                        Convert.ToInt64(reader["QuotationId"]),
                        Convert.ToString(reader["ProductCode"]) ?? "",
                        reader["SentDate"] == DBNull.Value
                            ? null
                            : Convert.ToDateTime(reader["SentDate"]),
                        Convert.ToString(reader["Status"]) ?? "Sent"
                    ));
                }
            }

            foreach (var item in assignedQuotes)
            {
                var dto = new InsuranceCompanyRfqDto
                {
                    AssignmentId = item.AssignmentId,
                    QuoteId = item.QuoteId,
                    QuotationId = item.QuotationId,
                    ProductCode = item.ProductCode,
                    SentDate = item.SentDate,
                    Status = item.Status
                };

                if (item.ProductCode == "CGL")
                {
                    var quote = await _cglRepository.GetQuoteAsync(
      checked((int)item.QuoteId),
      checked((int)item.QuotationId),
      cancellationToken);

                    if (quote != null)
                    {
                        dto = new InsuranceCompanyRfqDto
                        {
                            AssignmentId = item.AssignmentId,
                            QuoteId = item.QuoteId,
                            QuotationId = item.QuotationId,
                            ProductCode = "CGL",
                            SentDate = item.SentDate,
                            Status = item.Status,
                            QuoteNumber = quote.QuoteNumber ?? "",
                            InsuredName = quote.InsuredName ?? "",
                            Period = $"{quote.InceptionDate:dd-MMM-yyyy} to {quote.ExpiryDate:dd-MMM-yyyy}",
                            SumInsured = quote.SumInsured.ToString("N2")
                        };
                    }
                }
                else if (item.ProductCode == "IAR")
                {
                    var iar = await _iarRepository.LoadAsync(
                        item.QuotationId,
                        item.QuoteId,
                        cancellationToken);

                    if (iar != null)
                    {
                        dto = new InsuranceCompanyRfqDto
                        {
                            AssignmentId = item.AssignmentId,
                            QuoteId = item.QuoteId,
                            QuotationId = item.QuotationId,
                            ProductCode = "IAR",
                            SentDate = item.SentDate,
                            Status = item.Status,
                            QuoteNumber = iar.UniqueNumber ?? "",
                            InsuredName = iar.InsuredName ?? "",
                            Period = $"{iar.InceptionDate} to {iar.ExpiryDate}",
                            SumInsured = (iar.Locations?.Sum(x => x.TotalSumInsured) ?? 0m).ToString("N2")
                        };
                    }
                }

                rfqs.Add(dto);
            }

            return rfqs;
        }


        //        public async Task<IReadOnlyList<InsuranceCompanyRfqDto>>
        //            GetInsuranceCompanyRfqsAsyncold(
        //                int loginId,
        //                string productCode,
        //                CancellationToken cancellationToken = default)
        //        {
        //            if (loginId <= 0)
        //                throw new ArgumentException("Invalid login ID.", nameof(loginId));

        //            productCode = productCode?.Trim().ToUpperInvariant() ?? "";

        //            if (productCode != "CGL" &&
        //    productCode != "IAR" &&
        //    productCode != "ALL")
        //            {
        //                throw new ArgumentException(
        //                    "Invalid product code. Allowed values: CGL, IAR, ALL.");
        //            }

        //            var rfqs = new List<InsuranceCompanyRfqDto>();

        //            const string sql = @"
        //;WITH LatestAssignment AS
        //(
        //    SELECT
        //        A.AssignmentId,
        //        A.QuoteId,
        //        A.QuotationId,
        //        A.ProductCode,
        //        A.SentDate,
        //        A.Status,
        //        ROW_NUMBER() OVER
        //        (
        //            PARTITION BY
        //                A.QuoteId,
        //                A.QuotationId,
        //                A.Ins_CompanyId
        //            ORDER BY
        //                A.SentDate DESC,
        //                A.AssignmentId DESC
        //        ) AS RowNum
        //    FROM dbo.RFQ_InsuranceCompany_Assignment A
        //    INNER JOIN dbo.Insurance_Company_Login_Mapping M
        //        ON M.Ins_CompanyId = A.Ins_CompanyId
        //    WHERE M.LoginId = @LoginId
        //AND (@ProductCode = 'ALL' OR A.ProductCode = @ProductCode)
        //AND A.Status IN ('Sent', 'Responded')
        //)
        //SELECT
        //    AssignmentId,
        //    QuoteId,
        //    QuotationId,
        //    ProductCode,
        //    SentDate,
        //    Status
        //FROM LatestAssignment
        //WHERE RowNum = 1
        //ORDER BY SentDate DESC;";

        //            await using var connection = new SqlConnection(ConnectionString);
        //            await connection.OpenAsync(cancellationToken);

        //            await using var command = new SqlCommand(sql, connection);

        //            command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

        //            command.Parameters.Add("@ProductCode", SqlDbType.NVarChar, 20)
        //                .Value = productCode;

        //            await using var reader =
        //                await command.ExecuteReaderAsync(cancellationToken);

        //            while (await reader.ReadAsync(cancellationToken))
        //            {
        //                rfqs.Add(new InsuranceCompanyRfqDto
        //                {
        //                    AssignmentId = Convert.ToInt64(reader["AssignmentId"]),
        //                    QuoteId = Convert.ToInt64(reader["QuoteId"]),
        //                    QuotationId = Convert.ToInt64(reader["QuotationId"]),
        //                    ProductCode = reader["ProductCode"]?.ToString() ?? "",
        //                    SentDate = reader["SentDate"] == DBNull.Value
        //                        ? null
        //                        : Convert.ToDateTime(reader["SentDate"]),
        //                    Status = reader["Status"]?.ToString() ?? "Sent"
        //                });
        //            }

        //            return rfqs;
        //        }


        public async Task<InsuranceCompanyRfqResponseSaveResultDto> SaveInsuranceCompanyRfqResponseAsync(long assignmentId, InsuranceCompanyRfqResponseSaveRequest request, int loginId, CancellationToken cancellationToken = default)
        {
            if (assignmentId <= 0)
                throw new ArgumentException("Invalid AssignmentId.");

            if (loginId <= 0)
                throw new ArgumentException("Invalid LoginId.");

            if (request == null)
                throw new ArgumentNullException(nameof(request));

            if (request.Details.Any(d =>
                string.IsNullOrWhiteSpace(d.SectionCode) ||
                string.IsNullOrWhiteSpace(d.ItemKey)))
            {
                throw new ArgumentException("SectionCode and ItemKey are required.");
            }

            if (request.Fields.Any(f => string.IsNullOrWhiteSpace(f.FieldCode)))
                throw new ArgumentException("FieldCode is required.");

            if (request.Fields
                .GroupBy(f => f.FieldCode.Trim(), StringComparer.OrdinalIgnoreCase)
                .Any(g => g.Count() > 1))
            {
                throw new ArgumentException("Duplicate FieldCode values are not allowed.");
            }

            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync(cancellationToken);


            await using var transaction =
                (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

            try
            {
                // 1. Validate assignment ownership and get company details.
                long quoteId;
                long quotationId;
                int insuranceCompanyId;
                int sentByLoginId;
                string productCode;
                string insuranceCompanyName;

                const string assignmentSql = @"
            SELECT
                A.QuoteId,
                A.QuotationId,
                A.Ins_CompanyId,
                A.SentByLoginId,
                A.ProductCode,
                COALESCE(
                    NULLIF(LTRIM(RTRIM(C.CompanyName)), ''),
                    'Insurance Company'
                ) AS InsuranceCompanyName
            FROM dbo.RFQ_InsuranceCompany_Assignment A
            INNER JOIN dbo.Insurance_Company_Login_Mapping M
                ON M.Ins_CompanyId = A.Ins_CompanyId
            LEFT JOIN C358413_imguru.Insurance_company_master_New C
                ON C.PK_CompanyID = A.Ins_CompanyId
            WHERE A.AssignmentId = @AssignmentId
              AND M.LoginId = @LoginId
              AND A.Status IN ('Sent', 'Responded');";

                await using (var command =
                    new SqlCommand(assignmentSql, connection, transaction))
                {
                    command.Parameters.Add("@AssignmentId", SqlDbType.BigInt)
                        .Value = assignmentId;

                    command.Parameters.Add("@LoginId", SqlDbType.Int)
                        .Value = loginId;

                    await using var reader =
                        await command.ExecuteReaderAsync(cancellationToken);

                    if (!await reader.ReadAsync(cancellationToken))
                    {
                        throw new UnauthorizedAccessException(
                            "This RFQ assignment does not belong to the logged-in insurance company.");
                    }

                    quoteId = Convert.ToInt64(reader["QuoteId"]);
                    quotationId = Convert.ToInt64(reader["QuotationId"]);
                    insuranceCompanyId = Convert.ToInt32(reader["Ins_CompanyId"]);
                    sentByLoginId = Convert.ToInt32(reader["SentByLoginId"]);
                    productCode = (Convert.ToString(reader["ProductCode"]) ?? "").Trim();

                    insuranceCompanyName =
                        Convert.ToString(reader["InsuranceCompanyName"])
                        ?? "Insurance Company";
                }

                // 2. Insert new response or update existing response.
                long responseId;
                bool isNewResponse;

                const string responseSql = @"
            IF EXISTS
            (
                SELECT 1
                FROM dbo.RFQ_InsuranceCompany_Response WITH (UPDLOCK, HOLDLOCK)
                WHERE AssignmentId = @AssignmentId
            )
            BEGIN
                UPDATE dbo.RFQ_InsuranceCompany_Response
                SET
                    RespondedByLoginId = @LoginId,
                    ResponseStatus = 'Submitted',
                    UpdatedDate = SYSUTCDATETIME()
                WHERE AssignmentId = @AssignmentId;

                SELECT
                    ResponseId,
                    CAST(0 AS BIT) AS IsNew
                FROM dbo.RFQ_InsuranceCompany_Response
                WHERE AssignmentId = @AssignmentId;
            END
            ELSE
            BEGIN
                INSERT INTO dbo.RFQ_InsuranceCompany_Response
                (
                    AssignmentId,
                    QuoteId,
                    QuotationId,
                    ProductCode,
                    Ins_CompanyId,
                    SentByLoginId,
                    RespondedByLoginId,
                    ResponseStatus
                )
                VALUES
                (
                    @AssignmentId,
                    @QuoteId,
                    @QuotationId,
                    @ProductCode,
                    @InsCompanyId,
                    @SentByLoginId,
                    @LoginId,
                    'Submitted'
                );

                SELECT
                    CAST(SCOPE_IDENTITY() AS BIGINT) AS ResponseId,
                    CAST(1 AS BIT) AS IsNew;
            END;";

                await using (var command =
                    new SqlCommand(responseSql, connection, transaction))
                {
                    command.Parameters.Add("@AssignmentId", SqlDbType.BigInt).Value = assignmentId;
                    command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
                    command.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
                    command.Parameters.Add("@ProductCode", SqlDbType.NVarChar, 20).Value = productCode;
                    command.Parameters.Add("@InsCompanyId", SqlDbType.Int).Value = insuranceCompanyId;
                    command.Parameters.Add("@SentByLoginId", SqlDbType.Int).Value = sentByLoginId;
                    command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

                    await using var reader =
                        await command.ExecuteReaderAsync(cancellationToken);

                    if (!await reader.ReadAsync(cancellationToken))
                        throw new InvalidOperationException("Unable to save RFQ response.");

                    responseId = Convert.ToInt64(reader["ResponseId"]);
                    isNewResponse = Convert.ToBoolean(reader["IsNew"]);
                }

                // 2A. Save IAR Overall Remark under the same ResponseId and transaction.
                if (string.Equals(productCode, "IAR", StringComparison.OrdinalIgnoreCase))
                {
                    const string saveIarRemarkSql = @"
                UPDATE dbo.RFQ_IAR_InsuranceCompany_Response
                SET OverallRemark = @OverallRemark,
                    UpdatedDate = SYSUTCDATETIME()
                WHERE ResponseId = @ResponseId;

                IF @@ROWCOUNT = 0
                BEGIN
                    INSERT INTO dbo.RFQ_IAR_InsuranceCompany_Response
                        (ResponseId, OverallRemark)
                    VALUES
                        (@ResponseId, @OverallRemark);
                END;";

                    await using var remarkCommand =
                        new SqlCommand(saveIarRemarkSql, connection, transaction);

                    remarkCommand.Parameters.Add("@ResponseId", SqlDbType.BigInt)
                        .Value = responseId;
                    remarkCommand.Parameters.Add("@OverallRemark", SqlDbType.NVarChar, 4000)
                        .Value = (object?)request.OverallRemark ?? DBNull.Value;

                    await remarkCommand.ExecuteNonQueryAsync(cancellationToken);
                }



                //            // 2A. Save IAR Overall Remark when supplied in the request.
                //            if (request.OverallRemark != null)
                //            {
                //                const string saveIarRemarkSql = @"
                //    UPDATE dbo.RFQ_IAR_InsuranceCompany_Response
                //    SET
                //        OverallRemark = @OverallRemark,
                //        UpdatedDate = SYSUTCDATETIME()
                //    WHERE ResponseId = @ResponseId;

                //    IF @@ROWCOUNT = 0
                //    BEGIN
                //        INSERT INTO dbo.RFQ_IAR_InsuranceCompany_Response
                //        (
                //            ResponseId,
                //            OverallRemark,
                //            CreatedDate,
                //            UpdatedDate
                //        )
                //        VALUES
                //        (
                //            @ResponseId,
                //            @OverallRemark,
                //            SYSUTCDATETIME(),
                //            SYSUTCDATETIME()
                //        );
                //    END;

                //    SELECT OverallRemark
                //    FROM dbo.RFQ_IAR_InsuranceCompany_Response
                //    WHERE ResponseId = @ResponseId;
                //";

                //                await using var remarkCommand =
                //                    new SqlCommand(saveIarRemarkSql, connection, transaction);

                //                remarkCommand.Parameters.Add("@ResponseId", SqlDbType.BigInt)
                //                    .Value = responseId;

                //                remarkCommand.Parameters.Add("@OverallRemark", SqlDbType.NVarChar, 4000)
                //                    .Value = request.OverallRemark;

                //                var savedRemark = await remarkCommand.ExecuteScalarAsync(cancellationToken);

                //                if (savedRemark == null || savedRemark == DBNull.Value ||
                //                    !string.Equals(
                //                        Convert.ToString(savedRemark),
                //                        request.OverallRemark,
                //                        StringComparison.Ordinal))
                //                {
                //                    throw new InvalidOperationException(
                //                        $"Overall Remark save verification failed for ResponseId: {responseId}");
                //                }
                //            }


                // 3. Replace response details.
                const string deleteDetailsSql = @"
            DELETE FROM dbo.RFQ_InsuranceCompany_Response_Detail
            WHERE ResponseId = @ResponseId;";

                await using (var command =
                    new SqlCommand(deleteDetailsSql, connection, transaction))
                {
                    command.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
                    await command.ExecuteNonQueryAsync(cancellationToken);
                }

                foreach (var detail in request.Details)
                {
                    const string insertDetailSql = @"
                INSERT INTO dbo.RFQ_InsuranceCompany_Response_Detail
                (
                    ResponseId,
                    SectionCode,
                    ItemKey,
                    ItemDescription,
                    Agreed,
                    Remark
                )
                VALUES
                (
                    @ResponseId,
                    @SectionCode,
                    @ItemKey,
                    @ItemDescription,
                    @Agreed,
                    @Remark
                );";

                    await using var command =
                        new SqlCommand(insertDetailSql, connection, transaction);

                    command.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
                    command.Parameters.Add("@SectionCode", SqlDbType.NVarChar, 50).Value =
                        detail.SectionCode.Trim();
                    command.Parameters.Add("@ItemKey", SqlDbType.NVarChar, 150).Value =
                        detail.ItemKey.Trim();
                    command.Parameters.Add("@ItemDescription", SqlDbType.NVarChar, 1000).Value =
                        (object?)detail.ItemDescription ?? DBNull.Value;
                    command.Parameters.Add("@Agreed", SqlDbType.Bit).Value =
                        (object?)detail.Agreed ?? DBNull.Value;
                    command.Parameters.Add("@Remark", SqlDbType.NVarChar, 2000).Value =
                        (object?)detail.Remark ?? DBNull.Value;

                    await command.ExecuteNonQueryAsync(cancellationToken);
                }

                // 4. Update assignment status.
                const string updateAssignmentStatusSql = @"
            UPDATE dbo.RFQ_InsuranceCompany_Assignment
            SET Status = 'Responded'
            WHERE AssignmentId = @AssignmentId
              AND Ins_CompanyId = @InsCompanyId;";

                await using (var command =
                    new SqlCommand(updateAssignmentStatusSql, connection, transaction))
                {
                    command.Parameters.Add("@AssignmentId", SqlDbType.BigInt).Value = assignmentId;
                    command.Parameters.Add("@InsCompanyId", SqlDbType.Int).Value = insuranceCompanyId;

                    var affectedRows = await command.ExecuteNonQueryAsync(cancellationToken);

                    if (affectedRows != 1)
                        throw new InvalidOperationException(
                            "Unable to update RFQ assignment status.");
                }

                // 5. Replace response fields.
                const string deleteFieldsSql = @"
            DELETE FROM dbo.RFQ_InsuranceCompany_Response_Field
            WHERE ResponseId = @ResponseId;";

                await using (var command =
                    new SqlCommand(deleteFieldsSql, connection, transaction))
                {
                    command.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
                    await command.ExecuteNonQueryAsync(cancellationToken);
                }

                var responseFields = request.Fields
                    .Where(field => !string.Equals(
                        field.FieldCode.Trim(),
                        "OVERALL_REMARK",
                        StringComparison.OrdinalIgnoreCase))
                    .Append(new InsuranceCompanyRfqResponseFieldDto
                    {
                        FieldCode = "OVERALL_REMARK",
                        FieldValue = request.OverallRemark
                    });

                foreach (var field in responseFields)
                {
                    const string insertFieldSql = @"
                INSERT INTO dbo.RFQ_InsuranceCompany_Response_Field
                (
                    ResponseId,
                    FieldCode,
                    FieldValue
                )
                VALUES
                (
                    @ResponseId,
                    @FieldCode,
                    @FieldValue
                );";

                    await using var command =
                        new SqlCommand(insertFieldSql, connection, transaction);

                    command.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
                    command.Parameters.Add("@FieldCode", SqlDbType.NVarChar, 100).Value =
                        field.FieldCode.Trim();
                    command.Parameters.Add("@FieldValue", SqlDbType.NVarChar, 2000).Value =
                        (object?)field.FieldValue ?? DBNull.Value;

                    await command.ExecuteNonQueryAsync(cancellationToken);
                }


                string rfqNumber = "";

                if (string.Equals(productCode, "IAR", StringComparison.OrdinalIgnoreCase))
                {
                    await using var rfqCommand = new SqlCommand(
                        "[C358413_imguru].[sp_get_IAR_Quotation_byQuotationId]",
                        connection,
                        transaction);

                    rfqCommand.CommandType = CommandType.StoredProcedure;

                    rfqCommand.Parameters.Add("@quoteId", SqlDbType.BigInt).Value = quoteId;
                    rfqCommand.Parameters.Add("@quotationId", SqlDbType.BigInt).Value = quotationId;

                    await using var rfqReader =
                        await rfqCommand.ExecuteReaderAsync(cancellationToken);

                    if (await rfqReader.ReadAsync(cancellationToken))
                    {
                        int ordinal = rfqReader.GetOrdinal("UniqueNumber");

                        if (!await rfqReader.IsDBNullAsync(ordinal))
                        {
                            rfqNumber = Convert.ToString(rfqReader.GetValue(ordinal)) ?? "";
                        }
                    }
                }


                // 6. Notify original sender only on first submission.
                if (isNewResponse && sentByLoginId > 0)
                {
                    const string notificationSql = @"
                INSERT INTO dbo.Portal_Notification
                (
                    RecipientLoginId,
                    ResponseId,
                    NotificationTitle,
                    NotificationMessage
                )
                VALUES
                (
                    @RecipientLoginId,
                    @ResponseId,
                    @Title,
                    @Message
                );";

                    await using var command =
                        new SqlCommand(notificationSql, connection, transaction);

                    command.Parameters.Add("@RecipientLoginId", SqlDbType.Int)
                        .Value = sentByLoginId;

                    command.Parameters.Add("@ResponseId", SqlDbType.BigInt)
                        .Value = responseId;

                    command.Parameters.Add("@Title", SqlDbType.NVarChar, 200)
                        .Value = "Insurance Company RFQ Response Received";

                    //command.Parameters.Add("@Message", SqlDbType.NVarChar, 1000)
                    //    .Value = $"Your RFQ response has been submitted by {insuranceCompanyName} for {productCode}.";

                    string notificationMessage =
    string.Equals(productCode, "IAR", StringComparison.OrdinalIgnoreCase)
        ? $"{insuranceCompanyName} has submitted a response for IAR. RFQ Number: {rfqNumber}"
        : $"Your RFQ response has been submitted by {insuranceCompanyName} for {productCode}.";

                    command.Parameters.Add("@Message", SqlDbType.NVarChar, 1000)
                        .Value = notificationMessage;

                    await command.ExecuteNonQueryAsync(cancellationToken);
                }

                await transaction.CommitAsync(cancellationToken);

                return new InsuranceCompanyRfqResponseSaveResultDto
                {
                    ResponseId = responseId,
                    Message = "RFQ response saved successfully."
                };
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }


        public async Task<InsuranceCompanyRfqResponseDto?>
    GetInsuranceCompanyRfqResponseAsync(
        long assignmentId,
        int loginId,
        CancellationToken cancellationToken = default)
        {
            if (assignmentId <= 0)
                throw new ArgumentException("Invalid AssignmentId.");

            if (loginId <= 0)
                throw new ArgumentException("Invalid LoginId.");

            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync(cancellationToken);

            InsuranceCompanyRfqResponseDto? response = null;

            // 1. Get response and validate assignment ownership.
            const string responseSql = @"
        SELECT
            R.ResponseId,
            R.AssignmentId,
            R.ResponseStatus,
            COALESCE(
                IR.OverallRemark,
                (SELECT TOP (1) FieldValue
                 FROM dbo.RFQ_InsuranceCompany_Response_Field
                 WHERE ResponseId = R.ResponseId
                   AND FieldCode = 'OVERALL_REMARK')
            ) AS OverallRemark
        FROM dbo.RFQ_InsuranceCompany_Response R
        INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
            ON A.AssignmentId = R.AssignmentId
        INNER JOIN dbo.Insurance_Company_Login_Mapping M
            ON M.Ins_CompanyId = A.Ins_CompanyId
        LEFT JOIN dbo.RFQ_IAR_InsuranceCompany_Response IR
            ON IR.ResponseId = R.ResponseId
        WHERE R.AssignmentId = @AssignmentId
          AND M.LoginId = @LoginId;";

            await using (var command = new SqlCommand(responseSql, connection))
            {
                command.Parameters.Add("@AssignmentId", SqlDbType.BigInt)
                    .Value = assignmentId;

                command.Parameters.Add("@LoginId", SqlDbType.Int)
                    .Value = loginId;

                await using var reader =
                    await command.ExecuteReaderAsync(cancellationToken);

                if (await reader.ReadAsync(cancellationToken))
                {
                    response = new InsuranceCompanyRfqResponseDto
                    {
                        ResponseId = Convert.ToInt64(reader["ResponseId"]),
                        AssignmentId = Convert.ToInt64(reader["AssignmentId"]),
                        ResponseStatus = Convert.ToString(reader["ResponseStatus"]) ?? "",
                        OverallRemark = reader["OverallRemark"] == DBNull.Value
                            ? null
                            : Convert.ToString(reader["OverallRemark"])
                    };
                }
            }

            // 2. If response does not exist, verify assignment ownership.
            if (response == null)
            {
                const string ownershipSql = @"
            SELECT COUNT(1)
            FROM dbo.RFQ_InsuranceCompany_Assignment A
            INNER JOIN dbo.Insurance_Company_Login_Mapping M
                ON M.Ins_CompanyId = A.Ins_CompanyId
            WHERE A.AssignmentId = @AssignmentId
              AND M.LoginId = @LoginId;";

                await using var command =
                    new SqlCommand(ownershipSql, connection);

                command.Parameters.Add("@AssignmentId", SqlDbType.BigInt)
                    .Value = assignmentId;

                command.Parameters.Add("@LoginId", SqlDbType.Int)
                    .Value = loginId;

                var exists = Convert.ToInt32(
                    await command.ExecuteScalarAsync(cancellationToken));

                if (exists == 0)
                    throw new UnauthorizedAccessException(
                        "You are not authorized to access this RFQ.");

                return null;
            }

            // 3. Get response details.
            const string detailsSql = @"
        SELECT
            SectionCode,
            ItemKey,
            ItemDescription,
            Agreed,
            Remark
        FROM dbo.RFQ_InsuranceCompany_Response_Detail
        WHERE ResponseId = @ResponseId;";

            await using (var command = new SqlCommand(detailsSql, connection))
            {
                command.Parameters.Add("@ResponseId", SqlDbType.BigInt)
                    .Value = response.ResponseId;

                await using var reader =
                    await command.ExecuteReaderAsync(cancellationToken);

                while (await reader.ReadAsync(cancellationToken))
                {
                    response.Details.Add(new InsuranceCompanyRfqResponseDetailDto
                    {
                        SectionCode = Convert.ToString(reader["SectionCode"]) ?? "",
                        ItemKey = Convert.ToString(reader["ItemKey"]) ?? "",
                        ItemDescription = reader["ItemDescription"] == DBNull.Value
                            ? null
                            : Convert.ToString(reader["ItemDescription"]),
                        Agreed = reader["Agreed"] == DBNull.Value
                            ? null
                            : Convert.ToBoolean(reader["Agreed"]),
                        Remark = reader["Remark"] == DBNull.Value
                            ? null
                            : Convert.ToString(reader["Remark"])
                    });
                }
            }

            // 4. Get response fields.
            const string fieldsSql = @"
        SELECT
            FieldCode,
            FieldValue
        FROM dbo.RFQ_InsuranceCompany_Response_Field
        WHERE ResponseId = @ResponseId;";

            await using (var command = new SqlCommand(fieldsSql, connection))
            {
                command.Parameters.Add("@ResponseId", SqlDbType.BigInt)
                    .Value = response.ResponseId;

                await using var reader =
                    await command.ExecuteReaderAsync(cancellationToken);

                while (await reader.ReadAsync(cancellationToken))
                {
                    response.Fields.Add(new InsuranceCompanyRfqResponseFieldDto
                    {
                        FieldCode = Convert.ToString(reader["FieldCode"]) ?? "",
                        FieldValue = reader["FieldValue"] == DBNull.Value
                            ? null
                            : Convert.ToString(reader["FieldValue"])
                    });
                }
            }

            return response;
        }


        public async Task<bool> SaveIarOverallRemarkAsync(
    long responseId,
    string? overallRemark,
    CancellationToken cancellationToken = default)
        {
            if (responseId <= 0)
                throw new ArgumentException("Invalid ResponseId.");

            const string sql = @"
        UPDATE dbo.RFQ_IAR_InsuranceCompany_Response
        SET
            OverallRemark = @OverallRemark,
            UpdatedDate = SYSUTCDATETIME()
        WHERE ResponseId = @ResponseId;

        IF @@ROWCOUNT = 0
        BEGIN
            INSERT INTO dbo.RFQ_IAR_InsuranceCompany_Response
            (
                ResponseId,
                OverallRemark
            )
            VALUES
            (
                @ResponseId,
                @OverallRemark
            );
        END;";

            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync(cancellationToken);

            await using var command = new SqlCommand(sql, connection);

            command.Parameters.Add("@ResponseId", SqlDbType.BigInt)
                .Value = responseId;

            command.Parameters.Add("@OverallRemark", SqlDbType.NVarChar, 4000)
                .Value = (object?)overallRemark ?? DBNull.Value;

            await command.ExecuteNonQueryAsync(cancellationToken);

            return true;
        }

        public async Task<string?> GetIarOverallRemarkAsync(
            long responseId,
            CancellationToken cancellationToken = default)
        {
            if (responseId <= 0)
                throw new ArgumentException("Invalid ResponseId.");

            const string sql = @"
        SELECT OverallRemark
        FROM dbo.RFQ_IAR_InsuranceCompany_Response
        WHERE ResponseId = @ResponseId;";

            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync(cancellationToken);

            await using var command = new SqlCommand(sql, connection);

            command.Parameters.Add("@ResponseId", SqlDbType.BigInt)
                .Value = responseId;

            var result = await command.ExecuteScalarAsync(cancellationToken);

            return result == null || result == DBNull.Value
                ? null
                : Convert.ToString(result);
        }




        public async Task<bool> SaveIarOverallRemarkForAssignmentAsync(
        long assignmentId,
        string? overallRemark,
        int loginId,
        CancellationToken cancellationToken = default)
        {
            if (assignmentId <= 0 || loginId <= 0)
                throw new ArgumentException("Invalid AssignmentId or LoginId.");

            const string sql = @"
        DECLARE @ResponseId BIGINT;

        SELECT @ResponseId = R.ResponseId
        FROM dbo.RFQ_InsuranceCompany_Response R
        INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
            ON A.AssignmentId = R.AssignmentId
        INNER JOIN dbo.Insurance_Company_Login_Mapping M
            ON M.Ins_CompanyId = A.Ins_CompanyId
        WHERE A.AssignmentId = @AssignmentId
          AND M.LoginId = @LoginId
          AND A.ProductCode = 'IAR';

        IF @ResponseId IS NULL
            THROW 51001, 'IAR response not found or access denied.', 1;

        UPDATE dbo.RFQ_IAR_InsuranceCompany_Response
        SET OverallRemark = @OverallRemark,
            UpdatedDate = SYSUTCDATETIME()
        WHERE ResponseId = @ResponseId;

        IF @@ROWCOUNT = 0
        BEGIN
            INSERT INTO dbo.RFQ_IAR_InsuranceCompany_Response
                (ResponseId, OverallRemark)
            VALUES
                (@ResponseId, @OverallRemark);
        END;
    ";

            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync(cancellationToken);

            await using var command = new SqlCommand(sql, connection);

            command.Parameters.Add("@AssignmentId", SqlDbType.BigInt).Value = assignmentId;
            command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;
            command.Parameters.Add("@OverallRemark", SqlDbType.NVarChar, 4000)
                .Value = (object?)overallRemark ?? DBNull.Value;

            await command.ExecuteNonQueryAsync(cancellationToken);

            return true;
        }


        public async Task<string?> GetIarOverallRemarkForAssignmentAsync(
            long assignmentId,
            int loginId,
            CancellationToken cancellationToken = default)
        {
            if (assignmentId <= 0 || loginId <= 0)
                throw new ArgumentException("Invalid AssignmentId or LoginId.");

            const string sql = @"
        SELECT IR.OverallRemark
        FROM dbo.RFQ_IAR_InsuranceCompany_Response IR
        INNER JOIN dbo.RFQ_InsuranceCompany_Response R
            ON R.ResponseId = IR.ResponseId
        INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
            ON A.AssignmentId = R.AssignmentId
        INNER JOIN dbo.Insurance_Company_Login_Mapping M
            ON M.Ins_CompanyId = A.Ins_CompanyId
        WHERE A.AssignmentId = @AssignmentId
          AND M.LoginId = @LoginId
          AND A.ProductCode = 'IAR';
    ";

            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync(cancellationToken);

            await using var command = new SqlCommand(sql, connection);

            command.Parameters.Add("@AssignmentId", SqlDbType.BigInt).Value = assignmentId;
            command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

            var result = await command.ExecuteScalarAsync(cancellationToken);

            return result == null || result == DBNull.Value
                ? null
                : Convert.ToString(result);
        }




        public async Task<IReadOnlyList<InsuranceCompanySubmittedIarRfqDto>>
            GetSubmittedIarRfqsAsync(
                int loginId,
                CancellationToken cancellationToken = default)
        {
            if (loginId <= 0)
                throw new ArgumentException("Invalid LoginId.");

            //    const string sql = @"
            //SELECT
            //    A.AssignmentId,
            //    A.QuoteId,
            //    A.QuotationId,
            //    A.ProductCode,
            //    A.SentDate,
            //    R.ResponseId,
            //    R.ResponseStatus
            //FROM dbo.RFQ_InsuranceCompany_Assignment A
            //INNER JOIN dbo.Insurance_Company_Login_Mapping M
            //    ON M.Ins_CompanyId = A.Ins_CompanyId
            //INNER JOIN dbo.RFQ_InsuranceCompany_Response R
            //    ON R.AssignmentId = A.AssignmentId
            //WHERE M.LoginId = @LoginId
            //  AND A.ProductCode = 'IAR'
            //  AND A.Status = 'Responded'
            //  AND R.ResponseStatus = 'Submitted'

            //ORDER BY A.SentDate DESC;";


            const string sql = @" SELECT
    A.AssignmentId,
    A.QuoteId,
    A.QuotationId,
    A.ProductCode,
    A.SentDate,
    R.ResponseId,
    R.ResponseStatus,
    R.UpdatedDate AS SubmittedDate
FROM dbo.RFQ_InsuranceCompany_Assignment A
INNER JOIN dbo.Insurance_Company_Login_Mapping M
    ON M.Ins_CompanyId = A.Ins_CompanyId
INNER JOIN dbo.RFQ_InsuranceCompany_Response R
    ON R.AssignmentId = A.AssignmentId
WHERE M.LoginId = @LoginId
  AND A.ProductCode IN ('IAR', 'EAR')
  AND A.Status = 'Responded'
  AND R.ResponseStatus = 'Submitted'
ORDER BY R.UpdatedDate DESC;";

            var submitted = new List<InsuranceCompanySubmittedIarRfqDto>();

            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync(cancellationToken);

            var assignments = new List<(
    long AssignmentId,
    long QuoteId,
    long QuotationId,
    string ProductCode,
    long ResponseId,
    DateTime? SentDate,
    DateTime? SubmittedDate,
    string ResponseStatus
)>();

            await using (var command = new SqlCommand(sql, connection))
            {
                command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

                await using var reader =
                    await command.ExecuteReaderAsync(cancellationToken);

                while (await reader.ReadAsync(cancellationToken))
                {
                    assignments.Add((
    Convert.ToInt64(reader["AssignmentId"]),
    Convert.ToInt64(reader["QuoteId"]),
    Convert.ToInt64(reader["QuotationId"]),
    Convert.ToString(reader["ProductCode"]) ?? "IAR",
    Convert.ToInt64(reader["ResponseId"]),
    reader["SentDate"] == DBNull.Value
        ? null
        : Convert.ToDateTime(reader["SentDate"]),
    reader["SubmittedDate"] == DBNull.Value
        ? null
        : Convert.ToDateTime(reader["SubmittedDate"]),
    Convert.ToString(reader["ResponseStatus"]) ?? "Submitted"
));
                }
            }

            foreach (var item in assignments)
            {
                var response = await GetInsuranceCompanyRfqResponseAsync(
                    item.AssignmentId,
                    loginId,
                    cancellationToken);

                if (response == null)
                    continue;

                if (string.Equals(item.ProductCode, "EAR", StringComparison.OrdinalIgnoreCase))
                {
                    string earQuoteNumber = "";
                    string earInsuredName = "";
                    string earPeriod = "";
                    decimal earSumInsured = 0m;

                    const string earSql = "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Above_Risk_Desc_Detail_ByQouteID_QuotationID] @QuoteId, @QuotationId";
                    await using (var earCmd = new SqlCommand(earSql, connection))
                    {
                        earCmd.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = item.QuoteId;
                        earCmd.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = item.QuotationId;
                        await using var earReader = await earCmd.ExecuteReaderAsync(cancellationToken);
                        if (await earReader.ReadAsync(cancellationToken))
                        {
                            earQuoteNumber = earReader["UniqueNumber"] == DBNull.Value ? "" : Convert.ToString(earReader["UniqueNumber"]) ?? "";
                            earInsuredName = earReader["Ear_NameofInsured"] == DBNull.Value ? "" : Convert.ToString(earReader["Ear_NameofInsured"]) ?? "";
                            var sDate = earReader["Ear_Policy_SDate"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(earReader["Ear_Policy_SDate"]);
                            var eDate = earReader["Ear_Policy_EDate"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(earReader["Ear_Policy_EDate"]);
                            if (sDate.HasValue && eDate.HasValue)
                                earPeriod = $"{sDate.Value:dd-MMM-yyyy} to {eDate.Value:dd-MMM-yyyy}";
                            if (earReader["Ear_Project_Cost"] != DBNull.Value)
                                decimal.TryParse(Convert.ToString(earReader["Ear_Project_Cost"]), out earSumInsured);
                        }
                    }

                    submitted.Add(new InsuranceCompanySubmittedIarRfqDto
                    {
                        AssignmentId = item.AssignmentId,
                        ResponseId = item.ResponseId,
                        QuoteId = item.QuoteId,
                        QuotationId = item.QuotationId,
                        ProductCode = "EAR",
                        QuoteNumber = earQuoteNumber,
                        InsuredName = earInsuredName,
                        Period = earPeriod,
                        SumInsured = earSumInsured.ToString("N2"),
                        SentDate = item.SentDate,
                        SubmittedDate = item.SubmittedDate,
                        ResponseStatus = response.ResponseStatus,
                        OverallRemark = response.OverallRemark,
                        Details = response.Details,
                        Fields = response.Fields
                    });
                    continue;
                }

                var iar = await _iarRepository.LoadAsync(
                    item.QuotationId,
                    item.QuoteId,
                    cancellationToken);

                if (iar == null)
                    continue;

                submitted.Add(new InsuranceCompanySubmittedIarRfqDto
                {
                    AssignmentId = item.AssignmentId,
                    ResponseId = item.ResponseId,
                    QuoteId = item.QuoteId,
                    QuotationId = item.QuotationId,
                    ProductCode = "IAR",

                    QuoteNumber = iar.UniqueNumber ?? "",
                    InsuredName = iar.InsuredName ?? "",
                    Period = $"{iar.InceptionDate} to {iar.ExpiryDate}",
                    SumInsured = (
                        iar.Locations?.Sum(x => x.TotalSumInsured) ?? 0m
                    ).ToString("N2"),

                    SentDate = item.SentDate,
                    SubmittedDate = item.SubmittedDate,
                    ResponseStatus = response.ResponseStatus,
                    OverallRemark = response.OverallRemark,
                    Details = response.Details,
                    Fields = response.Fields
                });
            }

            return submitted;
        }
    }
}
