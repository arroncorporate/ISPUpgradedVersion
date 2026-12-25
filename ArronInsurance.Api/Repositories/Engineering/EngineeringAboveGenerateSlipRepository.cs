using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ArronInsurance.Api.Models.Engineering;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace ArronInsurance.Api.Repositories.Engineering;

public interface IEngineeringAboveGenerateSlipRepository
{
    Task<EngineeringAboveGenerateSlipViewModel?> GetAsync(long quoteId, long quotationId, int productId, CancellationToken ct);
    Task MarkGeneratedAsync(long quotationId, CancellationToken ct);
    Task<IReadOnlyDictionary<int, string>> GetStateNamesAsync(CancellationToken ct);
    Task<IReadOnlyList<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>> SearchEmailRecipientsAsync(string searchTerm, CancellationToken ct);

    // add to compare page: insurer responses of the EAR RFQ (one entry per insurance company)
    Task<IReadOnlyList<EngineeringAboveRfqCompanyDto>> GetRfqComparisonAsync(long quoteId, long quotationId, CancellationToken ct);
}

public sealed class EngineeringAboveGenerateSlipRepository : IEngineeringAboveGenerateSlipRepository
{
    private readonly IConfiguration _configuration;

    public EngineeringAboveGenerateSlipRepository(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private SqlConnection Connection => new(
        _configuration.GetConnectionString("InsuranceDb")
        ?? _configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("InsuranceDb or DefaultConnection connection string is required."));

    public async Task<IReadOnlyList<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>> SearchEmailRecipientsAsync(
        string searchTerm, CancellationToken ct)
    {
        searchTerm = (searchTerm ?? string.Empty).Trim();
        if (searchTerm.Length < 2)
            return Array.Empty<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>();

        await using var db = Connection;
        await db.OpenAsync(ct);
        var rows = await db.QueryAsync<dynamic>(new CommandDefinition(
            "[dbo].SP_Search_EmailMaster",
            new { SearchTerm = searchTerm },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct));

        var result = new List<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>();
        foreach (var row in rows)
        {
            var d = AsDictionary(row);
            var email = GetString(d, "EmailAddress");
            if (string.IsNullOrWhiteSpace(email)) continue;
            result.Add(new ArronInsurance.Api.Models.Common.EmailRecipientViewModel(
                email, GetString(d, "GroupName"), GetString(d, "DisplayName")));
        }
        return result;
    }

    public async Task<EngineeringAboveGenerateSlipViewModel?> GetAsync(
        long quoteId, long quotationId, int productId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        var q = await db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Above_Risk_Desc_Detail_ByQouteID_QuotationID] @QuoteId,@QuotationId",
            new { QuoteId = quoteId, QuotationId = quotationId },
            commandType: CommandType.Text,
            cancellationToken: ct));

        if (q == null)
            return null;

        var qd = AsDictionary(q);

        // Read Coverage directly from the EAR quotation description master.
        // quoteId and quotationId are the same parameters used by the existing EAR lookup.
        var coverage = await db.QueryFirstOrDefaultAsync<string>(
            new CommandDefinition(@"
SELECT TOP (1) EAR_Coverage
FROM [C358413_imguru].[Engineering_Above_Risk_Desc_Master]
WHERE FK_Above_QuoteID = @QuoteId
  AND PK_Above_QuotationID = @QuotationId;",
                new
                {
                    QuoteId = quoteId,
                    QuotationId = quotationId
                },
                cancellationToken: ct));

        coverage ??= string.Empty;

        var uniqueNumber = GetString(qd, "UniqueNumber");
        if (string.IsNullOrWhiteSpace(uniqueNumber))
            uniqueNumber = await GetUniqueNumberFromEarHeaderAsync(db, quoteId, ct);

        var model = new EngineeringAboveGenerateSlipViewModel
        {
            QuoteId = quoteId,
            QuotationId = quotationId,
            ProductId = productId,
            UniqueNumber = uniqueNumber,
            InsuredName = GetString(qd, "Ear_NameofInsured"),
            Address = GetString(qd, "Ear_Address"),
            ProjectDescription = GetString(qd, "ProjectDiscription_EAR"),
            ProjectCost = GetDecimal(qd, "Ear_Project_Cost"),
            Coverage = coverage,
            PolicyPeriod = FormatDateRange(GetDate(qd, "Ear_Policy_SDate"), GetDate(qd, "Ear_Policy_EDate")),
            ProjectPeriod = FormatMonths(GetString(qd, "Ear_PolicyPeriod")),
            Notes = GetString(qd, "Ear_Notes")
        };

        var locations = await db.QueryAsync<dynamic>(new CommandDefinition(@"
SELECT
    Ear_Location_Wise_ID,
    Ear_Insured_Name,
    Ear_Occupancy,
    Ear_State,
    Ear_EQ_Zone,
    Ear_Project_Cost,
    Ear_Final_Premium,
    Ear_EAR_Premium_Amt,
    Ear_STFI_Premium,
    Ear_EQ_Amt,
    Ear_Terrorism_Premium,
    Ear_Total_Premium,
    Ear_STax_Amt
FROM [C358413_imguru].[Engineering_Insured_Details_Location_Wise]
WHERE Ear_QuoteId = @QuoteId AND Ear_QuotationId = @QuotationId
ORDER BY Ear_Location_Wise_ID", new { QuoteId = quoteId, QuotationId = quotationId }, cancellationToken: ct));

        int sr = 1;
        foreach (var row in locations)
        {
            var d = AsDictionary(row);
            model.Locations.Add(new EngineeringAboveGenerateSlipLocation
            {
                LocationNo = sr++,
                CompanyName = GetString(d, "Ear_Insured_Name"),
                Occupancy = GetString(d, "Ear_Occupancy"),
                StateId = GetInt(d, "Ear_State"),
                EQZone = GetString(d, "Ear_EQ_Zone"),
                TotalSI = GetDecimal(d, "Ear_Project_Cost"),
                FinalPremium = GetDecimal(d, "Ear_Final_Premium"),
                BasicPremium = GetDecimal(d, "Ear_EAR_Premium_Amt"),
                StfiAmt = GetDecimal(d, "Ear_STFI_Premium"),
                EqAmt = GetDecimal(d, "Ear_EQ_Amt"),
                TerrorismAmt = GetDecimal(d, "Ear_Terrorism_Premium"),
                TotalPremium = GetDecimal(d, "Ear_Total_Premium"),
                GstAmt = GetDecimal(d, "Ear_STax_Amt")
            });
        }

        var states = await GetStateNamesAsync(db, ct);
        foreach (var location in model.Locations)
            location.StateName = states.TryGetValue(location.StateId, out var state) ? state : "";

        var occupancies = model.Locations
            .Select(x => x.Occupancy)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        model.Occupancy = string.Join(Environment.NewLine, occupancies);

        var addons = await db.QueryAsync<dynamic>(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Above_Risk_Addon_Detail_ByQouteID_QuotationID] @QuoteId,@QuotationId",
            new { QuoteId = quoteId, QuotationId = quotationId },
            commandType: CommandType.Text,
            cancellationToken: ct));
        foreach (var row in addons)
        {
            var d = AsDictionary(row);
            model.Addons.Add(new EngineeringAboveGenerateSlipAddon
            {
                Name = GetString(d, "Ear_AddonName"),
                Value = GetString(d, "Ear_Addon_Value")
            });
        }

        var clauses = await db.QueryAsync<dynamic>(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_Get_Ear_Engineering_Above_Risk_Clause_Detail_ByQouteID_QuotationID] @QuoteId,@QuotationId",
            new { QuoteId = quoteId, QuotationId = quotationId },
            commandType: CommandType.Text,
            cancellationToken: ct));
        foreach (var row in clauses)
        {
            var d = AsDictionary(row);
            var name = GetString(d, "Ear_ClauseName");
            if (!string.IsNullOrWhiteSpace(name))
            {
                model.Clauses.Add(new EngineeringAboveGenerateSlipClause
                {
                    Name = name,
                    Value = GetString(d, "Ear_Clause_Value")
                });
            }
        }

        var conditions = await db.QueryAsync<string>(new CommandDefinition(@"
SELECT Special_Conditions
FROM [dbo].[EAR_Special_Conditions_Data]
WHERE Above_QuoteID = @QuoteId
  AND Above_QuotationID = @QuotationId
  AND ModuleName = 'EAR'
  AND Special_Conditions IS NOT NULL
  AND LTRIM(RTRIM(Special_Conditions)) <> ''", new { QuoteId = quoteId, QuotationId = quotationId }, cancellationToken: ct));
        model.SpecialConditions = conditions.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();

        var exclusions = await db.QueryAsync<string>(new CommandDefinition(@"
SELECT Exclusions
FROM [dbo].[Common_Exclusions_Data]
WHERE QuoteID = @QuoteId
  AND QuotationID = @QuotationId
  AND ModuleName = 'EAR'
  AND Exclusions IS NOT NULL
  AND LTRIM(RTRIM(Exclusions)) <> ''", new { QuoteId = quoteId, QuotationId = quotationId }, cancellationToken: ct));
        model.Exclusions = exclusions.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();

        var deductibles = await db.QueryAsync<dynamic>(new CommandDefinition(@"
SELECT
    D.Deductible,
    COALESCE(NULLIF(LTRIM(RTRIM(D.DeductibleValue)), ''),
             NULLIF(LTRIM(RTRIM(M.Deductibles_Values)), ''), '') AS DeductibleValue
FROM [dbo].[EAR_Deductible_Data] AS D
LEFT JOIN [dbo].[EAR_Above_Deductibles] AS M
    ON LTRIM(RTRIM(M.Deductibles)) = LTRIM(RTRIM(D.Deductible))
WHERE D.Above_QuoteID = @QuoteId
  AND D.Above_QuotationID = @QuotationId
  AND D.ModuleName = 'EAR'
ORDER BY D.Above_DeductibleID", new { QuoteId = quoteId, QuotationId = quotationId }, cancellationToken: ct));
        foreach (var row in deductibles)
        {
            var d = AsDictionary(row);
            model.Deductibles.Add(new EngineeringAboveGenerateSlipDeductible
            {
                Description = GetString(d, "Deductible"),
                Value = GetString(d, "DeductibleValue")
            });
        }

        var projectRows = await db.QueryAsync<dynamic>(new CommandDefinition(@"
SELECT Details_Policy_ID, Project, SR_No, Heading, Inputs_In_Cr, Remarks
FROM [C358413_imguru].[Engineering_Details_for_EAR_Policy]
WHERE Ear_QuoteId = @QuoteId
  AND Ear_QuotationId = @QuotationId
  AND SR_No IS NOT NULL
ORDER BY Details_Policy_ID", new { QuoteId = quoteId, QuotationId = quotationId }, cancellationToken: ct));

        var groups = projectRows
            .Select(row =>
            {
                var d = AsDictionary(row);
                return new
                {
                    Project = string.IsNullOrWhiteSpace(GetString(d, "Project")) ? "Project" : GetString(d, "Project").Trim(),
                    Row = new EngineeringAboveProjectDetailRow
                    {
                        SrNo = GetString(d, "SR_No"),
                        Heading = GetString(d, "Heading"),
                        Amount = GetDecimal(d, "Inputs_In_Cr"),
                        Remarks = GetString(d, "Remarks")
                    }
                };
            })
            .GroupBy(x => x.Project);

        foreach (var group in groups)
        {
            var rows = group.Select(x => x.Row).ToList();
            var total = rows.Sum(x => x.Amount);
            rows.Add(new EngineeringAboveProjectDetailRow { Heading = "Total Sum Insured", Amount = total, IsTotal = true });
            model.Projects.Add(new EngineeringAboveProjectGroup { ProjectName = group.Key, Rows = rows, TotalAmount = total });
        }

        return model;
    }

    // =====================================================================
    //  ADD TO COMPARE PAGE  (insurer responses to the EAR RFQ)
    //  Same existing tables the PEEI / Marine comparison reads (common insurance-company RFQ module, dbo schema):
    //  RFQ_InsuranceCompany_Assignment -> _Response -> _Response_Detail / _Response_Field.
    //  Nothing is created in the database; only the product filter differs.
    //  One entry per insurance company; when several recipients of one company were mailed,
    //  the answered assignment (latest response) is shown.
    // =====================================================================
    private const string RfqProductCodeLikeA = "EAR%";
    private const string RfqProductCodeLikeB = "ENGINEERING%";

    public async Task<IReadOnlyList<EngineeringAboveRfqCompanyDto>> GetRfqComparisonAsync(
        long quoteId, long quotationId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        var headRows = (await db.QueryAsync<dynamic>(new CommandDefinition(@"
SELECT a.AssignmentId, a.Ins_CompanyId, a.RecipientEmail, a.SentDate, a.Status AS AssignmentStatus,
       COALESCE(NULLIF(LTRIM(RTRIM(c.CompanyName)), ''), 'Insurance Company') AS CompanyName,
       r.ResponseId, r.ResponseStatus, r.CreatedDate AS ResponseCreated, r.UpdatedDate AS ResponseUpdated
FROM dbo.RFQ_InsuranceCompany_Assignment a
LEFT JOIN dbo.RFQ_InsuranceCompany_Response r
  ON r.AssignmentId = a.AssignmentId
LEFT JOIN C358413_imguru.Insurance_Company_Master_New c ON c.PK_CompanyID = a.Ins_CompanyId
WHERE ((@QuoteId > 0 AND a.QuoteId = @QuoteId)
       OR (@QuoteId = 0 AND a.QuotationId = @QuotationId))
  AND (a.ProductCode LIKE @LikeA OR a.ProductCode LIKE @LikeB)
ORDER BY a.Ins_CompanyId, a.SentDate DESC, a.AssignmentId DESC",
           new { QuoteId = quoteId, QuotationId = quotationId, LikeA = RfqProductCodeLikeA, LikeB = RfqProductCodeLikeB },
           cancellationToken: ct))).ToList();

        var heads = headRows.Select(row =>
        {
            var d = (IDictionary<string, object?>)row;   // typed (not dynamic) so LINQ / TryGetValue / ToDictionary compile
            return new
            {
                AssignmentId = GetLong(d, "AssignmentId"),
                CompanyId = (int)GetLong(d, "Ins_CompanyId"),
                CompanyName = GetString(d, "CompanyName").Trim(),
                Email = GetString(d, "RecipientEmail").Trim(),
                SentDate = GetDate(d, "SentDate"),
                AssignmentStatus = GetString(d, "AssignmentStatus"),
                ResponseId = GetLong(d, "ResponseId"),
                ResponseStatus = GetString(d, "ResponseStatus"),
                ResponseDate = GetDate(d, "ResponseUpdated") ?? GetDate(d, "ResponseCreated")
            };
        }).ToList();

        var companies = new List<EngineeringAboveRfqCompanyDto>();
        foreach (var group in heads.GroupBy(x => x.CompanyId).OrderBy(x => x.Key))
        {
            // Show what the insurer saved most recently, whatever status the portal stored it under
            // (it used to be limited to ResponseStatus = 'Submitted', so a saved response could look unanswered).
            var best = group.Where(x => x.ResponseId > 0)
                           .OrderByDescending(x => x.ResponseDate)
                           .ThenByDescending(x => x.ResponseId)
                           .FirstOrDefault()
                       ?? group.First();
            companies.Add(new EngineeringAboveRfqCompanyDto
            {
                CompanyId = group.Key,
                CompanyName = group.Select(x => x.CompanyName).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name))
                    ?? $"Insurance Company {group.Key}",
                AssignmentId = best.AssignmentId,
                ResponseId = best.ResponseId,
                ResponseStatus = best.ResponseId > 0 ? best.ResponseStatus : best.AssignmentStatus,
                SentDate = group.Min(x => x.SentDate),
                ResponseDate = best.ResponseId > 0 ? best.ResponseDate : null,
                RecipientEmails = string.Join(", ", group.Select(x => x.Email)
                    .Where(e => !string.IsNullOrWhiteSpace(e)).Distinct(StringComparer.OrdinalIgnoreCase))
            });
        }

        var responseIds = companies.Where(c => c.ResponseId > 0).Select(c => c.ResponseId).Distinct().ToList();
        var allResponseIds = heads.Where(h => h.ResponseId > 0).Select(h => h.ResponseId).Distinct().ToList();
        if (allResponseIds.Count == 0)
            return companies;

        var detailRows = await db.QueryAsync<dynamic>(new CommandDefinition(@"
SELECT ResponseId, SectionCode, ItemKey, ItemDescription, Agreed, Remark
FROM dbo.RFQ_InsuranceCompany_Response_Detail
WHERE ResponseId IN @Ids ORDER BY ResponseDetailId",
            new { Ids = responseIds }, cancellationToken: ct));

        var fieldRows = await db.QueryAsync<dynamic>(new CommandDefinition(@"
SELECT ResponseId, FieldCode, FieldValue
FROM dbo.RFQ_InsuranceCompany_Response_Field
WHERE ResponseId IN @Ids",
            new { Ids = allResponseIds }, cancellationToken: ct));

        var responseRows = await db.QueryAsync<dynamic>(new CommandDefinition(@"
SELECT * FROM dbo.RFQ_InsuranceCompany_Response WHERE ResponseId IN @Ids",
            new { Ids = allResponseIds }, cancellationToken: ct));

        var details = detailRows.Select(row =>
        {
            var d = (IDictionary<string, object?>)row;   // typed (not dynamic) so LINQ / TryGetValue / ToDictionary compile
            bool? agreed = null;
            if (d.TryGetValue("Agreed", out var a) && a != null && a != DBNull.Value)
                agreed = Convert.ToBoolean(a);
            return (ResponseId: GetLong(d, "ResponseId"), Item: new EngineeringAboveRfqDetailDto
            {
                SectionCode = GetString(d, "SectionCode"),
                ItemKey = GetString(d, "ItemKey"),
                ItemDescription = GetString(d, "ItemDescription"),
                Agreed = agreed,
                Remark = GetString(d, "Remark")
            });
        }).ToList();

        var fields = fieldRows.Select(row =>
        {
            var d = (IDictionary<string, object?>)row;   // typed (not dynamic) so LINQ / TryGetValue / ToDictionary compile
            return (ResponseId: GetLong(d, "ResponseId"),
                Code: GetString(d, "FieldCode").Trim().ToUpperInvariant(),
                Value: GetString(d, "FieldValue"));
        }).ToList();

        var headerRemarks = responseRows.Select(row =>
        {
            var d = (IDictionary<string, object?>)row;   // typed (not dynamic) so LINQ / TryGetValue / ToDictionary compile
            string remark = "";
            foreach (var pass in new[] { 0, 1 })
            {
                foreach (var kv in d)
                {
                    if (remark != "" || kv.Value == null || kv.Value == DBNull.Value) continue;
                    var name = kv.Key;
                    var match = pass == 0
                        ? name.Contains("overall", StringComparison.OrdinalIgnoreCase) && name.Contains("remark", StringComparison.OrdinalIgnoreCase)
                        : name.Contains("remark", StringComparison.OrdinalIgnoreCase);
                    if (match) remark = (Convert.ToString(kv.Value) ?? "").Trim();
                }
            }
            return (ResponseId: GetLong(d, "ResponseId"), Remark: remark);
        }).ToList();

        foreach (var company in companies.Where(x => x.ResponseId > 0))
        {
            company.Details = details.Where(d => d.ResponseId == company.ResponseId).Select(d => d.Item).ToList();

            string Field(params string[] codes) =>
                fields.Where(f => f.ResponseId == company.ResponseId && codes.Contains(f.Code))
                    .Select(f => f.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";

            company.PremiumInclGst = Field("PREMIUM_INCL_GST");
            company.Capacity = Field("BAGIC_CAPACITY", "CAPACITY", "YOUR_CAPACITY");

            var companyResponseIds = heads
                .Where(h => h.CompanyId == company.CompanyId && h.ResponseId > 0)
                .OrderByDescending(h => h.ResponseDate)
                .ThenByDescending(h => h.ResponseId)
                .Select(h => h.ResponseId)
                .Distinct()
                .ToList();
            var remarkField = companyResponseIds
                .SelectMany(responseId => fields.Where(f => f.ResponseId == responseId &&
                    f.Code.Contains("OVERALL", StringComparison.OrdinalIgnoreCase) &&
                    f.Code.Contains("REMARK", StringComparison.OrdinalIgnoreCase)))
                .FirstOrDefault();
            var hasRemarkField = remarkField.ResponseId > 0;
            var headerRemark = companyResponseIds
                .Select(responseId => headerRemarks.FirstOrDefault(h => h.ResponseId == responseId).Remark)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? "";
            company.OverallRemark = hasRemarkField
                ? remarkField.Value
                : headerRemark;
            company.Fields = fields.Where(f => f.ResponseId == company.ResponseId)
                .GroupBy(f => f.Code)
                .ToDictionary(g => g.Key,
                    g => g.Select(x => x.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "",
                    StringComparer.OrdinalIgnoreCase);
        }

        return companies;
    }

    public async Task MarkGeneratedAsync(long quotationId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);
        await db.ExecuteAsync(new CommandDefinition(
            "EXEC [C358413_imguru].[SP_MarkEAR_Above_Quotation_Detail_Generated] @QuotationId",
            new { QuotationId = quotationId },
            commandType: CommandType.Text,
            cancellationToken: ct));
    }

    public async Task<IReadOnlyDictionary<int, string>> GetStateNamesAsync(CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);
        return await GetStateNamesAsync(db, ct);
    }

    private static async Task<IReadOnlyDictionary<int, string>> GetStateNamesAsync(SqlConnection db, CancellationToken ct)
    {
        var rows = await db.QueryAsync<dynamic>(new CommandDefinition(
            "EXEC [dbo].[SelectState]",
            commandType: CommandType.Text,
            cancellationToken: ct));

        var dict = new Dictionary<int, string>();
        foreach (var row in rows)
        {
            var d = AsDictionary(row);
            var id = GetInt(d, "PK_StateID");
            if (id > 0) dict[id] = GetString(d, "Statename");
        }
        return dict;
    }

    private static async Task<string> GetUniqueNumberFromEarHeaderAsync(
        SqlConnection db, long quoteId, CancellationToken ct)
    {
        // Search every plausible EAR/Engineering header table. Some installations expose
        // the UniqueNumber on a different header table than the first metadata match.
        const string metadataSql = @"
SELECT
       QUOTENAME(s.name) + '.' + QUOTENAME(t.name) AS TableName,
       QUOTENAME(qc.name) AS QuoteColumn
FROM sys.tables t
INNER JOIN sys.schemas s ON s.schema_id = t.schema_id
INNER JOIN sys.columns uc ON uc.object_id = t.object_id AND uc.name = 'UniqueNumber'
INNER JOIN sys.columns qc ON qc.object_id = t.object_id
WHERE (t.name LIKE '%Ear%' OR t.name LIKE '%Engineering%')
  AND qc.name IN ('PK_QuoteID','PK_QuoteId','QuoteID','QuoteId')
ORDER BY CASE
    WHEN t.name LIKE '%Above%Risk%' THEN 0
    WHEN t.name LIKE '%Header%' THEN 1
    ELSE 2
END, t.name;";

        var candidates = await db.QueryAsync<dynamic>(
            new CommandDefinition(metadataSql, cancellationToken: ct));
        foreach (var candidate in candidates)
        {
            var values = (IDictionary<string, object>)candidate;
            var tableName = values.TryGetValue("TableName", out var tableValue)
                ? Convert.ToString(tableValue) ?? string.Empty
                : string.Empty;
            var quoteColumn = values.TryGetValue("QuoteColumn", out var columnValue)
                ? Convert.ToString(columnValue) ?? string.Empty
                : string.Empty;
            if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(quoteColumn))
                continue;

            var sql = $"SELECT TOP (1) UniqueNumber FROM {tableName} WHERE {quoteColumn} = @QuoteId AND NULLIF(LTRIM(RTRIM(UniqueNumber)), '') IS NOT NULL;";
            var value = await db.ExecuteScalarAsync<string?>(
                new CommandDefinition(sql, new { QuoteId = quoteId }, cancellationToken: ct));
            if (!string.IsNullOrWhiteSpace(value))
                return value.Trim();
        }

        return string.Empty;
    }

    private static IDictionary<string, object?> AsDictionary(object row)
        => (IDictionary<string, object?>)row;

    private static string GetString(IDictionary<string, object?> row, string key, string fallback = "")
        => row.TryGetValue(key, out var value) && value != null ? Convert.ToString(value) ?? fallback : fallback;

    private static decimal GetDecimal(IDictionary<string, object?> row, string key)
    {
        if (!row.TryGetValue(key, out var value) || value == null || value == DBNull.Value) return 0m;
        return decimal.TryParse(Convert.ToString(value), out var d) ? d : 0m;
    }

    private static long GetLong(IDictionary<string, object?> row, string key)
    {
        if (!row.TryGetValue(key, out var value) || value == null || value == DBNull.Value) return 0L;
        return long.TryParse(Convert.ToString(value), out var l) ? l : 0L;
    }

    private static int GetInt(IDictionary<string, object?> row, string key)
    {
        if (!row.TryGetValue(key, out var value) || value == null || value == DBNull.Value) return 0;
        return int.TryParse(Convert.ToString(value), out var i) ? i : 0;
    }

    private static DateTime? GetDate(IDictionary<string, object?> row, string key)
    {
        if (!row.TryGetValue(key, out var value) || value == null || value == DBNull.Value) return null;
        return DateTime.TryParse(Convert.ToString(value), out var d) ? d : null;
    }

    private static string FormatDateRange(DateTime? from, DateTime? to)
    {
        string f = from.HasValue ? from.Value.ToString("dd-MMM-yyyy") : "";
        string t = to.HasValue ? to.Value.ToString("dd-MMM-yyyy") : "";
        if (string.IsNullOrEmpty(f) && string.IsNullOrEmpty(t)) return "";
        if (string.IsNullOrEmpty(f)) return t;
        if (string.IsNullOrEmpty(t)) return f;
        return f + " to " + t + " (Both Days Inclusive)";
    }

    private static string FormatMonths(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        return value.Trim() + " Month" + (value.Trim() == "1" ? "" : "s");
    }
}