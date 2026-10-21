using System.Data;
using ClosedXML.Excel;
using Microsoft.Data.SqlClient;
using ArronInsurance.Api.Master.DTOs;

namespace ArronInsurance.Api.Master.Services;

public class EntityMigrationService : IEntityMigrationService
{
    private static class EntitySp
    {
        public const string GetListedEntities = "C358413_imguru.SP_Get_ListedEntityMaster";
        public const string GetAll = "C358413_imguru.SP_GetAll_EntityMigration";
        public const string GetById = "C358413_imguru.SP_Get_EntityMigration_GetById";
        public const string Save = "C358413_imguru.SP_Insert_EntityMigration";   // insert + update (via @ID)
        public const string Delete = "C358413_imguru.SP_Delete_EntityMigration";
        public const string BulkDelete = "C358413_imguru.SP_BulkDelete_EntityMigration";
        public const string BulkInsert = "C358413_imguru.SP_BulkInsert_EntityMigration";
    }

    // MATCH YOUR TYPE: C358413_imguru.EntityMigrationTableType column order/names
    private const string BulkInsertTableType = "C358413_imguru.EntityMigrationTableType";

    private readonly IConfiguration _configuration;

    public EntityMigrationService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private string ConnectionString =>
        _configuration.GetConnectionString("InsuranceDb")
        ?? throw new InvalidOperationException("DefaultConnection is not configured.");

    // ---------------------------------------------------------------
    // LISTED ENTITY DROPDOWN
    // ---------------------------------------------------------------
    public async Task<List<ListedEntityDto>> GetListedEntitiesAsync()
    {
        var result = new List<ListedEntityDto>();

        await using var con = new SqlConnection(ConnectionString);
        await using var cmd = new SqlCommand(EntitySp.GetListedEntities, con)
        {
            CommandType = CommandType.StoredProcedure
        };

        await con.OpenAsync();
        await using var reader = await cmd.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            result.Add(new ListedEntityDto
            {
                Id = GetInt(reader, "ID"),
                ListedEntity = GetString(reader, "ListedEntity")
            });
        }

        return result;
    }

    // ---------------------------------------------------------------
    // LIST (grid)
    // ---------------------------------------------------------------
    public async Task<List<EntityMigrationDto>> GetListAsync(string? coCode, string? name)
    {
        var all = await LoadAllAsync();

        if (!string.IsNullOrWhiteSpace(coCode))
            all = all.Where(x => x.CoCode.Contains(coCode.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

        if (!string.IsNullOrWhiteSpace(name))
            all = all.Where(x => x.EntityName.Contains(name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

        return all;
    }

    public async Task<EntityMigrationDto?> GetByIdAsync(int id)
    {
        await using var con = new SqlConnection(ConnectionString);
        await using var cmd = new SqlCommand(EntitySp.GetById, con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.Add("@ID", SqlDbType.BigInt).Value = id;

        await con.OpenAsync();
        await using var reader = await cmd.ExecuteReaderAsync();

        return await reader.ReadAsync() ? MapRow(reader) : null;
    }

    private async Task<List<EntityMigrationDto>> LoadAllAsync()
    {
        var result = new List<EntityMigrationDto>();

        await using var con = new SqlConnection(ConnectionString);
        await using var cmd = new SqlCommand(EntitySp.GetAll, con)
        {
            CommandType = CommandType.StoredProcedure
        };

        await con.OpenAsync();
        await using var reader = await cmd.ExecuteReaderAsync();

        while (await reader.ReadAsync())
            result.Add(MapRow(reader));

        return result;
    }

    private static EntityMigrationDto MapRow(IDataRecord r) => new()
    {
        Id = GetInt(r, "ID"),
        ListedEntityId = GetInt(r, "ListedEntityId"),
        ListedEntity = GetString(r, "ListedEntity"),
        CoCode = GetString(r, "CoCode"),
        EntityName = GetString(r, "EntityName"),
        Vertical = GetString(r, "Vertical"),
        AbexMigrationStatus = GetString(r, "ABEXMigrationStatus"),
        MigrationDate = GetDateString(r, "yyyy-MM-dd", "MigrationDate"),
        Servers = GetString(r, "Servers"),
        ListedStatus = GetString(r, "ListedStatus"),
        Relationship = GetString(r, "Relationship"),
        UploadedBy = GetString(r, "UploadedBy"),
        UploadedOn = GetDateString(r, "yyyy-MM-ddTHH:mm:ss", "UploadedOn")
    };

    // ---------------------------------------------------------------
    // SAVE (insert) / UPDATE - both call SP_Insert_EntityMigration
    // ---------------------------------------------------------------
    public async Task<EntityMigrationResponse> SaveAsync(EntityMigrationRequest r, int currentLoginId)
    {
        var error = ValidateRequest(r, out var listedEntityId);
        if (error != null) return Fail(error);

        var existing = await LoadAllAsync();
        if (existing.Any(x => x.CoCode.Equals(r.CoCode.Trim(), StringComparison.OrdinalIgnoreCase)))
            return Fail("Co. Code already exists.");

        try
        {
            await using var con = new SqlConnection(ConnectionString);
            await con.OpenAsync();
            await ExecuteSaveSpAsync(con, 0, r, listedEntityId);

            return new EntityMigrationResponse { Success = true, Message = "Entity saved successfully." };
        }
        catch (SqlException ex)
        {
            return Fail("Unable to save entity: " + ex.Message);
        }
    }

    public async Task<EntityMigrationResponse> UpdateAsync(EntityMigrationRequest r, int currentLoginId)
    {
        if (r.Id <= 0) return Fail("Entity ID is required.");

        var error = ValidateRequest(r, out var listedEntityId);
        if (error != null) return Fail(error);

        var existing = await LoadAllAsync();
        if (existing.Any(x => x.Id != r.Id &&
                              x.CoCode.Equals(r.CoCode.Trim(), StringComparison.OrdinalIgnoreCase)))
            return Fail("Co. Code already exists.");

        try
        {
            await using var con = new SqlConnection(ConnectionString);
            await con.OpenAsync();
            await ExecuteSaveSpAsync(con, r.Id, r, listedEntityId);

            return new EntityMigrationResponse { Success = true, Message = "Entity updated successfully.", Id = r.Id };
        }
        catch (SqlException ex)
        {
            return Fail("Unable to update entity: " + ex.Message);
        }
    }

    // id = 0 -> SP_Insert_EntityMigration inserts. id > 0 -> it updates that row.
    private static async Task ExecuteSaveSpAsync(
        SqlConnection con, long id, EntityMigrationRequest r, int listedEntityId)
    {
        await using var cmd = new SqlCommand(EntitySp.Save, con)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.Add("@ID", SqlDbType.BigInt).Value = id;
        cmd.Parameters.Add("@CoCode", SqlDbType.NVarChar, 50).Value = r.CoCode.Trim();
        cmd.Parameters.Add("@EntityName", SqlDbType.NVarChar, 200).Value = r.EntityName.Trim();
        cmd.Parameters.Add("@ABEXMigrationStatus", SqlDbType.NVarChar, 50).Value = r.AbexMigrationStatus;
        cmd.Parameters.Add("@MigrationDate", SqlDbType.Date).Value = ParseDate(r.MigrationDate);
        cmd.Parameters.Add("@Vertical", SqlDbType.NVarChar, 100).Value = r.Vertical.Trim();
        cmd.Parameters.Add("@Servers", SqlDbType.NVarChar, 200).Value = r.Servers.Trim();
        cmd.Parameters.Add("@ListedEntityId", SqlDbType.BigInt).Value = listedEntityId;
        cmd.Parameters.Add("@ListedStatus", SqlDbType.NVarChar, 20).Value = r.ListedStatus;
        cmd.Parameters.Add("@Relationship", SqlDbType.NVarChar, 200).Value = r.Relationship.Trim();
        cmd.Parameters.Add("@UploadedBy", SqlDbType.NVarChar, 100).Value =
            string.IsNullOrWhiteSpace(r.UploadedBy) ? DBNull.Value : r.UploadedBy.Trim();

        await cmd.ExecuteNonQueryAsync();
    }

    // ---------------------------------------------------------------
    // DELETE / BULK DELETE
    // ---------------------------------------------------------------
    public async Task<EntityMigrationResponse> DeleteAsync(int id, int currentLoginId)
    {
        try
        {
            await using var con = new SqlConnection(ConnectionString);
            await using var cmd = new SqlCommand(EntitySp.Delete, con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.Add("@ID", SqlDbType.BigInt).Value = id;

            await con.OpenAsync();
            await cmd.ExecuteNonQueryAsync();

            return new EntityMigrationResponse { Success = true, Message = "Entity deleted successfully.", Id = id };
        }
        catch (SqlException ex)
        {
            return Fail("Unable to delete entity: " + ex.Message);
        }
    }

    public async Task<EntityMigrationResponse> BulkDeleteAsync(List<int> ids, int currentLoginId)
    {
        if (ids == null || ids.Count == 0) return Fail("No records selected.");

        try
        {
            await using var con = new SqlConnection(ConnectionString);
            await using var cmd = new SqlCommand(EntitySp.BulkDelete, con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.Add("@IDCsv", SqlDbType.NVarChar, -1).Value = string.Join(",", ids);

            await con.OpenAsync();
            var deleted = Convert.ToInt32(await cmd.ExecuteScalarAsync());

            return new EntityMigrationResponse { Success = true, Message = $"{deleted} record(s) deleted." };
        }
        catch (SqlException ex)
        {
            return Fail("Unable to delete records: " + ex.Message);
        }
    }

    // ---------------------------------------------------------------
    // BULK UPLOAD: read Excel -> client-side preview only (no DB writes yet)
    // ---------------------------------------------------------------
    public async Task<List<EntityMigrationDto>> ValidateUploadAsync(Stream file)
    {
        var rows = new List<EntityMigrationDto>();

        using (var wb = new XLWorkbook(file))
        {
            var ws = wb.Worksheets.First();
            var headerRow = ws.RowsUsed().First();

            // Normalize header text (strip spaces/punctuation, ignore case) so the column
            // is still found even if the Excel header differs slightly from the template.
            static string Norm(string s) =>
                new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

            var colMap = new Dictionary<string, int>();
            foreach (var cell in headerRow.CellsUsed())
            {
                var key = Norm(cell.GetString());
                if (key.Length > 0 && !colMap.ContainsKey(key))
                    colMap[key] = cell.Address.ColumnNumber;
            }

            int Col(params string[] names) =>
                names.Select(n => colMap.TryGetValue(Norm(n), out var c) ? c : 0).FirstOrDefault(c => c > 0);

            int cCoCode = Col("Co. Code", "CoCode", "Company Code");
            int cName = Col("Name of Entity", "EntityName", "Entity Name");
            int cStatus = Col("ABEX Migration Status", "Migration Status");
            int cDate = Col("Migration Date", "Date of Migration", "Migrated Date", "ABEX Migration Date");
            int cVertical = Col("Vertical");
            int cServers = Col("Servers", "Server");
            int cListed = Col("Listed Entity");
            int cListedStatus = Col("Listed / Not listed", "Listed/Not listed", "Listed or Not listed");
            int cRelationship = Col("Relationship");

            // TEMPORARY DIAGNOSTICS - remove once column mapping is confirmed correct.
            // Prints every header found and which column number each field resolved to.
            Console.WriteLine("HEADERS FOUND: " + string.Join(" | ",
                headerRow.CellsUsed().Select(c => $"[{c.Address.ColumnNumber}]={c.GetString()}")));
            Console.WriteLine($"cCoCode={cCoCode} cName={cName} cStatus={cStatus} cDate={cDate} " +
                               $"cVertical={cVertical} cServers={cServers} cListed={cListed} " +
                               $"cListedStatus={cListedStatus} cRelationship={cRelationship}");

            if (cCoCode == 0 || cName == 0)
                throw new InvalidOperationException(
                    "Could not find 'Co. Code' / 'Name of Entity' columns. Please use the downloaded template's headers.");

            foreach (var row in ws.RowsUsed().Skip(1))   // skip header
            {
                string Cell(int c) => c == 0 ? "" : row.Cell(c).GetString().Trim();

                var dto = new EntityMigrationDto
                {
                    CoCode = Cell(cCoCode),
                    EntityName = Cell(cName),
                    AbexMigrationStatus = Cell(cStatus),
                    // Safe date read: only ever produces a valid yyyy-MM-dd string or "".
                    // Never lets a stray text value (e.g. from a misaligned column) through as a "date".
                    MigrationDate = ReadDateCell(row, cDate),
                    Vertical = Cell(cVertical),
                    Servers = Cell(cServers),
                    ListedEntity = Cell(cListed),
                    ListedStatus = Cell(cListedStatus),
                    Relationship = Cell(cRelationship)
                };

                if (string.IsNullOrWhiteSpace(dto.CoCode) && string.IsNullOrWhiteSpace(dto.EntityName))
                    continue;   // ignore fully blank rows

                rows.Add(dto);
            }
        }

        var existing = await LoadAllAsync();
        var listed = await GetListedEntitiesAsync();
        var existingKeys = existing
            .Select(x => (x.CoCode.ToLowerInvariant(), x.EntityName.ToLowerInvariant()))
            .ToHashSet();
        var seenInFile = new HashSet<(string, string)>();

        foreach (var r in rows)
        {
            var listedMatch = listed.FirstOrDefault(l =>
                l.ListedEntity.Equals(r.ListedEntity, StringComparison.OrdinalIgnoreCase));
            r.ListedEntityId = listedMatch?.Id ?? 0;

            var isMigrated = r.AbexMigrationStatus.Trim().Equals("Migrated", StringComparison.OrdinalIgnoreCase);

            // Migration Date is required only when status is Migrated.
            // For any other status, a missing/blank date never triggers "Missing" and never blocks the row.
            var missing =
                string.IsNullOrWhiteSpace(r.CoCode) || string.IsNullOrWhiteSpace(r.EntityName) ||
                string.IsNullOrWhiteSpace(r.Vertical) || string.IsNullOrWhiteSpace(r.AbexMigrationStatus) ||
                string.IsNullOrWhiteSpace(r.Servers) || string.IsNullOrWhiteSpace(r.ListedStatus) ||
                string.IsNullOrWhiteSpace(r.Relationship) || r.ListedEntityId == 0 ||
                (isMigrated && string.IsNullOrWhiteSpace(r.MigrationDate));

            if (missing) { r.Status = "Missing Date"; continue; }

            // Not Migrated -> the date column is irrelevant; clear it so it never gets saved.
            if (!isMigrated) r.MigrationDate = "";

            var key = (r.CoCode.ToLowerInvariant(), r.EntityName.ToLowerInvariant());
            r.Status = existingKeys.Contains(key) || !seenInFile.Add(key) ? "Duplicate" : "New";
        }

        return rows;
    }

    // Reads a cell as a date; returns "" (-> DBNull on save) for anything that isn't a real date,
    // instead of ever passing through raw text from a misaligned column.
    private static string ReadDateCell(IXLRow row, int col)
    {
        if (col == 0) return "";

        var cell = row.Cell(col);

        if (cell.TryGetValue<DateTime>(out var d))
            return d.ToString("yyyy-MM-dd");

        var text = cell.GetString().Trim();
        if (string.IsNullOrWhiteSpace(text)) return "";

        return DateTime.TryParse(text, out var parsed) ? parsed.ToString("yyyy-MM-dd") : "";
    }

    // ---------------------------------------------------------------
    // BULK SAVE - sends only the "New" rows to SP_BulkInsert_EntityMigration as a TVP.
    // ---------------------------------------------------------------
    public async Task<EntityMigrationResponse> BulkSaveAsync(List<EntityMigrationDto> records, int currentLoginId)
    {
        var toSave = records?.Where(x => x.Status == "New").ToList() ?? new List<EntityMigrationDto>();
        if (toSave.Count == 0) return Fail("No new records to save.");

        var table = BuildBulkInsertTable(toSave);

        try
        {
            await using var con = new SqlConnection(ConnectionString);
            await using var cmd = new SqlCommand(EntitySp.BulkInsert, con)
            {
                CommandType = CommandType.StoredProcedure
            };

            var tvp = cmd.Parameters.AddWithValue("@Rows", table);
            tvp.SqlDbType = SqlDbType.Structured;
            tvp.TypeName = BulkInsertTableType;

            cmd.Parameters.Add("@UploadedBy", SqlDbType.NVarChar, 100).Value =
                currentLoginId > 0 ? currentLoginId.ToString() : DBNull.Value;

            await con.OpenAsync();
            await using var reader = await cmd.ExecuteReaderAsync();

            int totalRows = 0, skippedInvalid = 0;
            if (await reader.ReadAsync())
            {
                totalRows = GetInt(reader, "TotalRows");
                skippedInvalid = GetInt(reader, "SkippedInvalidListedEntity");
            }

            var skippedRows = new List<string>();
            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    skippedRows.Add(
                        $"Row {GetInt(reader, "RowNo")} ({GetString(reader, "CoCode")} / {GetString(reader, "EntityName")}): {GetString(reader, "Reason")}");
                }
            }

            var inserted = totalRows - skippedInvalid;

            return new EntityMigrationResponse
            {
                Success = true,
                Message = skippedInvalid > 0
                    ? $"{inserted} of {totalRows} record(s) processed. {skippedInvalid} skipped (invalid Listed Entity)."
                    : $"{totalRows} record(s) saved successfully.",
                SkippedRows = skippedRows.Count > 0 ? skippedRows : null
            };
        }
        catch (SqlException ex)
        {
            return Fail("Unable to save records: " + ex.Message);
        }
    }

    // MATCH YOUR TYPE: column names/order must match C358413_imguru.EntityMigrationTableType exactly
    private static DataTable BuildBulkInsertTable(List<EntityMigrationDto> rows)
    {
        var table = new DataTable();
        table.Columns.Add("RowNo", typeof(int));
        table.Columns.Add("CoCode", typeof(string));
        table.Columns.Add("EntityName", typeof(string));
        table.Columns.Add("ABEXMigrationStatus", typeof(string));
        table.Columns.Add("MigrationDate", typeof(DateTime));
        table.Columns.Add("Vertical", typeof(string));
        table.Columns.Add("Servers", typeof(string));
        table.Columns.Add("ListedEntity", typeof(string));
        table.Columns.Add("ListedStatus", typeof(string));
        table.Columns.Add("Relationship", typeof(string));

        var rowNo = 1;
        foreach (var r in rows)
        {
            var dr = table.NewRow();
            dr["RowNo"] = rowNo++;
            dr["CoCode"] = r.CoCode.Trim();
            dr["EntityName"] = r.EntityName.Trim();
            dr["ABEXMigrationStatus"] = r.AbexMigrationStatus;
            dr["MigrationDate"] = (object?)ParseDate(r.MigrationDate) ?? DBNull.Value;
            dr["Vertical"] = r.Vertical.Trim();
            dr["Servers"] = r.Servers.Trim();
            dr["ListedEntity"] = r.ListedEntity.Trim();
            dr["ListedStatus"] = r.ListedStatus;
            dr["Relationship"] = r.Relationship.Trim();
            table.Rows.Add(dr);
        }

        return table;
    }

    // ---------------------------------------------------------------
    // TEMPLATE / EXPORT
    // ---------------------------------------------------------------
    private static readonly string[] Headers =
    {
        "Co. Code", "Name of Entity", "ABEX Migration Status", "Migration Date",
        "Vertical", "Servers", "Listed Entity", "Listed / Not listed", "Relationship"
    };

    public byte[] BuildTemplate()
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Entities");

        for (int i = 0; i < Headers.Length; i++)
        {
            ws.Cell(1, i + 1).Value = Headers[i];
            ws.Cell(1, i + 1).Style.Font.Bold = true;
        }

        ws.Columns().AdjustToContents();
        return ToBytes(wb);
    }

    public async Task<byte[]> ExportAsync(string? coCode, string? name)
    {
        var data = await GetListAsync(coCode, name);

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Entity List");

        var heads = Headers.Concat(new[] { "Uploaded By", "Uploaded On" }).ToArray();
        for (int i = 0; i < heads.Length; i++)
        {
            ws.Cell(1, i + 1).Value = heads[i];
            ws.Cell(1, i + 1).Style.Font.Bold = true;
        }

        for (int r = 0; r < data.Count; r++)
        {
            var x = data[r];
            var values = new[]
            {
                x.CoCode, x.EntityName, x.AbexMigrationStatus, x.MigrationDate,
                x.Vertical, x.Servers, x.ListedEntity, x.ListedStatus, x.Relationship,
                x.UploadedBy, x.UploadedOn.Replace("T", " ")
            };
            for (int c = 0; c < values.Length; c++)
                ws.Cell(r + 2, c + 1).Value = values[c];
        }

        ws.Columns().AdjustToContents();
        return ToBytes(wb);
    }

    private static byte[] ToBytes(XLWorkbook wb)
    {
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ---------------------------------------------------------------
    // VALIDATION / GENERAL HELPERS
    // ---------------------------------------------------------------
    private static string? ValidateRequest(EntityMigrationRequest r, out int listedEntityId)
    {
        listedEntityId = 0;

        if (!int.TryParse(r.ListedEntityId, out listedEntityId) || listedEntityId <= 0)
            return "Listed Entity is required.";
        if (string.IsNullOrWhiteSpace(r.CoCode)) return "Co. Code is required.";
        if (string.IsNullOrWhiteSpace(r.EntityName)) return "Name of Entity is required.";
        if (!r.EntityName.All(ch => char.IsLetter(ch) || char.IsWhiteSpace(ch)))
            return "Name of Entity must contain letters only.";
        if (string.IsNullOrWhiteSpace(r.Vertical)) return "Vertical is required.";
        if (string.IsNullOrWhiteSpace(r.AbexMigrationStatus)) return "ABEX Migration Status is required.";
        if (r.AbexMigrationStatus == "Migrated" && string.IsNullOrWhiteSpace(r.MigrationDate))
            return "Migration Date is required.";
        if (string.IsNullOrWhiteSpace(r.Servers)) return "Servers is required.";
        if (string.IsNullOrWhiteSpace(r.ListedStatus)) return "Listed / Not listed is required.";
        if (string.IsNullOrWhiteSpace(r.Relationship)) return "Relationship is required.";
        return null;
    }

    // Returns DBNull for any blank/unparseable date - a missing date is always stored as null,
    // never anything else, and never affects other fields.
    private static object ParseDate(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return DBNull.Value;

        return DateTime.TryParseExact(
            value,
            new[] { "yyyy-MM-dd", "dd/MM/yyyy", "MM/dd/yyyy" },
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,
            out var date)
            ? date.Date
            : DBNull.Value;
    }

    private static EntityMigrationResponse Fail(string message) =>
        new() { Success = false, Message = message };

    private static string GetString(IDataRecord r, string name)
    {
        for (int i = 0; i < r.FieldCount; i++)
            if (r.GetName(i).Equals(name, StringComparison.OrdinalIgnoreCase))
                return r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i)) ?? "";
        return "";
    }

    private static int GetInt(IDataRecord r, string name)
        => int.TryParse(GetString(r, name), out var result) ? result : 0;

    private static string GetDateString(IDataRecord r, string format, string name)
    {
        var value = GetString(r, name);
        return DateTime.TryParse(value, out var date) && date.Year > 1900
            ? date.ToString(format)
            : "";
    }
}