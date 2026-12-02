using System.Data;
using Microsoft.Data.SqlClient;
using ArronInsurance.Api.Crime.DTOs;

namespace ArronInsurance.Api.Crime.Repositories;

/// <summary>
/// Crime Master page data access. Uses ONLY the new Crime_* procedures from Crime_Module_Database.sql.
/// Shared helpers (connection, readers, location / coverage / note loaders) live in CrimeRepositoryBase.
/// </summary>
public class Crime_Risk_Calc_Repository : CrimeRepositoryBase, ICrime_Risk_Calc_Repository
{
    public Crime_Risk_Calc_Repository(IConfiguration configuration) : base(configuration) { }

    // =====================================================================
    //  LOOKUPS
    // =====================================================================
    // Shared master tables (same ones PEEI reads): entity list and the companies of an entity.
    private const string TblListedEntity = "[" + Schema + "].[ListedEntityMaster]";        // ID, ListedEntity
    private const string TblEntityMigration = "[" + Schema + "].[EntityMigrationMaster]";  // ID, ListedEntityId, CoCode, EntityName
    private const string SpClientByLocation = Schema + ".SP_Get_Premium_Registration_Master_ClientDetail_ByLocation";

    /// <summary>Client Information : Entity dropdown.</summary>
    public async Task<List<CrimeListedEntityDto>> GetListedEntitiesAsync()
    {
        await using var con = await OpenAsync();
        await using var cmd = new SqlCommand($"SELECT ID, ListedEntity FROM {TblListedEntity} ORDER BY ListedEntity", con);
        await using var rd = await cmd.ExecuteReaderAsync();
        var list = new List<CrimeListedEntityDto>();
        while (await rd.ReadAsync()) list.Add(new CrimeListedEntityDto { Id = GetInt(rd, "ID"), ListedEntity = GetString(rd, "ListedEntity") });
        return list;
    }

    /// <summary>Client Information : Company code / Company Name list of the selected entity.</summary>
    public async Task<List<CrimeCompanyCodeDto>> GetCompanyCodesAsync(int entityId)
    {
        await using var con = await OpenAsync();
        await using var cmd = new SqlCommand($"SELECT CoCode, EntityName FROM {TblEntityMigration} WHERE ListedEntityId = @E ORDER BY EntityName", con);
        cmd.Parameters.AddWithValue("@E", entityId);
        await using var rd = await cmd.ExecuteReaderAsync();
        var list = new List<CrimeCompanyCodeDto>();
        while (await rd.ReadAsync()) list.Add(new CrimeCompanyCodeDto { Id = GetString(rd, "CoCode"), CompanyName = GetString(rd, "EntityName") });
        return list;
    }

    /// <summary>Registered client record of the entity name (optional - ClientId / GroupId stay 0 when there is none).</summary>
    public async Task<CrimeClientDto?> FindClientAsync(int locationId, string clientName)
    {
        var rows = await QueryPositionalAsync(SpClientByLocation, r => new CrimeClientDto
        {
            ClientId = GetLong(r, "PK_ClientID"),
            GroupId = GetLong(r, "FK_GroupID"),
            ClientName = GetString(r, "ClientName")
        }, locationId, clientName);
        return rows.FirstOrDefault();
    }

    public Task<List<CrimeCoverageMasterDto>> GetCoverageMasterAsync() =>
        QueryAsync(Sp.CoverageMaster, r => new CrimeCoverageMasterDto
        {
            Id = GetInt(r, "Crime_CoverageId"),
            ParentId = GetNullableInt(r, "Crime_ParentId"),
            Name = GetString(r, "Crime_CoverageName"),
            SortOrder = GetInt(r, "Crime_SortOrder"),
            IsDefault = GetBool(r, "Crime_IsDefault")
        });

    // =====================================================================
    //  SAVE  (one transaction: header + policy + coverage + notes + locations + annexure)
    // =====================================================================
    public async Task<(long QuotationId, long QuoteId)> SaveQuotationAsync(CrimeSavePackage k, CrimeCaller caller)
    {
        await using var con = await OpenAsync();
        await using var tx = (SqlTransaction)await con.BeginTransactionAsync();
        try
        {
            long quoteId;
            long quotationId = k.QuotationId;

            if (quotationId <= 0)
            {
                quoteId = await InsertHeaderAsync(con, tx, k, caller);                 // also creates QuoteNumber
                quotationId = await InsertMasterAsync(con, tx, k, caller, quoteId);
            }
            else
            {
                quoteId = await QuoteIdAsync(con, tx, quotationId);
                if (quoteId <= 0) throw new InvalidOperationException("Quotation " + quotationId + " was not found.");
                await UpdateHeaderAsync(con, tx, k, caller, quoteId);
                await UpdateMasterAsync(con, tx, k, caller, quoteId, quotationId);
            }

            // quote number: created on the first save, kept on every later save (same rule as PEEI)
            await AssignQuoteNumberAsync(con, tx, quoteId, k.FirstCompanyCode);

            await ReplaceChildrenAsync(con, tx, k, caller, quotationId, quoteId);

            await tx.CommitAsync();
            return (quotationId, quoteId);
        }
        catch
        {
            try { await tx.RollbackAsync(); } catch { /* ignore rollback failure */ }
            throw;
        }
    }

    private static async Task<long> InsertHeaderAsync(SqlConnection con, SqlTransaction tx, CrimeSavePackage k, CrimeCaller c)
    {
        await using var cmd = Cmd(con, tx, Sp.HeaderInsert,
            ("@Crime_Cdate", DateTime.Now),
            ("@Crime_ClientType", "Corporate"),
            ("@Crime_InsuredName", Left(k.InsuredName, 4000)),
            ("@Crime_Address", k.Address),
            ("@FK_ClientID", k.Client.ClientId), ("@FK_GroupID", k.Client.GroupId), ("@FK_PlantID", 0),
            ("@ProductID", c.ProductId),
            ("@FK_LocationID", c.LocationId),
            ("@fk_LoginId", c.LoginId),
            ("@Crime_ModifiedDate", DateTime.Now),
            ("@Crime_Status", true));
        var id = await ExecReturnAsync(cmd);
        if (id <= 0) throw new InvalidOperationException("Quotation header could not be created.");
        return id;
    }

    private static async Task UpdateHeaderAsync(SqlConnection con, SqlTransaction tx, CrimeSavePackage k, CrimeCaller c, long quoteId)
    {
        await using var cmd = Cmd(con, tx, Sp.HeaderUpdate,
            ("@quoteId", quoteId),
            ("@Crime_ClientType", "Corporate"),
            ("@Crime_InsuredName", Left(k.InsuredName, 4000)),
            ("@Crime_Address", k.Address),
            ("@FK_ClientID", k.Client.ClientId), ("@FK_GroupID", k.Client.GroupId), ("@FK_PlantID", 0),
            ("@ProductID", c.ProductId),
            ("@fk_LoginId", c.LoginId),
            ("@Crime_ModifiedDate", DateTime.Now),
            ("@Crime_Status", true));
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<long> InsertMasterAsync(SqlConnection con, SqlTransaction tx, CrimeSavePackage k, CrimeCaller c, long quoteId)
    {
        await using var cmd = Cmd(con, tx, Sp.MasterInsert,
            ("@Crime_QuoteId", quoteId),
            ("@Crime_Cdate", DateTime.Now),
            ("@Crime_PolicyType", Left(k.PolicyType, 200)),
            ("@Crime_PolicyFrom", k.PolicyFrom),
            ("@Crime_PolicyTo", k.PolicyTo),
            ("@Crime_Entity", k.EntityId),
            ("@Crime_Cocode_CoName", k.CompanyCodeNames),
            ("@Crime_CompanyName", k.CompanyNames),
            ("@FK_LocationID", c.LocationId));
        var id = await ExecReturnAsync(cmd);
        if (id <= 0) throw new InvalidOperationException("Quotation could not be created.");
        return id;
    }

    private static async Task UpdateMasterAsync(SqlConnection con, SqlTransaction tx, CrimeSavePackage k, CrimeCaller c, long quoteId, long quotationId)
    {
        await using var cmd = Cmd(con, tx, Sp.MasterUpdate,
            ("@quotationId", quotationId),
            ("@Crime_QuoteId", quoteId),
            ("@Crime_PolicyType", Left(k.PolicyType, 200)),
            ("@Crime_PolicyFrom", k.PolicyFrom),
            ("@Crime_PolicyTo", k.PolicyTo),
            ("@Crime_Entity", k.EntityId),
            ("@Crime_Cocode_CoName", k.CompanyCodeNames),
            ("@Crime_CompanyName", k.CompanyNames),
            ("@FK_LocationID", c.LocationId));
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>Delete + re-insert coverage, notes, locations and their annexure rows (same approach as PEEI locations).</summary>
    private static async Task ReplaceChildrenAsync(SqlConnection con, SqlTransaction tx, CrimeSavePackage k, CrimeCaller c, long quotationId, long quoteId)
    {
        // clear (location delete also removes annexure rows and location-wise coverage / notes)
        await using (var d1 = Cmd(con, tx, Sp.LocationDelete, ("@quotationId", quotationId))) await d1.ExecuteNonQueryAsync();
        await using (var d2 = Cmd(con, tx, Sp.CoverageDelete, ("@quotationId", quotationId))) await d2.ExecuteNonQueryAsync();
        await using (var d3 = Cmd(con, tx, Sp.NoteDelete, ("@quotationId", quotationId))) await d3.ExecuteNonQueryAsync();

        // coverage (whole quotation)
        int order = 0;
        foreach (var cv in k.Coverage)
        {
            await using var cmd = Cmd(con, tx, Sp.CoverageInsert,
                ("@Crime_QuotationId", quotationId),
                ("@Crime_Location_Wise_ID", null),
                ("@Crime_CoverageId", cv.CoverageId),
                ("@Crime_ParentId", cv.ParentId),
                ("@Crime_CoverageText", Left(cv.Text, 1000)),
                ("@Crime_SortOrder", cv.SortOrder > 0 ? cv.SortOrder : ++order));
            await cmd.ExecuteNonQueryAsync();
        }

        // quotation level notes
        foreach (var note in k.Notes)
            await InsertNoteAsync(con, tx, quotationId, null, note, c.LoginId);

        // locations (+ annexure rows + location note)
        int sr = 0;
        foreach (var l in k.Locations)
        {
            sr++;
            long locId;
            await using (var cmd = Cmd(con, tx, Sp.LocationInsert,
                ("@Crime_QuotationId", quotationId),
                ("@Crime_QuoteId", quoteId),
                ("@Crime_SrNo", sr),
                ("@Crime_Location", Left(l.LocationNo, 200)),
                ("@Crime_Location_Name", Left("Location " + l.LocationNo, 500)),
                ("@Crime_CompanyName", Left(l.CompanyName, 500)),
                ("@Crime_Insured_Name", l.InsuredName),
                ("@Crime_BusinessDescription", l.BusinessDescription),
                ("@Crime_Address", l.Address),
                ("@Crime_Territory", Left(l.Territory, 500)),
                ("@Crime_LimitOfIndemnity", l.LimitOfIndemnity),
                ("@Crime_LimitBasis", Left(l.LimitBasis, 200)),
                ("@Crime_LimitOfIndemnity_Text", Left(l.LimitText, 500))))
            {
                locId = await ExecReturnAsync(cmd);
            }
            if (locId <= 0) throw new InvalidOperationException("Location " + l.LocationNo + " could not be saved.");

            int a = 0;
            foreach (var row in l.Annexure)
            {
                await using var ac = Cmd(con, tx, Sp.AnnexureInsert,
                    ("@Crime_QuotationId", quotationId),
                    ("@Crime_Location_Wise_ID", locId),
                    ("@Crime_SrNo", ++a),
                    ("@Crime_Description", row.Description),
                    ("@Crime_Remarks", Left(row.Remarks, 1000)));
                await ac.ExecuteNonQueryAsync();
            }

            if (!string.IsNullOrWhiteSpace(l.Note))
                await InsertNoteAsync(con, tx, quotationId, locId, l.Note, c.LoginId);
        }
    }

    private static async Task InsertNoteAsync(SqlConnection con, SqlTransaction tx, long quotationId, long? locationId, string text, long loginId)
    {
        await using var cmd = Cmd(con, tx, Sp.NoteInsert,
            ("@Crime_QuotationId", quotationId),
            ("@Crime_Location_Wise_ID", locationId),
            ("@Crime_NoteText", text),
            ("@fk_LoginId", loginId));
        await cmd.ExecuteNonQueryAsync();
    }

    // =====================================================================
    //  QUOTE NUMBER  (column Crime_QuotationHeader_Master.QuoteNumber)
    // =====================================================================
    private const string TblQuoteHeader = "[" + Schema + "].[Crime_QuotationHeader_Master]";

    /// <summary>
    /// Quote number = &lt;year&gt;RE&lt;first company code&gt;CRIME&lt;4 random digits&gt;   e.g. 2026RE61A0CRIME4821  (same pattern as PEEI).
    /// Created once (first save). A number that was already issued in this format is KEPT; quotes without a number,
    /// or with the old "CRIME-2026-000001" style number, get a new one on their next save.
    /// </summary>
    private static async Task AssignQuoteNumberAsync(SqlConnection con, SqlTransaction tx, long quoteId, string companyCode)
    {
        await using (var get = new SqlCommand($"SELECT QuoteNumber FROM {TblQuoteHeader} WHERE Crime_QuoteId = @Q", con, tx))
        {
            get.Parameters.AddWithValue("@Q", quoteId);
            var existing = Convert.ToString(await get.ExecuteScalarAsync(), Inv)?.Trim();
            if (!string.IsNullOrEmpty(existing) && !existing.StartsWith("CRIME-", StringComparison.OrdinalIgnoreCase)) return;   // keep the number already issued
        }

        var number = await GenerateUniqueQuoteNumberAsync(con, tx, companyCode);
        await using var set = new SqlCommand($"UPDATE {TblQuoteHeader} SET QuoteNumber = @N WHERE Crime_QuoteId = @Q", con, tx);
        set.Parameters.AddWithValue("@N", number);
        set.Parameters.AddWithValue("@Q", quoteId);
        await set.ExecuteNonQueryAsync();
    }

    private static async Task<string> GenerateUniqueQuoteNumberAsync(SqlConnection con, SqlTransaction tx, string companyCode)
    {
        var code = new string((companyCode ?? "").Where(char.IsLetterOrDigit).ToArray());
        if (code.Length > 36) throw new InvalidOperationException("The company code is too long to fit in a Crime quote number.");

        for (var attempt = 0; attempt < 10_000; attempt++)
        {
            var number = string.Concat(
                DateTime.Now.Year.ToString(Inv), "RE", code, "CRIME",
                System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 10_000).ToString("D4", Inv));

            await using var cmd = new SqlCommand($"SELECT TOP (1) 1 FROM {TblQuoteHeader} WITH (UPDLOCK, HOLDLOCK) WHERE QuoteNumber = @N", con, tx);
            cmd.Parameters.AddWithValue("@N", number);
            if (await cmd.ExecuteScalarAsync() is null) return number;
        }
        throw new InvalidOperationException("Unable to generate an unused Crime quote number after repeated collisions.");
    }

    // =====================================================================
    //  QUOTE ID / QUOTE NUMBER / SLIP STATUS
    // =====================================================================
    private static async Task<long> QuoteIdAsync(SqlConnection con, SqlTransaction? tx, long quotationId)
    {
        await using var cmd = Cmd(con, tx, Sp.QuoteIdByQuotation, ("@quotationId", quotationId));
        var v = await cmd.ExecuteScalarAsync();
        return v == null || v is DBNull ? 0 : Convert.ToInt64(v, Inv);
    }

    public async Task<long> GetQuoteIdAsync(long quotationId)
    {
        await using var con = await OpenAsync();
        return await QuoteIdAsync(con, null, quotationId);
    }

    public async Task<string> GetQuoteNumberAsync(long quoteId)
        => Convert.ToString(await ScalarAsync(Sp.QuoteNumber, ("@quoteId", quoteId)), Inv)?.Trim() ?? "";

    public async Task MarkSlipGeneratedAsync(long quoteId, long quotationId)
    {
        await using var con = await OpenAsync();
        await using var cmd = Cmd(con, null, Sp.MarkSlipGenerated, ("@quoteId", quoteId), ("@quotationId", quotationId));
        await cmd.ExecuteNonQueryAsync();
    }

    // =====================================================================
    //  READ BACK (edit mode)
    // =====================================================================
    public async Task<CrimeQuotationLoadDto?> GetQuotationAsync(long quotationId)
    {
        var quoteId = await GetQuoteIdAsync(quotationId);
        if (quoteId <= 0) return null;

        var q = await QueryFirstAsync(Sp.QuotationByQuotationId, r => new CrimeQuotationLoadDto
        {
            Id = GetLong(r, "Crime_QuotationId"),
            QuoteId = GetLong(r, "Crime_QuoteId"),
            QuoteNumber = GetString(r, "QuoteNumber"),
            ListedEntityId = GetInt(r, "Crime_Entity"),
            CompanyCodeNames = GetString(r, "Crime_Cocode_CoName"),
            InsuredName = GetString(r, "HeaderInsuredName"),
            PolicyType = GetString(r, "Crime_PolicyType"),
            PolicyFrom = GetNullableDate(r, "Crime_PolicyFrom"),
            PolicyTo = GetNullableDate(r, "Crime_PolicyTo")
        }, ("@quoteId", quoteId), ("@quotationId", quotationId));
        if (q == null) return null;

        q.Coverage = await LoadCoverageLinesAsync(quotationId);
        q.Notes = (await LoadNotesAsync(quotationId)).Where(n => n.LocationId == null).Select(n => n.Text).ToList();
        return q;
    }

    public Task<List<CrimeLocationDto>> GetLocationsAsync(long quotationId) => LoadLocationsAsync(quotationId);
}