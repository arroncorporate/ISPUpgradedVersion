using System.Globalization;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Common;

/// <summary>
/// Quote number = Year + Entity Name + Company Code + Product + 4 random digits, built the same
/// way as the CAR UniqueNumber (CARAboveRiskRepository). The caller adds the digits and checks
/// that the result is unused.
/// </summary>
public static class QuoteNumberFormat
{
    /// <param name="companyIds">Comma-separated EntityMigrationMaster IDs from the Company Code multi-select.</param>
    public static async Task<string> PrefixAsync(SqlConnection cn, string? entityName, string? companyIds, string product)
    {
        var entity = new string((entityName ?? "").Where(char.IsLetterOrDigit).Take(20).ToArray());
        if (entity.Length == 0) entity = "RE";

        // As in CAR, the first selected company supplies the code.
        var first = (companyIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                                      .FirstOrDefault() ?? "";
        var code = "";
        if (long.TryParse(first, out var id))
            code = (await cn.ExecuteScalarAsync<string?>(
                "SELECT CAST(CoCode AS NVARCHAR(50)) FROM C358413_imguru.EntityMigrationMaster WHERE ID = @id",
                new { id }))?.Trim() ?? "";
        if (code.Length == 0) code = first;
        if (code.Length > 10) code = code[..10];   // keeps the number within the QuoteNumber columns

        return DateTime.Now.Year.ToString(CultureInfo.InvariantCulture) + entity + code + product;
    }
}
