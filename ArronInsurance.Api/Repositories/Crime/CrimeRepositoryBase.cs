using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using ArronInsurance.Api.Crime.DTOs;

namespace ArronInsurance.Api.Crime.Repositories;

/// <summary>
/// Shared ADO.NET plumbing for the two Crime repositories (connection, named-parameter procedure calls, readers,
/// and the loaders both the Master page and the Generate Slip page use). Data access only - no business rules.
/// All procedures / tables are the NEW Crime_* objects from Crime_Module_Database.sql (nothing from PEEI).
/// </summary>
public abstract class CrimeRepositoryBase
{
    protected const string Schema = "C358413_imguru";
    protected static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Stored procedure names - change them here only.</summary>
    protected static class Sp
    {
        public const string CoverageMaster = Schema + ".sp_getAll_Crime_Coverage_Master";

        public const string HeaderInsert = Schema + ".sp_insert_Crime_QuotationHeader_Master";
        public const string HeaderUpdate = Schema + ".sp_update_Crime_QuotationHeader_Master";
        public const string MasterInsert = Schema + ".sp_insert_Crime_Quotation_Master";
        public const string MasterUpdate = Schema + ".sp_update_Crime_Quotation_Master";

        public const string LocationInsert = Schema + ".sp_insert_Crime_Location_Wise";
        public const string LocationGet = Schema + ".sp_get_Crime_Location_Wise";
        public const string LocationDelete = Schema + ".sp_delete_Crime_Location_Wise_byQuotationId";

        public const string AnnexureInsert = Schema + ".sp_insert_Crime_Annexure_Detail";
        public const string AnnexureGet = Schema + ".sp_get_Crime_Annexure_byQuotationId";

        public const string CoverageInsert = Schema + ".sp_insert_Crime_Quotation_Coverage";
        public const string CoverageGet = Schema + ".sp_get_Crime_Quotation_Coverage_byQuotationId";
        public const string CoverageDelete = Schema + ".sp_delete_Crime_Quotation_Coverage_byQuotationId";

        public const string NoteInsert = Schema + ".sp_insert_Crime_Quotation_Note";
        public const string NoteGet = Schema + ".sp_get_Crime_Quotation_Note_byQuotationId";
        public const string NoteDelete = Schema + ".sp_delete_Crime_Quotation_Note_byQuotationId";

        public const string QuotationByQuotationId = Schema + ".sp_get_Crime_Quotation_byQuotationId";
        public const string QuotationIdByQuote = Schema + ".sp_get_Crime_QuotationId_byQuoteId";
        public const string QuoteIdByQuotation = Schema + ".sp_get_Crime_QuoteId_byQuotationId";
        public const string QuoteNumber = Schema + ".sp_get_Crime_QuoteNumber";

        public const string QuoteList = Schema + ".sp_getAll_Crime_Quotation_ForList";
        public const string DeleteQuotation = Schema + ".sp_delete_Crime_Quotation";
        public const string MarkSlipGenerated = Schema + ".sp_mark_Crime_SlipGenerated";
        public const string SlipHeader = Schema + ".sp_get_Crime_Slip_Header";
    }

    private readonly IConfiguration _configuration;
    protected CrimeRepositoryBase(IConfiguration configuration) => _configuration = configuration;

    private string ConnectionString =>
        _configuration.GetConnectionString("InsuranceDb")
        ?? throw new InvalidOperationException("InsuranceDb connection string is not configured.");

    // =====================================================================
    //  CONNECTION / COMMAND HELPERS
    // =====================================================================
    protected async Task<SqlConnection> OpenAsync()
    {
        var con = new SqlConnection(ConnectionString);
        await con.OpenAsync();
        return con;
    }

    /// <summary>Command for one of the Crime procedures. Parameters are bound BY NAME ("@Name", value); null -> DBNull.</summary>
    protected static SqlCommand Cmd(SqlConnection con, SqlTransaction? tx, string sp, params (string Name, object? Value)[] ps)
    {
        var cmd = new SqlCommand(sp, con, tx) { CommandType = CommandType.StoredProcedure };
        foreach (var (name, value) in ps) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    /// <summary>Runs a procedure that ends with RETURN SCOPE_IDENTITY() and gives back that number.</summary>
    protected static async Task<long> ExecReturnAsync(SqlCommand cmd)
    {
        var rv = cmd.Parameters.Add("@RETURN_VALUE", SqlDbType.Int);
        rv.Direction = ParameterDirection.ReturnValue;
        await cmd.ExecuteNonQueryAsync();
        return rv.Value is int i ? i : 0;
    }

    protected async Task<List<T>> QueryAsync<T>(string sp, Func<IDataRecord, T> map, params (string Name, object? Value)[] ps)
    {
        await using var con = await OpenAsync();
        await using var cmd = Cmd(con, null, sp, ps);
        await using var rd = await cmd.ExecuteReaderAsync();
        var list = new List<T>();
        while (await rd.ReadAsync()) list.Add(map(rd));
        return list;
    }

    protected async Task<T?> QueryFirstAsync<T>(string sp, Func<IDataRecord, T> map, params (string Name, object? Value)[] ps) where T : class
    {
        await using var con = await OpenAsync();
        await using var cmd = Cmd(con, null, sp, ps);
        await using var rd = await cmd.ExecuteReaderAsync();
        return await rd.ReadAsync() ? map(rd) : null;
    }

    /// <summary>
    /// For the SHARED legacy procedures (client lookup, e-mail search) whose parameter names are not known here:
    /// the names are discovered once from SQL Server and the values are bound by POSITION; extra parameters get NULL.
    /// </summary>
    protected async Task<List<T>> QueryPositionalAsync<T>(string sp, Func<IDataRecord, T> map, params object?[] values)
    {
        await using var con = await OpenAsync();
        sp = await ResolveSpAsync(con, sp);
        await using var cmd = new SqlCommand(sp, con) { CommandType = CommandType.StoredProcedure };
        SqlCommandBuilder.DeriveParameters(cmd);
        var i = 0;
        foreach (SqlParameter p in cmd.Parameters)
        {
            if (p.Direction == ParameterDirection.ReturnValue) continue;
            p.Value = i < values.Length ? values[i] ?? DBNull.Value : DBNull.Value;
            i++;
        }
        await using var rd = await cmd.ExecuteReaderAsync();
        var list = new List<T>();
        while (await rd.ReadAsync()) list.Add(map(rd));
        return list;
    }

    protected async Task<object?> ScalarAsync(string sp, params (string Name, object? Value)[] ps)
    {
        await using var con = await OpenAsync();
        await using var cmd = Cmd(con, null, sp, ps);
        var v = await cmd.ExecuteScalarAsync();
        return v is DBNull ? null : v;
    }

    // The common e-mail search procedure may live in another schema (e.g. dbo): find the real one by name.
    private static readonly ConcurrentDictionary<string, string> SpNameCache = new();

    protected static async Task<string> ResolveSpAsync(SqlConnection con, string sp)
    {
        if (SpNameCache.TryGetValue(sp, out var known)) return known;
        var shortName = sp.Split('.').Last().Trim('[', ']');
        await using var cmd = new SqlCommand(
            @"SELECT TOP 1 '[' + SCHEMA_NAME(schema_id) + '].[' + name + ']'
              FROM sys.procedures WHERE name = @N
              ORDER BY CASE WHEN SCHEMA_NAME(schema_id) = @S THEN 0 ELSE 1 END", con);
        cmd.Parameters.AddWithValue("@N", shortName);
        cmd.Parameters.AddWithValue("@S", Schema);
        var found = await cmd.ExecuteScalarAsync() as string;
        var resolved = found ?? sp;                  // not found anywhere: keep the original so the real error shows
        SpNameCache[sp] = resolved;
        return resolved;
    }

    // =====================================================================
    //  SHARED LOADERS (Master page edit mode + Generate Slip page)
    // =====================================================================
    /// <summary>Locations of a quotation, each with its annexure rows and its note.</summary>
    protected async Task<List<CrimeLocationDto>> LoadLocationsAsync(long quotationId)
    {
        var p = new (string, object?)[] { ("@quotationId", quotationId) };

        var list = await QueryAsync(Sp.LocationGet, r => new CrimeLocationDto
        {
            Id = GetLong(r, "Crime_Location_Wise_ID"),
            LocationNo = GetString(r, "Crime_Location"),
            CompanyName = GetString(r, "Crime_CompanyName"),
            InsuredName = GetString(r, "Crime_Insured_Name"),
            BusinessDescription = GetString(r, "Crime_BusinessDescription"),
            Address = GetString(r, "Crime_Address"),
            Territory = GetString(r, "Crime_Territory"),
            LimitOfIndemnity = GetDecimal(r, "Crime_LimitOfIndemnity"),
            LimitBasis = GetString(r, "Crime_LimitBasis"),
            LimitText = GetString(r, "Crime_LimitOfIndemnity_Text")
        }, p);
        if (list.Count == 0) return list;

        var annex = await QueryAsync(Sp.AnnexureGet, r => new
        {
            LocId = GetLong(r, "Crime_Location_Wise_ID"),
            Row = new CrimeAnnexureRowDto { Description = GetString(r, "Crime_Description"), Remarks = GetString(r, "Crime_Remarks") }
        }, p);
        var notes = await LoadNotesAsync(quotationId);

        foreach (var l in list)
        {
            l.Annexure = annex.Where(a => a.LocId == l.Id).Select(a => a.Row).ToList();
            l.Note = string.Join("\n", notes.Where(n => n.LocationId == l.Id).Select(n => n.Text));
        }
        return list;
    }

    /// <summary>Coverage lines saved for the quotation (whole-quotation lines only).</summary>
    protected Task<List<CrimeCoverageLineDto>> LoadCoverageLinesAsync(long quotationId) =>
        QueryAsync(Sp.CoverageGet, r => new {
            LocId = GetNullableLong(r, "Crime_Location_Wise_ID"),
            Line = new CrimeCoverageLineDto
            {
                CoverageId = GetNullableInt(r, "Crime_CoverageId"),
                ParentId = GetNullableInt(r, "Crime_ParentId"),
                Text = GetString(r, "Crime_CoverageText"),
                SortOrder = GetInt(r, "Crime_SortOrder")
            }
        }, ("@quotationId", quotationId))
        .ContinueWith(t => t.Result.Where(x => x.LocId == null).Select(x => x.Line).ToList());

    /// <summary>All notes of the quotation: LocationId null = quotation level note.</summary>
    protected Task<List<(long? LocationId, string Text)>> LoadNotesAsync(long quotationId) =>
        QueryAsync(Sp.NoteGet, r => (GetNullableLong(r, "Crime_Location_Wise_ID"), GetString(r, "Crime_NoteText")),
            ("@quotationId", quotationId));

    // =====================================================================
    //  READER HELPERS
    // =====================================================================
    protected static int Ord(IDataRecord r, string name)
    {
        for (var i = 0; i < r.FieldCount; i++)
            if (string.Equals(r.GetName(i), name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
    protected static string GetString(IDataRecord r, string n) { var i = Ord(r, n); return i < 0 || r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), Inv)!.Trim(); }
    protected static int GetInt(IDataRecord r, string n) { var i = Ord(r, n); return i < 0 || r.IsDBNull(i) ? 0 : Convert.ToInt32(r.GetValue(i), Inv); }
    protected static long GetLong(IDataRecord r, string n) { var i = Ord(r, n); return i < 0 || r.IsDBNull(i) ? 0L : Convert.ToInt64(r.GetValue(i), Inv); }
    protected static decimal GetDecimal(IDataRecord r, string n) { var i = Ord(r, n); return i < 0 || r.IsDBNull(i) ? 0m : Convert.ToDecimal(r.GetValue(i), Inv); }
    protected static int? GetNullableInt(IDataRecord r, string n) { var i = Ord(r, n); return i < 0 || r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i), Inv); }
    protected static long? GetNullableLong(IDataRecord r, string n) { var i = Ord(r, n); return i < 0 || r.IsDBNull(i) ? null : Convert.ToInt64(r.GetValue(i), Inv); }
    protected static DateTime? GetNullableDate(IDataRecord r, string n) { var i = Ord(r, n); return i < 0 || r.IsDBNull(i) ? null : Convert.ToDateTime(r.GetValue(i), Inv); }
    protected static bool GetBool(IDataRecord r, string n)
    {
        var i = Ord(r, n); if (i < 0 || r.IsDBNull(i)) return false;
        var v = r.GetValue(i);
        return v is bool b ? b : Convert.ToString(v, Inv) is "1" or "True" or "true";
    }

    protected static string Left(string? s, int n) { s = (s ?? "").Trim(); return s.Length > n ? s[..n] : s; }
}