using ArronInsurance.Api.DTOs;
using Microsoft.Data.SqlClient;
using System.Data;

namespace ArronInsurance.Api.Repositories;

public sealed class PortalNotificationRepository
    : IPortalNotificationRepository
{
    private readonly string _connectionString;

    public PortalNotificationRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException(
                "InsuranceDb connection string is not configured.");
    }

    public async Task<IReadOnlyList<PortalNotificationDto>>
    GetNotificationsAsync(
        int loginId,
        CancellationToken cancellationToken = default)
    {
        if (loginId <= 0)
            throw new ArgumentException("Invalid LoginId.");

        var notifications = new List<PortalNotificationDto>();

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(cancellationToken);

        const string sql = """
        SELECT
            N.NotificationId,
            N.ResponseId,
            N.NotificationTitle,
            N.NotificationMessage,
            N.IsRead,
            N.CreatedDate,
            ISNULL(A.QuoteId, 0) AS QuoteId,
            ISNULL(A.QuotationId, 0) AS QuotationId
        FROM dbo.Portal_Notification N
        LEFT JOIN dbo.RFQ_InsuranceCompany_Response R
            ON R.ResponseId = N.ResponseId
        LEFT JOIN dbo.RFQ_InsuranceCompany_Assignment A
            ON A.AssignmentId = R.AssignmentId
        WHERE N.RecipientLoginId = @LoginId
          AND ISNULL(N.IsRead, 0) = 0
        ORDER BY N.CreatedDate DESC, N.NotificationId DESC;
        """;

        await using var command = new SqlCommand(sql, connection);

        command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            notifications.Add(new PortalNotificationDto
            {
                NotificationId = Convert.ToInt64(reader["NotificationId"]),
                ResponseId = Convert.ToInt64(reader["ResponseId"]),
                NotificationTitle =
                    Convert.ToString(reader["NotificationTitle"]) ?? "",
                NotificationMessage =
                    Convert.ToString(reader["NotificationMessage"]) ?? "",
                IsRead = Convert.ToBoolean(reader["IsRead"]),
                CreatedDate = Convert.ToDateTime(reader["CreatedDate"]),

                QuoteId = Convert.ToInt64(reader["QuoteId"]),
                QuotationId = Convert.ToInt64(reader["QuotationId"])
            });
        }

        return notifications;
    }

    //public async Task<IReadOnlyList<PortalNotificationDto>>
    //    GetNotificationsAsync(
    //        int loginId,
    //        CancellationToken cancellationToken = default)
    //{
    //    if (loginId <= 0)
    //        throw new ArgumentException("Invalid LoginId.");

    //    var notifications = new List<PortalNotificationDto>();

    //    await using var connection =
    //        new SqlConnection(_connectionString);

    //    await connection.OpenAsync(cancellationToken);

    //    const string sql = """
    //        SELECT
    //            NotificationId,
    //            ResponseId,
    //            NotificationTitle,
    //            NotificationMessage,
    //            IsRead,
    //            CreatedDate
    //        FROM dbo.Portal_Notification
    //        WHERE RecipientLoginId = @LoginId
    //          AND ISNULL(IsRead, 0) = 0
    //        ORDER BY CreatedDate DESC, NotificationId DESC;
    //        """;

    //    await using var command = new SqlCommand(sql, connection);

    //    command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

    //    await using var reader =
    //        await command.ExecuteReaderAsync(cancellationToken);

    //    while (await reader.ReadAsync(cancellationToken))
    //    {
    //        notifications.Add(new PortalNotificationDto
    //        {
    //            NotificationId = Convert.ToInt64(reader["NotificationId"]),
    //            ResponseId = Convert.ToInt64(reader["ResponseId"]),
    //            NotificationTitle =
    //                Convert.ToString(reader["NotificationTitle"]) ?? "",
    //            NotificationMessage =
    //                Convert.ToString(reader["NotificationMessage"]) ?? "",
    //            IsRead = Convert.ToBoolean(reader["IsRead"]),
    //            CreatedDate = Convert.ToDateTime(reader["CreatedDate"])
    //        });
    //    }

    //    return notifications;
    //}


    public async Task<bool> MarkAsReadAsync(
        int notificationId,
        int loginId,
        CancellationToken cancellationToken = default)
    {
        if (notificationId <= 0)
            throw new ArgumentException("Invalid NotificationId.");

        if (loginId <= 0)
            throw new ArgumentException("Invalid LoginId.");

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(cancellationToken);

        const string sql = """
            UPDATE dbo.Portal_Notification
            SET IsRead = 1
            WHERE NotificationId = @NotificationId
              AND RecipientLoginId = @LoginId;
            """;

        await using var command = new SqlCommand(sql, connection);

        command.Parameters.Add("@NotificationId", SqlDbType.BigInt)
            .Value = notificationId;

        command.Parameters.Add("@LoginId", SqlDbType.Int)
            .Value = loginId;

        int affectedRows =
            await command.ExecuteNonQueryAsync(cancellationToken);

        return affectedRows > 0;
    }
}