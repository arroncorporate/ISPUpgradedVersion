using System.Data;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs.Marine;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Services;

public sealed class CommonLookupService : ICommonLookupService
{
    private readonly string _connectionString;

    public CommonLookupService(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");
    }

    public async Task<IReadOnlyList<CompanyLookupDto>> GetCompaniesAsync(
        long listedEntityId,
        CancellationToken cancellationToken = default)
    {
        var companies = new List<CompanyLookupDto>();

        await using var connection = new SqlConnection(_connectionString);
        await using var command = new SqlCommand(StoredProcedureNamesOld.SP_GETALL_ENTITYMIGRATION, connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        await connection.OpenAsync(cancellationToken);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            if (GetInt64(reader, "ListedEntityId") != listedEntityId)
                continue;

            companies.Add(new CompanyLookupDto(
                GetInt64(reader, "ID"),
                GetString(reader, "EntityName"),
                GetString(reader, "CoCode")));
        }

        return companies
            .OrderBy(company => company.EntityName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<IReadOnlyList<InsuranceCompanyLookupDto>> GetInsuranceCompaniesAsync(
        CancellationToken cancellationToken = default)
    {
        var companies = new List<InsuranceCompanyLookupDto>();

        await using var connection = new SqlConnection(_connectionString);
        await using var command = new SqlCommand(StoredProcedureNamesOld.SP_GET_INSURANCE_COMPANY_NEW, connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        await connection.OpenAsync(cancellationToken);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            companies.Add(new InsuranceCompanyLookupDto(
                GetInt64(reader, "PK_CompanyID"),
                GetString(reader, "CompanyName")));
        }

        return companies
            .OrderBy(company => company.CompanyName, StringComparer.OrdinalIgnoreCase)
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
