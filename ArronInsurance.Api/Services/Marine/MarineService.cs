using System.Data;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.Repositories;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Services;

public sealed class MarineService : IMarineService
{
    private static readonly DateOnly NewInsuranceMasterEffectiveDate = new(2015, 10, 1);
    private const int MarineReadCommandTimeoutSeconds = 120;
    private readonly string _connectionString;
    private readonly IMarineQuoteRepository _quoteRepository;
    private readonly ICommonLookupService _commonLookupService;

    public MarineService(
        IConfiguration configuration,
        IMarineQuoteRepository quoteRepository,
        ICommonLookupService commonLookupService)
    {
        _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");
        _quoteRepository = quoteRepository;
        _commonLookupService = commonLookupService;
    }

    public async Task<IReadOnlyList<MarinePolicyTypeDto>> GetPolicyTypesAsync(
        CancellationToken cancellationToken = default)
    {
        var results = new List<MarinePolicyTypeDto>();
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = CreateCommand(
            connection,
            StoredProcedureNames.SP_GET_MARINE_TYPE_OF_POLICY);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(ReadPolicyType(reader));
        }

        return results;
    }

    public async Task<IReadOnlyList<MarinePolicyTypeDto>> SearchPolicyTypesAsync(
        string searchTerm,
        CancellationToken cancellationToken = default)
    {
        var results = new List<MarinePolicyTypeDto>();
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = CreateCommand(
            connection,
            StoredProcedureNames.SP_GET_MARINE_POLICY_TYPES);
        command.Parameters.Add("@desc1", SqlDbType.NVarChar, -1).Value = searchTerm.Trim().ToUpperInvariant();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(ReadPolicyType(reader));
        }

        return results;
    }

    public async Task<MarineTaxRateDto?> GetTaxRateAsync(
        DateOnly effectiveDate,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = CreateCommand(
            connection,
            StoredProcedureNames.SP_GET_SERVICE_TAX_MASTER);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        MarineTaxRateDto? current = null;
        while (await reader.ReadAsync(cancellationToken))
        {
            var dateOrdinal = reader.GetOrdinal("ApplicableFrom_Date");
            if (reader.IsDBNull(dateOrdinal))
                continue;

            var appliedDate = DateOnly.FromDateTime(reader.GetDateTime(dateOrdinal));
            if (appliedDate <= effectiveDate &&
                (current is null || appliedDate > current.EffectiveDate))
            {
                current = new MarineTaxRateDto(
                    appliedDate,
                    GetDecimal(reader, "ServiceTaxPer"));
            }
        }

        return current;
    }

    public async Task<IReadOnlyList<MarineLookupItemDto>> GetLookupItemsAsync(
        string type,
        CancellationToken cancellationToken = default)
    {
        var isClause = string.Equals(type, "Clause", StringComparison.OrdinalIgnoreCase);
        var results = new List<MarineLookupItemDto>();
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = isClause
            ? CreateCommand(connection, StoredProcedureNames.SP_GET_MARINE_CLAUSES)
            : new SqlCommand(
                "SELECT ID, Condition FROM dbo.MarineMaster_SpecialConditions WHERE Status = 1 ORDER BY ID",
                connection)
            {
                CommandType = CommandType.Text
            };
        command.CommandTimeout = MarineReadCommandTimeoutSeconds;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(isClause
                ? new MarineLookupItemDto(
                    GetInt64(reader, "Marine_id"),
                    GetString(reader, "Marine_Clauses_desc"),
                    GetInt32(reader, "Marine_Addon_id"))
                : new MarineLookupItemDto(
                    GetInt32(reader, "ID"),
                    GetString(reader, "Condition"),
                    null));
        }
        return results;
    }

    public async Task<IReadOnlyList<MarineInsuranceCompanyDto>> GetInsuranceCompaniesAsync(
        DateOnly? policyStartDate,
        CancellationToken cancellationToken = default)
    {
        var useNewMaster = policyStartDate >= NewInsuranceMasterEffectiveDate;
        var results = new List<MarineInsuranceCompanyDto>();
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = CreateCommand(
            connection,
            useNewMaster
                ? StoredProcedureNames.SP_GET_INSURANCE_COMPANY_NEW
                : StoredProcedureNames.SP_GET_OLD_INSURANCE_COMPANIES);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var idColumn = useNewMaster ? "PK_CompanyID" : "Ins_companyId_pk";
        var nameColumn = useNewMaster ? "CompanyName" : "Ins_companyName";
        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(new MarineInsuranceCompanyDto(
                GetInt64(reader, idColumn),
                GetString(reader, nameColumn)));
        }

        return results
            .Where(item => !string.IsNullOrWhiteSpace(item.Name))
            .DistinctBy(item => item.Id)
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public Task<MarineQuoteResponse?> GetQuotationAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken = default)
        => _quoteRepository.GetQuotationAsync(quoteId, quotationId, cancellationToken);

    /// <summary>Insurer responses of the Marine RFQ (Add To Compare page).</summary>
    public Task<IReadOnlyList<MarineRfqCompanyDto>> GetRfqComparisonAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken = default)
        => _quoteRepository.GetRfqComparisonAsync(quoteId, quotationId, cancellationToken);

    public async Task<MarineSlipResponse?> GetSlipAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken = default)
    {
        var quotation = await _quoteRepository.GetQuotationAsync(
            quoteId,
            quotationId,
            cancellationToken);
        if (quotation is null)
            return null;

        var selectedClauseIds = ParseIds(GetValue(quotation.Details, "Marine_Clauses"));
        var clauses = selectedClauseIds.Count == 0
            ? []
            : (await GetLookupItemsAsync("Clause", cancellationToken))
                .Where(item => selectedClauseIds.Contains(item.Id))
                .Select(item => item.ItemText)
                .ToArray();
        var requirements = quotation.SpecialConditions
            .Select(condition => new MarineSlipRequirementDto(
                GetValue(condition, "Condition"),
                string.IsNullOrWhiteSpace(GetValue(condition, "Special_Requirements"))
                    ? "-"
                    : GetValue(condition, "Special_Requirements")))
            .Where(item => !string.IsNullOrWhiteSpace(item.Requirement))
            .ToArray();

        var insurerName = GetValue(quotation.Details, "Ins_companyName");
        if (string.IsNullOrWhiteSpace(insurerName))
        {
            var insurerId = ParseId(GetValue(quotation.Details, "Marine_InsuranceCompany"));
            if (insurerId > 0)
            {
                var policyStartDate = GetDateOnly(
                    GetValue(quotation.Details, "Marine_policy_period"));
                var insurers = await GetInsuranceCompaniesAsync(policyStartDate, cancellationToken);
                insurerName = insurers.FirstOrDefault(item => item.Id == insurerId)?.Name ?? "";
            }
        }

        return new MarineSlipResponse(quotation, insurerName, clauses, requirements);
    }

    public Task<MarineQuoteListPageDto> GetQuotationsAsync(
        long loginId,
        int loginType,
        int locationId,
        MarineQuoteListQuery query,
        CancellationToken cancellationToken = default)
    {
        if (loginId <= 0 || loginType <= 0 || locationId < 0)
            throw new ArgumentException("Valid login, login type, and location IDs are required.");
        if (query.Page < 1 || query.Page > int.MaxValue / 20)
            throw new ArgumentOutOfRangeException(nameof(query), "Page must be a positive page number.");
        if (query.ProductId is not null and (< 15 or > 21))
            throw new ArgumentOutOfRangeException(nameof(query), "Marine ProductId must be between 15 and 21.");

        return _quoteRepository.GetQuotationsAsync(
            loginId,
            loginType,
            locationId,
            query,
            cancellationToken);
    }

    public Task<MarineQuoteResponse?> GetLatestQuotationAsync(
        long quoteId,
        bool status,
        CancellationToken cancellationToken = default)
        => _quoteRepository.GetLatestQuotationAsync(quoteId, status, cancellationToken);

    public async Task<bool> MarkSlipGeneratedAsync(
        long quoteId,
        long quotationId,
        CancellationToken cancellationToken = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            throw new ArgumentException("Valid Marine quote and quotation IDs are required.");

        if (!await _quoteRepository.QuotationExistsAsync(
                quoteId,
                quotationId,
                cancellationToken))
        {
            return false;
        }

        return await _quoteRepository.MarkSlipGeneratedAsync(
            quoteId,
            quotationId,
            cancellationToken);
    }

    public Task<bool> DeleteQuotationAsync(
    long quoteId,
    CancellationToken cancellationToken = default)
    => _quoteRepository.DeleteQuoteAsync(quoteId, cancellationToken);

    public async Task<MarineQuoteSaveResponse> SaveQuotationAsync(
        MarineQuoteSaveRequest request,
        long loginId,
        int locationId,
        CancellationToken cancellationToken = default)
    {
        if (loginId <= 0 || locationId <= 0)
            throw new ArgumentException("Valid login and location IDs are required.");

        if (request.ProductId is < 15 or > 21)
            throw new ArgumentException("Marine ProductId must be between 15 and 21.");

        if (!string.IsNullOrWhiteSpace(request.GenerateSlipStatus) &&
            !string.Equals(request.GenerateSlipStatus, "Yes", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(request.GenerateSlipStatus, "No", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("GenerateSlipStatus must be Yes, No, or empty.");
        }

        if (string.IsNullOrWhiteSpace(request.Entity) ||
            string.IsNullOrWhiteSpace(request.InsuredName) ||
            string.IsNullOrWhiteSpace(request.Address) ||
            string.IsNullOrWhiteSpace(request.PolicyType))
        {
            throw new ArgumentException("Entity, insured name, address, and policy type are required.");
        }

        if (request.ListedEntityId <= 0 || string.IsNullOrWhiteSpace(request.CompanyCode))
            throw new ArgumentException("Select a listed entity and at least one company code.");

        var companies = await _commonLookupService.GetCompaniesAsync(
            request.ListedEntityId,
            cancellationToken);
        var selectedCompany = companies.FirstOrDefault(company =>
            string.Equals(company.CoCode, request.CompanyCode.Trim(), StringComparison.OrdinalIgnoreCase));
        if (selectedCompany is null || string.IsNullOrWhiteSpace(selectedCompany.CoCode))
            throw new ArgumentException("The selected company code is not available for this entity.");

        if (request.InsuranceCompanyId <= 0)
            throw new ArgumentException("Select an insurance company.");

        if (request.PolicyStartDate is null || request.PolicyEndDate is null ||
            request.PolicyEndDate <= request.PolicyStartDate)
        {
            throw new ArgumentException("Enter valid policy dates; end date must be after start date.");
        }

        if (request.SumInsured < 0 || request.Rate < 0)
            throw new ArgumentException("Sum insured and rate cannot be negative.");

        if (request.Locations is null || request.Claims is null ||
            request.SpecialConditions is null || request.ClauseIds is null)
        {
            throw new ArgumentException("Locations, claims, clauses, and special conditions must be valid lists.");
        }

        if (request.QuoteId is <= 0 || request.QuotationId is <= 0)
            throw new ArgumentException("Quote IDs must be greater than zero.");

        if (request.QuotationId.HasValue && !request.QuoteId.HasValue)
            throw new ArgumentException("QuoteId is required when QuotationId is supplied.");

        if (request.QuoteId.HasValue &&
            !await _quoteRepository.QuotationExistsAsync(
                request.QuoteId.Value,
                request.QuotationId!.Value,
                cancellationToken))
        {
            throw new KeyNotFoundException("Marine quotation not found.");
        }

        return await _quoteRepository.SaveQuotationAsync(
            request,
            loginId,
            locationId,
            selectedCompany.CoCode,
            cancellationToken);
    }

    private static MarinePolicyTypeDto ReadPolicyType(IDataRecord reader)
        => new(
            GetInt64(reader, "Marine_id"),
            GetString(reader, "Marine_description"),
            GetString(reader, "Marine_Mode_of_Transit"),
            GetString(reader, "Marine_Basis_of_Valuation"),
            GetNullableInt32(reader, "Marine_Clauses_Status"));

    private static HashSet<long> ParseIds(string value)
        => value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(ParseId)
            .Where(id => id > 0)
            .ToHashSet();

    private static long ParseId(string value)
        => long.TryParse(value, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out var id)
            ? id
            : 0;

    private static string GetValue(
        IReadOnlyDictionary<string, object?> values,
        string key)
        => values.TryGetValue(key, out var value)
            ? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? ""
            : "";

    private static DateOnly? GetDateOnly(string value)
        => DateTime.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var date)
            ? DateOnly.FromDateTime(date)
            : null;

    private async Task<SqlConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static SqlCommand CreateCommand(SqlConnection connection, string procedureName)
        => new(procedureName, connection)
        {
            CommandType = CommandType.StoredProcedure,
            CommandTimeout = MarineReadCommandTimeoutSeconds
        };

    private static long GetInt64(IDataRecord record, string columnName)
        => GetNullableInt64(record, columnName) ?? 0;

    private static long? GetNullableInt64(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal) ? null : Convert.ToInt64(record.GetValue(ordinal));
    }

    private static int GetInt32(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal) ? 0 : Convert.ToInt32(record.GetValue(ordinal));
    }

    private static int? GetNullableInt32(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal) ? null : Convert.ToInt32(record.GetValue(ordinal));
    }

    private static decimal GetDecimal(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal) ? 0 : Convert.ToDecimal(record.GetValue(ordinal));
    }

    private static string GetString(IDataRecord record, string columnName)
    {
        var ordinal = record.GetOrdinal(columnName);
        return record.IsDBNull(ordinal) ? "" : Convert.ToString(record.GetValue(ordinal)) ?? "";
    }
}