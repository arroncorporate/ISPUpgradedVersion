using System.Data;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs.AllRisk;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Services.AllRisk;

public sealed class AllRiskLookupService : IAllRiskLookupService
{
    private readonly string _connectionString;

    public AllRiskLookupService(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");
    }

    public async Task<IReadOnlyList<AllRiskProductLookupDto>> GetProductsAsync(
        CancellationToken cancellationToken)
    {
        var products = new List<AllRiskProductLookupDto>();

        await using var connection = new SqlConnection(_connectionString);
        await using var command = new SqlCommand(StoredProcedureNames.SP_GET_DEPT_PRODUCT_MASTER_NEW, connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        await connection.OpenAsync(cancellationToken);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            products.Add(new AllRiskProductLookupDto(
                GetInt64(reader, "img_DeptID"),
                GetString(reader, "img_DeptName"),
                GetInt64(reader, "img_ProductID"),
                GetString(reader, "img_ProductName")));
        }

        return products
            .OrderBy(item => item.DepartmentId)
            .ThenBy(item => item.ProductName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static long GetInt64(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal) ? 0 : Convert.ToInt64(record.GetValue(ordinal));
    }

    private static string GetString(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal) ? "" : Convert.ToString(record.GetValue(ordinal)) ?? "";
    }
}
