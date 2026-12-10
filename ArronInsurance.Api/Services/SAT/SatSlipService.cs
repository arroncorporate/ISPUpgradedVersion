using System.Globalization;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ArronInsurance.Api.Services;

public sealed class SatSlipService : ISatSlipService
{
    private readonly ISatService _sat;
    private readonly InsuranceDbContext _db;

    public SatSlipService(ISatService sat, InsuranceDbContext db)
    {
        _sat = sat;
        _db = db;
    }

    public async Task<SatSlipResponse?> GetSlipAsync(long quotationId)
    {
        var quote = await _sat.GetQuotationAsync(quotationId);
        if (quote is null)
            return null;

        var allClauses = await _sat.GetClausesAsync();

        // ClausesRequired is a CSV of clause IDs — same convention the legacy
        // SAT_GenerateSlip.aspx.cs used in BuildClausesInline()/btnWord_Click/BuildExcelExport.
        var selectedIds = (quote.ClausesRequired ?? string.Empty)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var clauseNames = allClauses
            .Where(clause => selectedIds.Contains(clause.ClauseId.ToString(CultureInfo.InvariantCulture)))
            .Select(clause => clause.ClauseName)
            .ToArray();

        return new SatSlipResponse(quote, clauseNames);
    }

    // =====================================================================
    //  ADD TO COMPARE  (insurer responses to the SAT RFQ)
    //  Tables belong to the common insurance-company RFQ module (dbo schema):
    //  RFQ_InsuranceCompany_Assignment -> _Response -> _Response_Detail / _Response_Field.
    //  One entry per insurance company; when several recipients of one company were mailed,
    //  the answered assignment (latest response) is shown.
    //  SAT keys only off QuotationId (the slip page sends QuoteId = QuotationId when assigning).
    // =====================================================================
    private sealed record HeadRow(
        long AssignmentId, int CompanyId, string Email, DateTime? SentDate,
        string AssignmentStatus, long ResponseId, string ResponseStatus, DateTime? ResponseDate);

    private static string Str(SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)?.Trim() ?? "";
    }

    private static long Lng(SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? 0 : Convert.ToInt64(r.GetValue(i), CultureInfo.InvariantCulture);
    }

    private static DateTime? Dt(SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? null : Convert.ToDateTime(r.GetValue(i), CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<SatRfqComparisonCompanyDto>> GetRfqComparisonAsync(long quotationId)
    {
        await using var conn = new SqlConnection(_db.Database.GetConnectionString());
        await conn.OpenAsync();

        // ---- one row per assignment (company + recipient) with its response, if any ----
        var rows = new List<HeadRow>();
        await using (var cmd = new SqlCommand(@"
SELECT a.AssignmentId, a.Ins_CompanyId, a.RecipientEmail, a.SentDate, a.Status AS AssignmentStatus,
       r.ResponseId, r.ResponseStatus, r.CreatedDate AS ResponseCreated, r.UpdatedDate AS ResponseUpdated
FROM dbo.RFQ_InsuranceCompany_Assignment a
LEFT JOIN dbo.RFQ_InsuranceCompany_Response r ON r.AssignmentId = a.AssignmentId
WHERE a.QuotationId = @N AND a.ProductCode = 'SAT'
ORDER BY a.Ins_CompanyId, a.SentDate DESC, a.AssignmentId DESC", conn))
        {
            cmd.Parameters.AddWithValue("@N", quotationId);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                rows.Add(new HeadRow(
                    Lng(r, "AssignmentId"),
                    (int)Lng(r, "Ins_CompanyId"),
                    Str(r, "RecipientEmail"),
                    Dt(r, "SentDate"),
                    Str(r, "AssignmentStatus"),
                    Lng(r, "ResponseId"),
                    Str(r, "ResponseStatus"),
                    Dt(r, "ResponseUpdated") ?? Dt(r, "ResponseCreated")));
            }
        }

        var companies = new List<SatRfqComparisonCompanyDto>();
        foreach (var g in rows.GroupBy(x => x.CompanyId).OrderBy(x => x.Key))
        {
            var best = g.Where(x => x.ResponseId > 0).OrderByDescending(x => x.ResponseDate).FirstOrDefault() ?? g.First();
            companies.Add(new SatRfqComparisonCompanyDto
            {
                CompanyId = g.Key,
                AssignmentId = best.AssignmentId,
                ResponseId = best.ResponseId,
                ResponseStatus = best.ResponseId > 0 ? best.ResponseStatus : best.AssignmentStatus,
                SentDate = g.Min(x => x.SentDate),
                ResponseDate = best.ResponseId > 0 ? best.ResponseDate : null,
                RecipientEmails = string.Join(", ", g.Select(x => x.Email)
                    .Where(e => !string.IsNullOrWhiteSpace(e)).Distinct(StringComparer.OrdinalIgnoreCase))
            });
        }

        var ids = companies.Where(c => c.ResponseId > 0).Select(c => c.ResponseId).Distinct().ToList();
        if (ids.Count == 0) return companies;

        var inList = string.Join(",", ids.Select((_, i) => "@R" + i));
        void BindIds(SqlCommand c) { for (var i = 0; i < ids.Count; i++) c.Parameters.AddWithValue("@R" + i, ids[i]); }

        // ---- item-wise answers ----
        var details = new List<(long ResponseId, SatRfqComparisonDetailDto Item)>();
        await using (var cmd = new SqlCommand($@"
SELECT ResponseId, SectionCode, ItemKey, ItemDescription, Agreed, Remark
FROM dbo.RFQ_InsuranceCompany_Response_Detail
WHERE ResponseId IN ({inList}) ORDER BY ResponseDetailId", conn))
        {
            BindIds(cmd);
            await using var r = await cmd.ExecuteReaderAsync();
            var agreedOrdinal = r.GetOrdinal("Agreed");
            while (await r.ReadAsync())
            {
                details.Add((Lng(r, "ResponseId"), new SatRfqComparisonDetailDto
                {
                    SectionCode = Str(r, "SectionCode"),
                    ItemKey = Str(r, "ItemKey"),
                    ItemDescription = Str(r, "ItemDescription"),
                    Agreed = r.IsDBNull(agreedOrdinal) ? null : Convert.ToBoolean(r.GetValue(agreedOrdinal)),
                    Remark = Str(r, "Remark")
                }));
            }
        }

        // ---- response fields (premium incl. GST, capacity ...) ----
        var fields = new List<(long ResponseId, string Code, string Value)>();
        await using (var cmd = new SqlCommand($@"
SELECT ResponseId, FieldCode, FieldValue
FROM dbo.RFQ_InsuranceCompany_Response_Field WHERE ResponseId IN ({inList})", conn))
        {
            BindIds(cmd);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                fields.Add((Lng(r, "ResponseId"), Str(r, "FieldCode").ToUpperInvariant(), Str(r, "FieldValue")));
        }

        // ---- the portal saves the Overall Remark on the response record itself (not as a response field) ----
        // Read whichever "...Remark..." column the response table has, preferring one named "overall".
        var headerRemarks = new List<(long ResponseId, string Remark)>();
        await using (var cmd = new SqlCommand(
            $"SELECT * FROM dbo.RFQ_InsuranceCompany_Response WHERE ResponseId IN ({inList})", conn))
        {
            BindIds(cmd);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var remark = "";
                for (var pass = 0; pass < 2 && remark == ""; pass++)
                    for (var i = 0; i < r.FieldCount && remark == ""; i++)
                    {
                        var name = r.GetName(i);
                        var match = pass == 0
                            ? name.Contains("overall", StringComparison.OrdinalIgnoreCase) && name.Contains("remark", StringComparison.OrdinalIgnoreCase)
                            : name.Contains("remark", StringComparison.OrdinalIgnoreCase);
                        if (match && !r.IsDBNull(i)) remark = (Convert.ToString(r.GetValue(i)) ?? "").Trim();
                    }
                headerRemarks.Add((Lng(r, "ResponseId"), remark));
            }
        }

        foreach (var c in companies.Where(x => x.ResponseId > 0))
        {
            c.Details = details.Where(d => d.ResponseId == c.ResponseId).Select(d => d.Item).ToList();

            string Field(params string[] codes) =>
                fields.Where(f => f.ResponseId == c.ResponseId && codes.Contains(f.Code))
                      .Select(f => f.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";

            c.PremiumInclGst = Field("PREMIUM_INCL_GST");
            c.Capacity = Field("BAGIC_CAPACITY", "CAPACITY", "YOUR_CAPACITY");

            // Overall Remark is saved on the response header; the field table is only a fallback.
            var fieldRemark = Field("OVERALL_REMARK", "OVERALL_REMARKS");
            c.OverallRemark = !string.IsNullOrWhiteSpace(fieldRemark)
                ? fieldRemark
                : headerRemarks.Where(h => h.ResponseId == c.ResponseId)
                               .Select(h => h.Remark).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";

            c.Fields = fields.Where(f => f.ResponseId == c.ResponseId)
                .GroupBy(f => f.Code)
                .ToDictionary(g => g.Key,
                              g => g.Select(x => x.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "",
                              StringComparer.OrdinalIgnoreCase);
        }

        return companies;
    }
}