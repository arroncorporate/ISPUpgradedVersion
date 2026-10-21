//using ArronInsurance.Api.Master.UserPermission.DTOs;
//using Microsoft.Data.SqlClient;
//using System.Data;

//namespace ArronInsurance.Api.Master.UserPermission.Repositories;

//public sealed class UserPermissionRepository : IUserPermissionRepository
//{
//    private readonly string _connectionString;

//    private static readonly PermissionModuleDto[] Modules =
//    {
//        new() { Name = "Marketing", Value = "1" },
//        new() { Name = "Premium Calculation", Value = "143" },
//        new() { Name = "Premium Register", Value = "282" },
//        new() { Name = "Claim", Value = "290" },
//        new() { Name = "MIS", Value = "296" },
//        new() { Name = "PR Reports", Value = "306" },
//        new() { Name = "Other Brokerage", Value = "331" },
//        new() { Name = "Master's", Value = "337" }
//    };

//    public UserPermissionRepository(IConfiguration configuration)
//    {
//        _connectionString = configuration.GetConnectionString("InsuranceDb")
//            ?? throw new InvalidOperationException("InsuranceDb is missing.");
//    }

//    public Task<IReadOnlyList<PermissionModuleDto>> GetModulesAsync(CancellationToken cancellationToken = default)
//        => Task.FromResult<IReadOnlyList<PermissionModuleDto>>(Modules);

//    public async Task<IReadOnlyList<PermissionUserDto>> GetUsersAsync(int locationId, CancellationToken cancellationToken = default)
//    {
//        var result = new List<PermissionUserDto>();
//        await using var connection = new SqlConnection(_connectionString);
//        await connection.OpenAsync(cancellationToken);
//        await using var command = new SqlCommand("C358413_imguru.sp_get_all_LoginDetails", connection)
//        {
//            CommandType = CommandType.StoredProcedure,
//            CommandTimeout = 120
//        };
//        command.Parameters.Add("@flag", SqlDbType.Int).Value = 1;
//        command.Parameters.Add("@LocationID", SqlDbType.Int).Value = locationId;

//        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
//        while (await reader.ReadAsync(cancellationToken))
//        {
//            var userId = GetInt(reader, "pk_LogInId", "PK_LogInId", "loginId");
//            var first = GetString(reader, "login_FirstName", "FirstName");
//            var last = GetString(reader, "login_LastName", "LastName");
//            var type = GetString(reader, "login_UserTypeName", "UserTypeName");
//            var userLocation = GetInt(reader, "FK_LocationID", "LocationID", "LocationId");
//            var display = ($"{first} {last}").Trim();
//            if (!string.IsNullOrWhiteSpace(type)) display += $" ({type})";
//            result.Add(new PermissionUserDto
//            {
//                UserId = userId,
//                UserName = display,
//                LocationId = userLocation == 0 ? locationId : userLocation,
//                UserTypeName = type,
//                DisplayName = display
//            });
//        }
//        return result.OrderBy(x => x.DisplayName).ToList();
//    }

//    public async Task<IReadOnlyList<PermissionRowDto>> GetPermissionsAsync(int userId, int locationId, string mode, CancellationToken cancellationToken = default)
//    {
//        var result = new List<PermissionRowDto>();
//        var procedure = string.Equals(mode, "old", StringComparison.OrdinalIgnoreCase)
//            ? "C358413_imguru.SP_Get_User_Permission_Master_Latest"
//            : "C358413_imguru.SP_Get_User_Permission_Master_New";

//        await using var connection = new SqlConnection(_connectionString);
//        await connection.OpenAsync(cancellationToken);
//        await using var command = new SqlCommand(procedure, connection)
//        {
//            CommandType = CommandType.StoredProcedure,
//            CommandTimeout = 120
//        };
//        command.Parameters.Add("@UserID", SqlDbType.Int).Value = userId;
//        if (procedure.EndsWith("Latest", StringComparison.OrdinalIgnoreCase))
//            command.Parameters.Add("@LocationID", SqlDbType.Int).Value = locationId;
//        else
//            command.Parameters.Add("@DisplayType", SqlDbType.Int).Value = locationId == 1 ? 1 : 0;

//        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
//        while (await reader.ReadAsync(cancellationToken))
//        {
//            var url = GetString(reader, "Page_URL", "PageUrl");
//            if (string.Equals(url, "Default.aspx", StringComparison.OrdinalIgnoreCase)) continue;
//            result.Add(new PermissionRowDto
//            {
//                PageId = GetLong(reader, "PK_PageID", "PageID"),
//                PageUnderId = GetLong(reader, "Page_UnderID", "PageUnderID"),
//                PageUnderName = NormalizeUnderName(GetString(reader, "Page_UnderName", "PageUnderName")),
//                PageName = GetString(reader, "Page_Name", "PageName"),
//                PageUrl = url,
//                Parents = GetString(reader, "Parents", "Parent"),
//                AddStatus = GetBool(reader, "Add_Status", "AddStatus"),
//                EditStatus = GetBool(reader, "Edit_Status", "EditStatus"),
//                UpdateStatus = GetBool(reader, "Update_Status", "UpdateStatus"),
//                DeleteStatus = GetBool(reader, "Delete_Status", "DeleteStatus"),
//                PlacementSlipStatus = GetBool(reader, "PlacementSlip_Status", "PlacementSlipStatus")
//            });
//        }
//        return result;
//    }

//    public async Task SaveAsync(SaveUserPermissionRequest request, CancellationToken cancellationToken = default)
//    {
//        //var useNew = !string.Equals(request.Mode, "old", StringComparison.OrdinalIgnoreCase);
//        var useNew = !string.Equals(request.Mode, "new", StringComparison.OrdinalIgnoreCase);
//        var permissionTable = useNew ? "C358413_imguru.User_Permission_Master_New" : "C358413_imguru.User_Permission_Master";
//        var deleteProcedure = useNew ? "C358413_imguru.SP_Delete_User_Permission_Master_New" : "C358413_imguru.SP_Delete_User_Permission_Master";

//        await using var connection = new SqlConnection(_connectionString);
//        await connection.OpenAsync(cancellationToken);
//        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

//        try
//        {
//            await using (var delete = new SqlCommand(deleteProcedure, connection, transaction)
//            {
//                CommandType = CommandType.StoredProcedure,
//                CommandTimeout = 120
//            })
//            {
//                delete.Parameters.Add("@UserID", SqlDbType.Int).Value = request.UserId;
//                await delete.ExecuteNonQueryAsync(cancellationToken);
//            }

//            if (request.Permissions.Count > 0)
//            {
//                var table = new DataTable();
//                table.Columns.Add("UserID", typeof(int));
//                table.Columns.Add("FK_PageID", typeof(long));
//                table.Columns.Add("Add_Status", typeof(bool));
//                table.Columns.Add("Edit_Status", typeof(bool));
//                table.Columns.Add("Update_Status", typeof(bool));
//                table.Columns.Add("Delete_Status", typeof(bool));
//                table.Columns.Add("PlacementSlip_Status", typeof(bool));

//                foreach (var p in request.Permissions)
//                {
//                    if (!(p.AddStatus || p.EditStatus || p.UpdateStatus || p.DeleteStatus || p.PlacementSlipStatus)) continue;
//                    table.Rows.Add(request.UserId, p.PageId, p.AddStatus, p.EditStatus, p.UpdateStatus, p.DeleteStatus, p.PlacementSlipStatus);
//                }

//                if (table.Rows.Count > 0)
//                {
//                    using var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction)
//                    {
//                        DestinationTableName = permissionTable,
//                        BulkCopyTimeout = 900
//                    };
//                    foreach (DataColumn column in table.Columns) bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
//                    await bulk.WriteToServerAsync(table, cancellationToken);
//                }
//            }

//            if (request.ApplyAllLocation)
//            {
//                await RefreshOtherLocationAsync(connection, transaction, request, cancellationToken);
//            }

//            await transaction.CommitAsync(cancellationToken);
//        }
//        catch
//        {
//            await transaction.RollbackAsync(cancellationToken);
//            throw;
//        }
//    }

//    private static async Task RefreshOtherLocationAsync(SqlConnection connection, SqlTransaction transaction, SaveUserPermissionRequest request, CancellationToken cancellationToken)
//    {
//        await using (var delete = new SqlCommand("C358413_imguru.SP_Delete_Menu_Master_OtherLocation", connection, transaction)
//        {
//            CommandType = CommandType.StoredProcedure,
//            CommandTimeout = 120
//        })
//        {
//            delete.Parameters.Add("@LocationID", SqlDbType.Int).Value = request.LocationId;
//            await delete.ExecuteNonQueryAsync(cancellationToken);
//        }

//        var selectedParents = request.Permissions.Where(x => x.AddStatus || x.EditStatus || x.UpdateStatus || x.DeleteStatus || x.PlacementSlipStatus)
//            .Select(x => x.PageUnderId).Where(x => x > 0).Distinct().ToHashSet();
//        if (selectedParents.Count == 0) return;

//        var pageIds = new HashSet<long>();
//        foreach (var start in selectedParents)
//        {
//            var temp = start;
//            var guard = 0;
//            while (temp > 0 && guard++ < 100)
//            {
//                pageIds.Add(temp);
//                var parent = await GetParentPageIdAsync(connection, transaction, temp, cancellationToken);
//                if (!parent.HasValue || parent.Value == temp) break;
//                temp = parent.Value;
//            }
//        }

//        if (pageIds.Count == 0) return;

//        var parameters = pageIds.Select((_, i) => $"@p{i}").ToArray();
//        var commandText = $"INSERT INTO C358413_imguru.Menu_Master_OtherLocation (PK_PageID,Page_Name,Page_URL,Page_UnderID,Page_UnderName,Page_Stage,Page_PlaceOrder,Page_DisplayAll,LocationID) " +
//                          $"SELECT PK_PageID,Page_Name,Page_URL,Page_UnderID,Page_UnderName,Page_Stage,Page_PlaceOrder,Page_DisplayAll,@LocationID " +
//                          $"FROM C358413_imguru.Menu_Master WHERE Page_DisplayAll=1 AND PK_PageID IN ({string.Join(",", parameters)})";
//        await using var insert = new SqlCommand(commandText, connection, transaction) { CommandTimeout = 900 };
//        insert.Parameters.Add("@LocationID", SqlDbType.Int).Value = request.LocationId;
//        var i = 0;
//        foreach (var id in pageIds) insert.Parameters.Add(parameters[i++], SqlDbType.BigInt).Value = id;
//        await insert.ExecuteNonQueryAsync(cancellationToken);
//    }

//    private static async Task<long?> GetParentPageIdAsync(SqlConnection connection, SqlTransaction transaction, long pageId, CancellationToken cancellationToken)
//    {
//        await using var command = new SqlCommand("C358413_imguru.SP_Get_Menu_Master_PageUnderID", connection, transaction)
//        {
//            CommandType = CommandType.StoredProcedure,
//            CommandTimeout = 120
//        };
//        command.Parameters.Add("@PageID", SqlDbType.BigInt).Value = pageId;
//        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
//        if (!await reader.ReadAsync(cancellationToken)) return null;
//        return GetNullableLong(reader, "Page_UnderID", "PageUnderID");
//    }

//    private static string NormalizeUnderName(string value) => string.Equals(value, "-- Select --", StringComparison.OrdinalIgnoreCase) ? "--" : value;

//    private static string GetString(IDataRecord r, params string[] names)
//    {
//        foreach (var n in names) { var i = Find(r, n); if (i >= 0 && !r.IsDBNull(i)) return Convert.ToString(r.GetValue(i)) ?? ""; }
//        return "";
//    }
//    private static int GetInt(IDataRecord r, params string[] names) => (int)GetLong(r, names);
//    private static long GetLong(IDataRecord r, params string[] names)
//    {
//        foreach (var n in names) { var i = Find(r, n); if (i >= 0 && !r.IsDBNull(i)) return Convert.ToInt64(r.GetValue(i)); }
//        return 0;
//    }
//    private static long? GetNullableLong(IDataRecord r, params string[] names)
//    {
//        foreach (var n in names) { var i = Find(r, n); if (i >= 0 && !r.IsDBNull(i)) return Convert.ToInt64(r.GetValue(i)); }
//        return null;
//    }
//    private static bool GetBool(IDataRecord r, params string[] names)
//    {
//        foreach (var n in names) { var i = Find(r, n); if (i >= 0 && !r.IsDBNull(i)) return Convert.ToBoolean(r.GetValue(i)); }
//        return false;
//    }
//    private static int Find(IDataRecord r, string name)
//    {
//        for (var i = 0; i < r.FieldCount; i++) if (string.Equals(r.GetName(i), name, StringComparison.OrdinalIgnoreCase)) return i;
//        return -1;
//    }
//}





//using ArronInsurance.Api.Master.UserPermission.DTOs;
//using Microsoft.Data.SqlClient;
//using System.Data;

//namespace ArronInsurance.Api.Master.UserPermission.Repositories;

//public sealed class UserPermissionRepository : IUserPermissionRepository
//{
//    private readonly string _connectionString;

//    private static readonly PermissionModuleDto[] Modules =
//    {
//        new() { Name = "Marketing", Value = "1" },
//        new() { Name = "Premium Calculation", Value = "143" },
//        new() { Name = "Premium Register", Value = "282" },
//        new() { Name = "Claim", Value = "290" },
//        new() { Name = "MIS", Value = "296" },
//        new() { Name = "PR Reports", Value = "306" },
//        new() { Name = "Other Brokerage", Value = "331" },
//        new() { Name = "Master's", Value = "337" }
//    };

//    public UserPermissionRepository(IConfiguration configuration)
//    {
//        _connectionString = configuration.GetConnectionString("InsuranceDb")
//            ?? throw new InvalidOperationException("InsuranceDb is missing.");
//    }

//    public Task<IReadOnlyList<PermissionModuleDto>> GetModulesAsync(
//        CancellationToken cancellationToken = default)
//    {
//        return Task.FromResult<IReadOnlyList<PermissionModuleDto>>(Modules);
//    }

//    public async Task<IReadOnlyList<PermissionUserDto>> GetUsersAsync(
//        int locationId,
//        CancellationToken cancellationToken = default)
//    {
//        var result = new List<PermissionUserDto>();

//        await using var connection = new SqlConnection(_connectionString);
//        await connection.OpenAsync(cancellationToken);

//        await using var command = new SqlCommand(
//            "C358413_imguru.sp_get_all_LoginDetails",
//            connection)
//        {
//            CommandType = CommandType.StoredProcedure,
//            CommandTimeout = 120
//        };

//        command.Parameters.Add("@flag", SqlDbType.Int).Value = 1;
//        command.Parameters.Add("@LocationID", SqlDbType.Int).Value = locationId;

//        await using var reader =
//            await command.ExecuteReaderAsync(cancellationToken);

//        while (await reader.ReadAsync(cancellationToken))
//        {
//            var userId = GetInt(
//                reader,
//                "pk_LogInId",
//                "PK_LogInId",
//                "loginId");

//            var first = GetString(
//                reader,
//                "login_FirstName",
//                "FirstName");

//            var last = GetString(
//                reader,
//                "login_LastName",
//                "LastName");

//            var type = GetString(
//                reader,
//                "login_UserTypeName",
//                "UserTypeName");

//            var userLocation = GetInt(
//                reader,
//                "FK_LocationID",
//                "LocationID",
//                "LocationId");

//            var display = ($"{first} {last}").Trim();

//            if (!string.IsNullOrWhiteSpace(type))
//            {
//                display += $" ({type})";
//            }

//            result.Add(new PermissionUserDto
//            {
//                UserId = userId,
//                UserName = display,
//                LocationId = userLocation == 0
//                    ? locationId
//                    : userLocation,
//                UserTypeName = type,
//                DisplayName = display
//            });
//        }

//        return result
//            .OrderBy(x => x.DisplayName)
//            .ToList();
//    }

//    // ============================================================
//    // GET PERMISSIONS
//    //
//    // MENU SOURCE:
//    //      Menu_Master_New
//    //
//    // USER PERMISSION SOURCE:
//    //      User_Permission_Master
//    //
//    // User_Permission_Master_New is NOT USED.
//    // ============================================================

//    public async Task<IReadOnlyList<PermissionRowDto>> GetPermissionsAsync(
//        int userId,
//        int locationId,
//        string mode,
//        CancellationToken cancellationToken = default)
//    {
//        var result = new List<PermissionRowDto>();

//        await using var connection = new SqlConnection(_connectionString);
//        await connection.OpenAsync(cancellationToken);

//        const string sql = @"
//;WITH MenuTree AS
//(
//    -- Start from every menu item in Menu_Master_New.
//    -- Parents are calculated from Page_UnderID; there is NO Parents column in the table.
//    SELECT
//        M.PK_PageID AS OriginalPageID,
//        M.PK_PageID AS CurrentPageID,
//        M.Page_UnderID,
//        0 AS HierarchyLevel
//    FROM C358413_imguru.Menu_Master_New M

//    UNION ALL

//    -- Walk upward until the top-level module is reached.
//    SELECT
//        T.OriginalPageID,
//        P.PK_PageID AS CurrentPageID,
//        P.Page_UnderID,
//        T.HierarchyLevel + 1
//    FROM MenuTree T
//    INNER JOIN C358413_imguru.Menu_Master_New P
//        ON P.PK_PageID = T.Page_UnderID
//    WHERE T.Page_UnderID IS NOT NULL
//      AND T.Page_UnderID <> 0
//      AND T.HierarchyLevel < 50
//),
//RootMenu AS
//(
//    SELECT
//        OriginalPageID,
//        CurrentPageID AS RootPageID,
//        ROW_NUMBER() OVER
//        (
//            PARTITION BY OriginalPageID
//            ORDER BY HierarchyLevel DESC
//        ) AS RN
//    FROM MenuTree
//)
//SELECT
//    M.PK_PageID,
//    M.Page_UnderID,
//    M.Page_UnderName,
//    M.Page_Name,
//    M.Page_URL,

//    -- Compatibility field used by the UI for module filtering.
//    -- Example: a menu under Premium Register gets Parents = 282.
//    CAST(ISNULL(R.RootPageID, M.Page_UnderID) AS VARCHAR(50)) AS Parents,

//    -- Existing user permission. If no record exists, all permissions are false.
//    ISNULL(P.Add_Status, 0) AS Add_Status,
//    ISNULL(P.Edit_Status, 0) AS Edit_Status,
//    ISNULL(P.Update_Status, 0) AS Update_Status,
//    ISNULL(P.Delete_Status, 0) AS Delete_Status,
//    ISNULL(P.PlacementSlip_Status, 0) AS PlacementSlip_Status

//FROM C358413_imguru.Menu_Master_New M

//-- IMPORTANT: LEFT JOIN means new/unassigned menus are ALSO returned.
//LEFT JOIN C358413_imguru.User_Permission_Master P
//    ON P.FK_PageID = M.PK_PageID
//    AND P.UserID = @UserID

//LEFT JOIN RootMenu R
//    ON R.OriginalPageID = M.PK_PageID
//    AND R.RN = 1

//WHERE ISNULL(M.Page_DisplayAll, 0) = 1
//  AND ISNULL(M.Page_URL, '') <> 'Default.aspx'

//ORDER BY
//    M.Page_PlaceOrder,
//    M.PK_PageID

//OPTION (MAXRECURSION 50);
//";

//        await using var command = new SqlCommand(
//            sql,
//            connection)
//        {
//            CommandType = CommandType.Text,
//            CommandTimeout = 120
//        };

//        command.Parameters.Add(
//            "@UserID",
//            SqlDbType.Int).Value = userId;

//        await using var reader =
//            await command.ExecuteReaderAsync(cancellationToken);

//        while (await reader.ReadAsync(cancellationToken))
//        {
//            var url = GetString(
//                reader,
//                "Page_URL",
//                "PageUrl");

//            result.Add(new PermissionRowDto
//            {
//                PageId = GetLong(
//                    reader,
//                    "PK_PageID",
//                    "PageID"),

//                PageUnderId = GetLong(
//                    reader,
//                    "Page_UnderID",
//                    "PageUnderID"),

//                PageUnderName = NormalizeUnderName(
//                    GetString(
//                        reader,
//                        "Page_UnderName",
//                        "PageUnderName")),

//                PageName = GetString(
//                    reader,
//                    "Page_Name",
//                    "PageName"),

//                PageUrl = url,

//                Parents = GetString(
//                    reader,
//                    "Parents",
//                    "Parent"),

//                AddStatus = GetBool(
//                    reader,
//                    "Add_Status",
//                    "AddStatus"),

//                EditStatus = GetBool(
//                    reader,
//                    "Edit_Status",
//                    "EditStatus"),

//                UpdateStatus = GetBool(
//                    reader,
//                    "Update_Status",
//                    "UpdateStatus"),

//                DeleteStatus = GetBool(
//                    reader,
//                    "Delete_Status",
//                    "DeleteStatus"),

//                PlacementSlipStatus = GetBool(
//                    reader,
//                    "PlacementSlip_Status",
//                    "PlacementSlipStatus")
//            });
//        }

//        return result;
//    }

//    // ============================================================
//    // SAVE PERMISSIONS
//    //
//    // ALWAYS SAVE INTO:
//    //      User_Permission_Master
//    //
//    // User_Permission_Master_New is NOT USED.
//    // ============================================================

//    public async Task SaveAsync(
//        SaveUserPermissionRequest request,
//        CancellationToken cancellationToken = default)
//    {
//        const string permissionTable =
//            "C358413_imguru.User_Permission_Master";

//        const string deleteProcedure =
//            "C358413_imguru.SP_Delete_User_Permission_Master";

//        await using var connection =
//            new SqlConnection(_connectionString);

//        await connection.OpenAsync(cancellationToken);

//        await using var transaction =
//            (SqlTransaction)await connection.BeginTransactionAsync(
//                cancellationToken);

//        try
//        {
//            // ----------------------------------------------------
//            // 1. DELETE OLD PERMISSIONS
//            // ----------------------------------------------------

//            await using (var delete = new SqlCommand(
//                deleteProcedure,
//                connection,
//                transaction))
//            {
//                delete.CommandType =
//                    CommandType.StoredProcedure;

//                delete.CommandTimeout = 120;

//                delete.Parameters.Add(
//                    "@UserID",
//                    SqlDbType.Int).Value = request.UserId;

//                await delete.ExecuteNonQueryAsync(
//                    cancellationToken);
//            }

//            // ----------------------------------------------------
//            // 2. INSERT NEW PERMISSIONS
//            // ----------------------------------------------------

//            if (request.Permissions != null &&
//                request.Permissions.Count > 0)
//            {
//                var table = new DataTable();

//                table.Columns.Add(
//                    "UserID",
//                    typeof(int));

//                table.Columns.Add(
//                    "FK_PageID",
//                    typeof(long));

//                table.Columns.Add(
//                    "Add_Status",
//                    typeof(bool));

//                table.Columns.Add(
//                    "Edit_Status",
//                    typeof(bool));

//                table.Columns.Add(
//                    "Update_Status",
//                    typeof(bool));

//                table.Columns.Add(
//                    "Delete_Status",
//                    typeof(bool));

//                table.Columns.Add(
//                    "PlacementSlip_Status",
//                    typeof(bool));

//                foreach (var permission in request.Permissions)
//                {
//                    // Insert only when at least one permission
//                    // is selected.
//                    if (!permission.AddStatus &&
//                        !permission.EditStatus &&
//                        !permission.UpdateStatus &&
//                        !permission.DeleteStatus &&
//                        !permission.PlacementSlipStatus)
//                    {
//                        continue;
//                    }

//                    table.Rows.Add(
//                        request.UserId,
//                        permission.PageId,
//                        permission.AddStatus,
//                        permission.EditStatus,
//                        permission.UpdateStatus,
//                        permission.DeleteStatus,
//                        permission.PlacementSlipStatus);
//                }

//                if (table.Rows.Count > 0)
//                {
//                    using var bulk =
//                        new SqlBulkCopy(
//                            connection,
//                            SqlBulkCopyOptions.Default,
//                            transaction);

//                    bulk.DestinationTableName =
//                        permissionTable;

//                    bulk.BulkCopyTimeout = 900;

//                    foreach (DataColumn column in table.Columns)
//                    {
//                        bulk.ColumnMappings.Add(
//                            column.ColumnName,
//                            column.ColumnName);
//                    }

//                    await bulk.WriteToServerAsync(
//                        table,
//                        cancellationToken);
//                }
//            }

//            // ----------------------------------------------------
//            // 3. APPLY MENU FOR OTHER LOCATION
//            // ----------------------------------------------------

//            if (request.ApplyAllLocation)
//            {
//                await RefreshOtherLocationAsync(
//                    connection,
//                    transaction,
//                    request,
//                    cancellationToken);
//            }

//            await transaction.CommitAsync(
//                cancellationToken);
//        }
//        catch
//        {
//            await transaction.RollbackAsync(
//                cancellationToken);

//            throw;
//        }
//    }

//    // ============================================================
//    // OTHER LOCATION MENU
//    //
//    // MENU SOURCE = Menu_Master_New
//    // ============================================================

//    private static async Task RefreshOtherLocationAsync(
//        SqlConnection connection,
//        SqlTransaction transaction,
//        SaveUserPermissionRequest request,
//        CancellationToken cancellationToken)
//    {
//        // Delete existing menus for location
//        await using (var delete = new SqlCommand(
//            "C358413_imguru.SP_Delete_Menu_Master_OtherLocation",
//            connection,
//            transaction))
//        {
//            delete.CommandType =
//                CommandType.StoredProcedure;

//            delete.CommandTimeout = 120;

//            delete.Parameters.Add(
//                "@LocationID",
//                SqlDbType.Int).Value =
//                request.LocationId;

//            await delete.ExecuteNonQueryAsync(
//                cancellationToken);
//        }

//        var selectedParents =
//            request.Permissions
//                .Where(x =>
//                    x.AddStatus ||
//                    x.EditStatus ||
//                    x.UpdateStatus ||
//                    x.DeleteStatus ||
//                    x.PlacementSlipStatus)
//                .Select(x => x.PageUnderId)
//                .Where(x => x > 0)
//                .Distinct()
//                .ToHashSet();

//        if (selectedParents.Count == 0)
//        {
//            return;
//        }

//        var pageIds = new HashSet<long>();

//        foreach (var start in selectedParents)
//        {
//            var temp = start;
//            var guard = 0;

//            while (temp > 0 && guard++ < 100)
//            {
//                pageIds.Add(temp);

//                var parent =
//                    await GetParentPageIdAsync(
//                        connection,
//                        transaction,
//                        temp,
//                        cancellationToken);

//                if (!parent.HasValue ||
//                    parent.Value == temp)
//                {
//                    break;
//                }

//                temp = parent.Value;
//            }
//        }

//        if (pageIds.Count == 0)
//        {
//            return;
//        }

//        var parameters =
//            pageIds
//                .Select((_, i) => $"@p{i}")
//                .ToArray();

//        // IMPORTANT:
//        // Menu is now taken from Menu_Master_New
//        // instead of Menu_Master.

//        var commandText =
//            "INSERT INTO C358413_imguru.Menu_Master_OtherLocation " +
//            "(PK_PageID,Page_Name,Page_URL,Page_UnderID," +
//            "Page_UnderName,Page_Stage,Page_PlaceOrder," +
//            "Page_DisplayAll,LocationID) " +

//            "SELECT PK_PageID,Page_Name,Page_URL,Page_UnderID," +
//            "Page_UnderName,Page_Stage,Page_PlaceOrder," +
//            "Page_DisplayAll,@LocationID " +

//            "FROM C358413_imguru.Menu_Master_New " +

//            "WHERE Page_DisplayAll = 1 " +
//            $"AND PK_PageID IN ({string.Join(",", parameters)})";

//        await using var insert =
//            new SqlCommand(
//                commandText,
//                connection,
//                transaction)
//            {
//                CommandTimeout = 900
//            };

//        insert.Parameters.Add(
//            "@LocationID",
//            SqlDbType.Int).Value =
//            request.LocationId;

//        var index = 0;

//        foreach (var pageId in pageIds)
//        {
//            insert.Parameters.Add(
//                parameters[index++],
//                SqlDbType.BigInt).Value =
//                pageId;
//        }

//        await insert.ExecuteNonQueryAsync(
//            cancellationToken);
//    }

//    // ============================================================
//    // GET PARENT PAGE
//    // ============================================================

//    private static async Task<long?> GetParentPageIdAsync(
//        SqlConnection connection,
//        SqlTransaction transaction,
//        long pageId,
//        CancellationToken cancellationToken)
//    {
//        await using var command =
//            new SqlCommand(
//                "C358413_imguru.SP_Get_Menu_Master_PageUnderID",
//                connection,
//                transaction)
//            {
//                CommandType = CommandType.StoredProcedure,
//                CommandTimeout = 120
//            };

//        command.Parameters.Add(
//            "@PageID",
//            SqlDbType.BigInt).Value =
//            pageId;

//        await using var reader =
//            await command.ExecuteReaderAsync(
//                cancellationToken);

//        if (!await reader.ReadAsync(
//            cancellationToken))
//        {
//            return null;
//        }

//        return GetNullableLong(
//            reader,
//            "Page_UnderID",
//            "PageUnderID");
//    }

//    // ============================================================
//    // HELPERS
//    // ============================================================

//    private static string NormalizeUnderName(
//        string value)
//    {
//        return string.Equals(
//            value,
//            "-- Select --",
//            StringComparison.OrdinalIgnoreCase)
//            ? "--"
//            : value;
//    }

//    private static string GetString(
//        IDataRecord record,
//        params string[] names)
//    {
//        foreach (var name in names)
//        {
//            var index = Find(record, name);

//            if (index >= 0 &&
//                !record.IsDBNull(index))
//            {
//                return Convert.ToString(
//                    record.GetValue(index)) ?? "";
//            }
//        }

//        return "";
//    }

//    private static int GetInt(
//        IDataRecord record,
//        params string[] names)
//    {
//        return (int)GetLong(record, names);
//    }

//    private static long GetLong(
//        IDataRecord record,
//        params string[] names)
//    {
//        foreach (var name in names)
//        {
//            var index = Find(record, name);

//            if (index >= 0 &&
//                !record.IsDBNull(index))
//            {
//                return Convert.ToInt64(
//                    record.GetValue(index));
//            }
//        }

//        return 0;
//    }

//    private static long? GetNullableLong(
//        IDataRecord record,
//        params string[] names)
//    {
//        foreach (var name in names)
//        {
//            var index = Find(record, name);

//            if (index >= 0 &&
//                !record.IsDBNull(index))
//            {
//                return Convert.ToInt64(
//                    record.GetValue(index));
//            }
//        }

//        return null;
//    }

//    private static bool GetBool(
//        IDataRecord record,
//        params string[] names)
//    {
//        foreach (var name in names)
//        {
//            var index = Find(record, name);

//            if (index >= 0 &&
//                !record.IsDBNull(index))
//            {
//                return Convert.ToBoolean(
//                    record.GetValue(index));
//            }
//        }

//        return false;
//    }

//    private static int Find(
//        IDataRecord record,
//        string name)
//    {
//        for (var i = 0; i < record.FieldCount; i++)
//        {
//            if (string.Equals(
//                record.GetName(i),
//                name,
//                StringComparison.OrdinalIgnoreCase))
//            {
//                return i;
//            }
//        }

//        return -1;
//    }
//}


using ArronInsurance.Api.Master.UserPermission.DTOs;
using Microsoft.Data.SqlClient;
using System.Data;

namespace ArronInsurance.Api.Master.UserPermission.Repositories;

public sealed class UserPermissionRepository : IUserPermissionRepository
{
    private readonly string _connectionString;

    //private static readonly PermissionModuleDto[] Modules =
    //{
    //    new() { Name = "Marketing", Value = "1" },
    //    new() { Name = "Premium Calculation", Value = "143" },
    //    new() { Name = "Premium Register", Value = "282" },
    //    new() { Name = "Claim", Value = "290" },
    //    new() { Name = "MIS", Value = "296" },
    //    new() { Name = "PR Reports", Value = "306" },
    //    new() { Name = "Other Brokerage", Value = "331" },
    //    new() { Name = "Master's", Value = "337" }
    //};

    public UserPermissionRepository(IConfiguration configuration)
    {
        _connectionString =
            configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException(
                "InsuranceDb is missing.");
    }

    // ============================================================
    // GET MODULES
    // ============================================================

    //public Task<IReadOnlyList<PermissionModuleDto>> GetModulesAsyncold(
    //    CancellationToken cancellationToken = default)
    //{
    //    return Task.FromResult<IReadOnlyList<PermissionModuleDto>>(Modules);
    //}

    public async Task<IReadOnlyList<PermissionModuleDto>> GetModulesAsync(
    CancellationToken cancellationToken = default)
    {
        var result = new List<PermissionModuleDto>();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string sql = @"
        SELECT
            PK_PageID,
            Page_Name
        FROM C358413_imguru.Menu_Master
        WHERE Page_UnderID = 0
          AND ISNULL(Page_DisplayAll, 0) = 1
        ORDER BY
            Page_PlaceOrder,
            PK_PageID;
    ";

        await using var command = new SqlCommand(sql, connection)
        {
            CommandType = CommandType.Text,
            CommandTimeout = 120
        };

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new PermissionModuleDto
            {
                Name = reader["Page_Name"]?.ToString() ?? "",
                Value = Convert.ToString(reader["PK_PageID"]) ?? ""
            });
        }

        return result;
    }
    public async Task<IReadOnlyList<PermissionUserDto>> GetUsersAsync(
        CancellationToken cancellationToken = default)
    {
        var result = new List<PermissionUserDto>();

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(cancellationToken);

        const string sql = @"
            SELECT
                pk_LogInId,
                login_FirstName,
                login_LastName,
                login_UserTypeName,
                FK_LocationID
            FROM C358413_imguru.User_Login_master
            WHERE ISNULL(login_status, 0) = 1
            ORDER BY login_FirstName, login_LastName;
        ";

        await using var command =
            new SqlCommand(sql, connection)
            {
                CommandType = CommandType.Text,
                CommandTimeout = 120
            };

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            var userId = GetInt(
                reader,
                "pk_LogInId"
            );

            var first = GetString(
                reader,
                "login_FirstName"
            );

            var last = GetString(
                reader,
                "login_LastName"
            );

            var type = GetString(
                reader,
                "login_UserTypeName"
            );

            var userLocation = GetInt(
                reader,
                "FK_LocationID"
            );

            var display =
                $"{first} {last}".Trim();

            if (!string.IsNullOrWhiteSpace(type))
            {
                display += $" ({type})";
            }

            result.Add(new PermissionUserDto
            {
                UserId = userId,
                UserName = display,

                // Kept only for DTO compatibility.
                // It is NOT used for permission filtering.
                LocationId = userLocation,

                UserTypeName = type,
                DisplayName = display
            });
        }

        return result
            .OrderBy(x => x.DisplayName)
            .ToList();
    }

    // ============================================================
    // GET PERMISSIONS
    //
    // MENU SOURCE:
    //      Menu_Master_New
    //
    // USER PERMISSION SOURCE:
    //      User_Permission_Master
    //
    // User_Permission_Master_New is NOT USED.
    //
    // Location is NOT used here.
    // ============================================================

    public async Task<IReadOnlyList<PermissionRowDto>> GetPermissionsAsync(
        int userId,
        string mode,
        CancellationToken cancellationToken = default)
    {
        var result = new List<PermissionRowDto>();

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(cancellationToken);

        const string sql = @"
;WITH MenuTree AS
(
    -- Start from every menu item in Menu_Master.
    -- Parents are calculated from Page_UnderID.
    SELECT
        M.PK_PageID AS OriginalPageID,
        M.PK_PageID AS CurrentPageID,
        M.Page_UnderID,
        0 AS HierarchyLevel
    FROM C358413_imguru.Menu_Master M

    UNION ALL

    -- Walk upward until the top-level module is reached.
    SELECT
        T.OriginalPageID,
        P.PK_PageID AS CurrentPageID,
        P.Page_UnderID,
        T.HierarchyLevel + 1
    FROM MenuTree T
    INNER JOIN C358413_imguru.Menu_Master P
        ON P.PK_PageID = T.Page_UnderID
    WHERE T.Page_UnderID IS NOT NULL
      AND T.Page_UnderID <> 0
      AND T.HierarchyLevel < 50
),
RootMenu AS
(
    SELECT
        OriginalPageID,
        CurrentPageID AS RootPageID,
        ROW_NUMBER() OVER
        (
            PARTITION BY OriginalPageID
            ORDER BY HierarchyLevel DESC
        ) AS RN
    FROM MenuTree
)
SELECT
    M.PK_PageID,
    M.Page_UnderID,
    M.Page_UnderName,
    M.Page_Name,
    M.Page_URL,

    CAST(
        ISNULL(
            R.RootPageID,
            M.Page_UnderID
        ) AS VARCHAR(50)
    ) AS Parents,

    ISNULL(P.Add_Status, 0) AS Add_Status,
    ISNULL(P.Edit_Status, 0) AS Edit_Status,
    ISNULL(P.Update_Status, 0) AS Update_Status,
    ISNULL(P.Delete_Status, 0) AS Delete_Status,
    ISNULL(P.PlacementSlip_Status, 0) AS PlacementSlip_Status

FROM C358413_imguru.Menu_Master M

LEFT JOIN C358413_imguru.User_Permission_Master P
    ON P.FK_PageID = M.PK_PageID
    AND P.UserID = @UserID

LEFT JOIN RootMenu R
    ON R.OriginalPageID = M.PK_PageID
    AND R.RN = 1

WHERE ISNULL(M.Page_DisplayAll, 0) = 1
  AND ISNULL(M.Page_URL, '') <> 'Default.aspx'

ORDER BY
    M.Page_PlaceOrder,
    M.PK_PageID

OPTION (MAXRECURSION 50);
";

        await using var command =
            new SqlCommand(sql, connection)
            {
                CommandType = CommandType.Text,
                CommandTimeout = 120
            };

        command.Parameters.Add(
            "@UserID",
            SqlDbType.Int).Value = userId;

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        while (await reader.ReadAsync(
            cancellationToken))
        {
            var url = GetString(
                reader,
                "Page_URL",
                "PageUrl");

            result.Add(new PermissionRowDto
            {
                PageId = GetLong(
                    reader,
                    "PK_PageID",
                    "PageID"),

                PageUnderId = GetLong(
                    reader,
                    "Page_UnderID",
                    "PageUnderID"),

                PageUnderName = NormalizeUnderName(
                    GetString(
                        reader,
                        "Page_UnderName",
                        "PageUnderName")),

                PageName = GetString(
                    reader,
                    "Page_Name",
                    "PageName"),

                PageUrl = url,

                Parents = GetString(
                    reader,
                    "Parents",
                    "Parent"),

                AddStatus = GetBool(
                    reader,
                    "Add_Status",
                    "AddStatus"),

                EditStatus = GetBool(
                    reader,
                    "Edit_Status",
                    "EditStatus"),

                UpdateStatus = GetBool(
                    reader,
                    "Update_Status",
                    "UpdateStatus"),

                DeleteStatus = GetBool(
                    reader,
                    "Delete_Status",
                    "DeleteStatus"),

                PlacementSlipStatus = GetBool(
                    reader,
                    "PlacementSlip_Status",
                    "PlacementSlipStatus")
            });
        }

        return result;
    }

    // ============================================================
    // SAVE PERMISSIONS
    //
    // ALWAYS SAVE INTO:
    //      User_Permission_Master
    //
    // User_Permission_Master_New is NOT USED.
    //
    // Location is NOT used.
    // ============================================================

    public async Task SaveAsync(
        SaveUserPermissionRequest request,
        CancellationToken cancellationToken = default)
    {
        const string permissionTable =
            "C358413_imguru.User_Permission_Master";

        const string deleteProcedure =
            "C358413_imguru.SP_Delete_User_Permission_Master";

        await using var connection =
            new SqlConnection(_connectionString);

        await connection.OpenAsync(cancellationToken);

        await using var transaction =
            (SqlTransaction)await connection.BeginTransactionAsync(
                cancellationToken);

        try
        {
            // ----------------------------------------------------
            // 1. DELETE OLD PERMISSIONS
            // ----------------------------------------------------

            await using (var delete =
                new SqlCommand(
                    deleteProcedure,
                    connection,
                    transaction))
            {
                delete.CommandType =
                    CommandType.StoredProcedure;

                delete.CommandTimeout = 120;

                delete.Parameters.Add(
                    "@UserID",
                    SqlDbType.Int).Value =
                    request.UserId;

                await delete.ExecuteNonQueryAsync(
                    cancellationToken);
            }

            // ----------------------------------------------------
            // 2. INSERT ONLY SELECTED PERMISSIONS
            // ----------------------------------------------------

            if (request.Permissions != null &&
                request.Permissions.Count > 0)
            {
                var table = new DataTable();

                table.Columns.Add(
                    "UserID",
                    typeof(int));

                table.Columns.Add(
                    "FK_PageID",
                    typeof(long));

                table.Columns.Add(
                    "Add_Status",
                    typeof(bool));

                table.Columns.Add(
                    "Edit_Status",
                    typeof(bool));

                table.Columns.Add(
                    "Update_Status",
                    typeof(bool));

                table.Columns.Add(
                    "Delete_Status",
                    typeof(bool));

                table.Columns.Add(
                    "PlacementSlip_Status",
                    typeof(bool));

                foreach (var permission in request.Permissions)
                {
                    // Insert only when at least one permission
                    // is selected.

                    if (!permission.AddStatus &&
                        !permission.EditStatus &&
                        !permission.UpdateStatus &&
                        !permission.DeleteStatus &&
                        !permission.PlacementSlipStatus)
                    {
                        continue;
                    }

                    table.Rows.Add(
                        request.UserId,
                        permission.PageId,
                        permission.AddStatus,
                        permission.EditStatus,
                        permission.UpdateStatus,
                        permission.DeleteStatus,
                        permission.PlacementSlipStatus);
                }

                if (table.Rows.Count > 0)
                {
                    using var bulk =
                        new SqlBulkCopy(
                            connection,
                            SqlBulkCopyOptions.Default,
                            transaction)
                        {
                            DestinationTableName =
                                permissionTable,

                            BulkCopyTimeout = 900
                        };

                    foreach (DataColumn column in table.Columns)
                    {
                        bulk.ColumnMappings.Add(
                            column.ColumnName,
                            column.ColumnName);
                    }

                    await bulk.WriteToServerAsync(
                        table,
                        cancellationToken);
                }
            }

            await transaction.CommitAsync(
                cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(
                cancellationToken);

            throw;
        }
    }

    // ============================================================
    // HELPERS
    // ============================================================

    private static string NormalizeUnderName(
        string value)
    {
        return string.Equals(
            value,
            "-- Select --",
            StringComparison.OrdinalIgnoreCase)
            ? "--"
            : value;
    }

    private static string GetString(
        IDataRecord record,
        params string[] names)
    {
        foreach (var name in names)
        {
            var index = Find(record, name);

            if (index >= 0 &&
                !record.IsDBNull(index))
            {
                return Convert.ToString(
                    record.GetValue(index)) ?? "";
            }
        }

        return "";
    }

    private static int GetInt(
        IDataRecord record,
        params string[] names)
    {
        return (int)GetLong(record, names);
    }

    private static long GetLong(
        IDataRecord record,
        params string[] names)
    {
        foreach (var name in names)
        {
            var index = Find(record, name);

            if (index >= 0 &&
                !record.IsDBNull(index))
            {
                return Convert.ToInt64(
                    record.GetValue(index));
            }
        }

        return 0;
    }

    private static bool GetBool(
        IDataRecord record,
        params string[] names)
    {
        foreach (var name in names)
        {
            var index = Find(record, name);

            if (index >= 0 &&
                !record.IsDBNull(index))
            {
                return Convert.ToBoolean(
                    record.GetValue(index));
            }
        }

        return false;
    }

    private static int Find(
        IDataRecord record,
        string name)
    {
        for (var i = 0;
             i < record.FieldCount;
             i++)
        {
            if (string.Equals(
                record.GetName(i),
                name,
                StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }
}