

using ArronInsurance.Api.DTOs;
using Microsoft.Data.SqlClient;
using System.Data;

namespace ArronInsurance.Api.Repositories;

public sealed class PortalNotificationRepository : IPortalNotificationRepository
{
    private readonly string _connectionString;

    public PortalNotificationRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");
    }

    public async Task<IReadOnlyList<PortalNotificationDto>> GetNotificationsAsync(
        int loginId, CancellationToken cancellationToken = default)
    {
        if (loginId <= 0) throw new ArgumentException("Invalid LoginId.");

        var notifications = new List<PortalNotificationDto>();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        // LEFT JOINs are deliberately non-filtering: existing notifications are returned as before.
        // Extra company/product data is consumed only by query notifications in the UI.
        const string sql = """
        SELECT
            N.NotificationId,
            N.ResponseId,
            N.NotificationTitle,
            N.NotificationMessage,
            N.IsRead,
            N.CreatedDate,
            ISNULL(A.QuoteId, 0) AS QuoteId,
            ISNULL(A.QuotationId, 0) AS QuotationId,
            ISNULL(A.ProductCode, '') AS ProductCode,
            ISNULL(IC.CompanyName, '') AS InsuranceCompanyName,
        ISNULL(IAR.UniqueNumber, '') AS RfqNumber,
            CASE
                WHEN N.NotificationTitle LIKE '%Query%' THEN CAST(1 AS bit)
                ELSE CAST(0 AS bit)
            END AS IsQueryNotification
        FROM dbo.Portal_Notification N
        LEFT JOIN dbo.RFQ_InsuranceCompany_Response R
            ON R.ResponseId = N.ResponseId
        LEFT JOIN dbo.RFQ_InsuranceCompany_Assignment A
            ON A.AssignmentId = R.AssignmentId
        LEFT JOIN C358413_imguru.Insurance_Company_Master_New IC
            ON IC.PK_CompanyID = A.Ins_CompanyId
                 LEFT JOIN C358413_imguru.IAR_QuotationHeader_Master IAR
         ON IAR.IAR_QuoteId = A.QuoteId
        AND A.ProductCode = 'IAR'
        WHERE N.RecipientLoginId = @LoginId
          AND ISNULL(N.IsRead, 0) = 0
        ORDER BY N.CreatedDate DESC, N.NotificationId DESC;
        """;

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            notifications.Add(new PortalNotificationDto
            {
                NotificationId = Convert.ToInt64(reader["NotificationId"]),
                ResponseId = Convert.ToInt64(reader["ResponseId"]),
                NotificationTitle = Convert.ToString(reader["NotificationTitle"]) ?? "",
                NotificationMessage = Convert.ToString(reader["NotificationMessage"]) ?? "",
                IsRead = Convert.ToBoolean(reader["IsRead"]),
                CreatedDate = Convert.ToDateTime(reader["CreatedDate"]),
                QuoteId = Convert.ToInt64(reader["QuoteId"]),
                QuotationId = Convert.ToInt64(reader["QuotationId"]),
                ProductCode = Convert.ToString(reader["ProductCode"]) ?? "",
                InsuranceCompanyName = Convert.ToString(reader["InsuranceCompanyName"]) ?? "",
                RfqNumber = Convert.ToString(reader["RfqNumber"]) ?? "",
                IsQueryNotification = Convert.ToBoolean(reader["IsQueryNotification"])
            });
        }
        return notifications;
    }

    public async Task<bool> MarkAsReadAsync(
        int notificationId, int loginId, CancellationToken cancellationToken = default)
    {
        if (notificationId <= 0) throw new ArgumentException("Invalid NotificationId.");
        if (loginId <= 0) throw new ArgumentException("Invalid LoginId.");

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string sql = """
            UPDATE dbo.Portal_Notification
            SET IsRead = 1
            WHERE NotificationId = @NotificationId
              AND RecipientLoginId = @LoginId;
            """;
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@NotificationId", SqlDbType.BigInt).Value = notificationId;
        command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }
}
