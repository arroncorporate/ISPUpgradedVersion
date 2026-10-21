using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace ArronInsurance.Api.Services;

/// <summary>
/// Searches the shared EmailMaster directory (SP_Search_EmailMaster) that powers the
/// "To"/"CC" autocomplete on the Generate Slip mail dialog.
///
/// NOTE: SP_Search_EmailMaster and the EmailMaster table are plain database objects,
/// not CGL application code — this is safe to call directly from SAT because
/// SatService.cs already proves SAT's own InsuranceDbContext connects to the same
/// database/schema (C358413_imguru) that hosts them. No reference to any CGL C#
/// class is made anywhere in this file. Uses the SAME connection-string pattern as
/// SatService.CreateConnection() (InsuranceDbContext.Database.GetConnectionString()),
/// per the project's stated "use InsuranceDbContext" convention.
/// </summary>
public sealed class SatEmailDirectoryService : ISatEmailDirectoryService
{
    private readonly InsuranceDbContext _db;

    public SatEmailDirectoryService(InsuranceDbContext db)
    {
        _db = db;
    }

    private SqlConnection CreateConnection() => new SqlConnection(_db.Database.GetConnectionString());

    public async Task<IReadOnlyList<SatEmailRecipientDto>> SearchRecipientsAsync(
        string searchTerm, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
            return [];

        var term = searchTerm.Trim();
        if (term.Length > 200)
            term = term[..200];
        if (term.Length < 2)
            return [];

        var recipients = new List<SatEmailRecipientDto>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand("SP_Search_EmailMaster", connection)
        {
            CommandType = CommandType.StoredProcedure
        };
        command.Parameters.Add("@SearchTerm", SqlDbType.NVarChar, 200).Value = term;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            recipients.Add(new SatEmailRecipientDto(
                GetString(reader, "EmailAddress"),
                GetString(reader, "GroupName"),
                GetString(reader, "DisplayName")));
        }

        return recipients;
    }

    private static string GetString(SqlDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? "" : reader.GetString(ordinal);
    }
}