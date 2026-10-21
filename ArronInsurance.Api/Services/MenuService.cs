//using ArronInsurance.Api.Data;
//using ArronInsurance.Api.DTOs;
//using Microsoft.Data.SqlClient;
//using Microsoft.EntityFrameworkCore;
//using System.Data;
//using System.Data.Common;

//namespace ArronInsurance.Api.Services
//{
//    public class MenuService : IMenuService
//    {
//        private readonly InsuranceDbContext _db;

//        public MenuService(InsuranceDbContext db)
//        {
//            _db = db;
//        }

//        //public async Task<List<MenuItemDto>> GetMenuAsync(long userId)
//        //{
//        //    var rows = await GetPermissionRowsAsync(userId);

//        //    // Same behavior as NewMasterPage.master.cs:
//        //    // Premium Calculation child rows are promoted to root.
//        //    foreach (var row in rows)
//        //    {
//        //        if (row.PageName == "Premium Calculation" &&
//        //            row.PageUnderId != "0")
//        //        {
//        //            row.PageUnderId = "0";
//        //        }
//        //    }

//        //    var result = new List<MenuItemDto>();

//        //    AddFixedMenu(rows, result, "Premium Calculation", "144");
//        //    AddFixedMenu(rows, result, "View Quotation", "211");
//        //    AddFixedMenu(rows, result, "Premium Register", "282");
//        //    AddFixedMenu(rows, result, "Master's", "337");

//        //    return result;
//        //}

//        public async Task<List<MenuItemDto>> GetMenuAsync(
//        long userId,
//        int loginType,
//        int locationId)
//        {
//            var rows = await GetPermissionRowsAsync(
//                userId,
//                loginType,
//                locationId);

//            var result = new List<MenuItemDto>();

//            if (rows == null || rows.Count == 0)
//            {
//                return result;
//            }

//            // =========================================================
//            // PREMIUM CALCULATION
//            // =========================================================

//            var premiumRows = rows
//                .Where(x =>
//                    string.Equals(
//                        x.PageName?.Trim(),
//                        "Premium Calculation",
//                        StringComparison.OrdinalIgnoreCase))
//                .ToList();

//            foreach (var row in premiumRows)
//            {
//                // In the existing WebForms application,
//                // Premium Calculation is promoted to top-level.
//                row.PageUnderId = "0";
//            }

//            var premiumCalculation =
//                premiumRows.FirstOrDefault();

//            if (premiumCalculation != null)
//            {
//                var premiumMenu =
//                    ConvertToDto(premiumCalculation);

//                AddChildMenus(
//                    rows,
//                    premiumMenu);

//                result.Add(premiumMenu);
//            }


//            // =========================================================
//            // VIEW QUOTATION
//            // =========================================================

//            var quotationRow = rows
//                .FirstOrDefault(x =>
//                    string.Equals(
//                        x.PageName?.Trim(),
//                        "View Quotation",
//                        StringComparison.OrdinalIgnoreCase));

//            if (quotationRow != null)
//            {
//                var quotationMenu =
//                    ConvertToDto(quotationRow);

//                AddChildMenus(
//                    rows,
//                    quotationMenu);

//                result.Add(quotationMenu);
//            }


//            // =========================================================
//            // PREMIUM REGISTER
//            // =========================================================

//            var premiumRegisterRow = rows
//                .FirstOrDefault(x =>
//                    string.Equals(
//                        x.PageName?.Trim(),
//                        "Premium Register",
//                        StringComparison.OrdinalIgnoreCase));

//            if (premiumRegisterRow != null)
//            {
//                var premiumRegisterMenu =
//                    ConvertToDto(premiumRegisterRow);

//                AddChildMenus(
//                    rows,
//                    premiumRegisterMenu);

//                result.Add(premiumRegisterMenu);
//            }


//            // =========================================================
//            // MASTER'S
//            // =========================================================

//            var mastersRow = rows
//                .FirstOrDefault(x =>
//                    string.Equals(
//                        x.PageName?.Trim(),
//                        "Master's",
//                        StringComparison.OrdinalIgnoreCase));

//            if (mastersRow != null)
//            {
//                var mastersMenu =
//                    ConvertToDto(mastersRow);

//                AddChildMenus(
//                    rows,
//                    mastersMenu);

//                result.Add(mastersMenu);
//            }

//            return result;
//        }
//        private void AddFixedMenu(
//            List<MenuPermissionRow> rows,
//            List<MenuItemDto> result,
//            string pageName,
//            string pageId)
//        {
//            var row = rows.FirstOrDefault(x =>
//                x.PageName == pageName &&
//                x.PageId == pageId);

//            if (row == null)
//                return;

//            var menu = ToDto(row);

//            AddChildMenus(rows, menu);

//            if (!result.Any(x => x.PageId == menu.PageId))
//                result.Add(menu);
//        }

//        private void AddChildMenus(
//     List<MenuPermissionRow> menuData,
//     MenuItemDto parent)
//        {
//            var children = menuData
//                .Where(x =>
//                    x.PageUnderId == parent.PageId)
//                .Where(x =>
//                    !string.Equals(
//                        x.PageName?.Trim(),
//                        "Premium Calculation",
//                        StringComparison.OrdinalIgnoreCase))
//                .ToList();

//            foreach (var child in children)
//            {
//                if (parent.Children.Any(
//                    x => x.PageId == child.PageId))
//                {
//                    continue;
//                }

//                var childDto =
//                    ConvertToDto(child);

//                AddChildMenus(
//                    menuData,
//                    childDto);

//                parent.Children.Add(childDto);
//            }
//        }
//        private static MenuItemDto ToDto(MenuPermissionRow row)
//        {
//            return new MenuItemDto
//            {
//                PageId = row.PageId,
//                PageName = row.PageName,
//                PageUrl = row.PageUrl,
//                PageUnderId = row.PageUnderId
//            };
//        }

//        private async Task<List<MenuPermissionRow>>
//        GetPermissionRowsAsync(
//        long userId,
//        int loginType,
//        int locationId)
//        {
//            var result = new List<MenuPermissionRow>();

//            var connection =
//                _db.Database.GetDbConnection();

//            var wasClosed =
//                connection.State != ConnectionState.Open;

//            try
//            {
//                if (wasClosed)
//                {
//                    await connection.OpenAsync();
//                }

//                using var command = connection.CreateCommand();

//                command.CommandType = CommandType.StoredProcedure;

//                command.CommandText =
//                    "C358413_imguru.SP_Get_User_Permission_Master_ForMenuAdani";

//                command.Parameters.Add(
//                    new SqlParameter(
//                        "@UserID",
//                        SqlDbType.Int)
//                    {
//                        Value = Convert.ToInt32(userId)
//                    });

//                int displayType = 0;

//                if (locationId == 1)
//                {
//                    displayType = 1;
//                }

//                command.Parameters.Add(
//                    new SqlParameter(
//                        "@DisplayType",
//                        SqlDbType.Int)
//                    {
//                        Value = displayType
//                    });

//                using var reader =
//                    await command.ExecuteReaderAsync();



//                while (await reader.ReadAsync())
//                {
//                    result.Add(
//                        new MenuPermissionRow
//                        {
//                            PageId = GetValue(
//                                reader,
//                                "PK_PageID"),

//                            PageName = GetValue(
//                                reader,
//                                "Page_Name"),

//                            PageUrl = GetValue(
//                                reader,
//                                "Page_URL"),

//                            PageUnderId = GetValue(
//                                reader,
//                                "Page_UnderID")
//                        });
//                }
//            }
//            finally
//            {
//                if (wasClosed &&
//                    connection.State == ConnectionState.Open)
//                {
//                    await connection.CloseAsync();
//                }
//            }

//            return result;
//        }

//        //private async Task<List<MenuPermissionRow>> GetPermissionRowsAsync(long userId)
//        //{
//        //    var result = new List<MenuPermissionRow>();

//        //    var connection = _db.Database.GetDbConnection();
//        //    var wasClosed = connection.State != ConnectionState.Open;

//        //    try
//        //    {
//        //        if (wasClosed)
//        //            await connection.OpenAsync();

//        //        await using var command = connection.CreateCommand();

//        //        command.CommandType = CommandType.StoredProcedure;
//        //        command.CommandText =
//        //            "C358413_imguru.SP_Get_User_Permission_Master_New_ForMenu";

//        //        // Exact parameter from the existing AdminLogin.aspx.cs.
//        //        command.Parameters.Add(
//        //            new SqlParameter("@UserID", userId));

//        //        await using var reader =
//        //            await command.ExecuteReaderAsync();

//        //        while (await reader.ReadAsync())
//        //        {
//        //            result.Add(new MenuPermissionRow
//        //            {
//        //                PageId = GetValue(reader, "PK_PageID"),
//        //                PageName = GetValue(reader, "Page_Name"),
//        //                PageUrl = GetValue(reader, "Page_URL"),
//        //                PageUnderId = GetValue(reader, "Page_UnderID")
//        //            });
//        //        }
//        //    }
//        //    finally
//        //    {
//        //        if (wasClosed &&
//        //            connection.State == ConnectionState.Open)
//        //        {
//        //            await connection.CloseAsync();
//        //        }
//        //    }

//        //    return result;
//        //}



//        private static string GetValue(
//            DbDataReader reader,
//            string columnName)
//        {
//            try
//            {
//                var value = reader[columnName];

//                return value == null || value == DBNull.Value
//                    ? ""
//                    : value.ToString() ?? "";
//            }
//            catch
//            {
//                return "";
//            }
//        }

//        private sealed class MenuPermissionRow
//        {
//            public string PageId { get; set; } = "";
//            public string PageName { get; set; } = "";
//            public string PageUrl { get; set; } = "";
//            public string PageUnderId { get; set; } = "";

//        }

//        private MenuItemDto ConvertToDto(
//       MenuPermissionRow row)
//        {
//            return new MenuItemDto
//            {
//                PageId = row.PageId,
//                PageName = row.PageName,
//                PageUrl = row.PageUrl,
//                PageUnderId = row.PageUnderId,
//                Children = new List<MenuItemDto>()
//            };
//        }

//    }
//}
using ArronInsurance.Api.Common;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Data.Common;

namespace ArronInsurance.Api.Services
{
    public class MenuService : IMenuService
    {
        private readonly InsuranceDbContext _db;

        public MenuService(InsuranceDbContext db)
        {
            _db = db;
        }

        public async Task<List<MenuItemDto>> GetMenuAsync(
            long userId,
            int loginType,
            int locationId)
        {
            var rows = await GetPermissionRowsAsync(
                userId,
                loginType,
                locationId);

            var result = new List<MenuItemDto>();

            if (rows == null || rows.Count == 0)
            {
                return result;
            }

            var premiumRows = rows
                .Where(x =>
                    string.Equals(
                        x.PageName?.Trim(),
                        "Premium Calculation",
                        StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var row in premiumRows)
            {

                row.PageUnderId = "0";
            }

            var premiumCalculation =
                premiumRows.FirstOrDefault();

            if (premiumCalculation != null)
            {
                var premiumMenu =
                    ConvertToDto(premiumCalculation);

                AddChildMenus(
                    rows,
                    premiumMenu);

                result.Add(premiumMenu);
            }


            // =========================================================
            // VIEW QUOTATION
            // =========================================================

            var quotationRow = rows
                .FirstOrDefault(x =>
                    string.Equals(
                        x.PageName?.Trim(),
                        "View Quotation",
                        StringComparison.OrdinalIgnoreCase));

            if (quotationRow != null)
            {
                var quotationMenu =
                    ConvertToDto(quotationRow);

                AddChildMenus(
                    rows,
                    quotationMenu);

                result.Add(quotationMenu);
            }


            // =========================================================
            // PREMIUM REGISTER
            // =========================================================

            var premiumRegisterRow = rows
                .FirstOrDefault(x =>
                    string.Equals(
                        x.PageName?.Trim(),
                        "Premium Register",
                        StringComparison.OrdinalIgnoreCase));

            if (premiumRegisterRow != null)
            {
                var premiumRegisterMenu =
                    ConvertToDto(premiumRegisterRow);

                AddChildMenus(
                    rows,
                    premiumRegisterMenu);

                result.Add(premiumRegisterMenu);
            }


            // =========================================================
            // MASTER'S
            // =========================================================

            var mastersRow = rows
                .FirstOrDefault(x =>
                    string.Equals(
                        x.PageName?.Trim(),
                        "Master's",
                        StringComparison.OrdinalIgnoreCase));

            if (mastersRow != null)
            {
                var mastersMenu =
                    ConvertToDto(mastersRow);

                AddChildMenus(
                    rows,
                    mastersMenu);

                result.Add(mastersMenu);
            }

            return result;
        }

        private void AddFixedMenu(
            List<MenuPermissionRow> rows,
            List<MenuItemDto> result,
            string pageName,
            string pageId)
        {
            var row = rows.FirstOrDefault(x =>
                x.PageName == pageName &&
                x.PageId == pageId);

            if (row == null)
                return;

            var menu = ToDto(row);

            AddChildMenus(rows, menu);

            if (!result.Any(x => x.PageId == menu.PageId))
                result.Add(menu);
        }

        private void AddChildMenus(
            List<MenuPermissionRow> menuData,
            MenuItemDto parent)
        {
            var children = menuData
                .Where(x =>
                    x.PageUnderId == parent.PageId)
                .Where(x =>
                    !string.Equals(
                        x.PageName?.Trim(),
                        "Premium Calculation",
                        StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var child in children)
            {
                if (parent.Children.Any(
                    x => x.PageId == child.PageId))
                {
                    continue;
                }

                var childDto =
                    ConvertToDto(child);

                AddChildMenus(
                    menuData,
                    childDto);

                parent.Children.Add(childDto);
            }
        }

        private static MenuItemDto ToDto(MenuPermissionRow row)
        {
            return new MenuItemDto
            {
                PageId = row.PageId,
                PageName = row.PageName,
                PageUrl = row.PageUrl,
                PageUnderId = row.PageUnderId
            };
        }

        private async Task<List<MenuPermissionRow>>
            GetPermissionRowsAsync(
                long userId,
                int loginType,
                int locationId)
        {
            var result = new List<MenuPermissionRow>();

            var connection =
                _db.Database.GetDbConnection();

            var wasClosed =
                connection.State != ConnectionState.Open;

            try
            {
                if (wasClosed)
                {
                    await connection.OpenAsync();
                }

                using var command = connection.CreateCommand();

                command.CommandType = CommandType.StoredProcedure;

                command.CommandText =
                    "C358413_imguru.SP_Get_User_Permission_Master_ForMenuAdani";

                command.Parameters.Add(
                    new SqlParameter(
                        "@UserID",
                        SqlDbType.Int)
                    {
                        Value = Convert.ToInt32(userId)
                    });

                int displayType = 0;

                if (locationId == 1)
                {
                    displayType = 1;
                }

                command.Parameters.Add(
                    new SqlParameter(
                        "@DisplayType",
                        SqlDbType.Int)
                    {
                        Value = displayType
                    });

                using var reader =
                    await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    result.Add(
                        new MenuPermissionRow
                        {
                            PageId = GetValue(
                                reader,
                                "PK_PageID"),

                            PageName = GetValue(
                                reader,
                                "Page_Name"),

                            // Convert .aspx URL to .html URL
                            PageUrl = ConvertToHtmlUrl(
                                GetValue(
                                    reader,
                                    "Page_URL")),

                            //PageUrl = LegacyUrlMapper.Map(GetValue(reader, "Page_URL")),

                            PageUnderId = GetValue(
                                reader,
                                "Page_UnderID")
                        });
                }
            }
            finally
            {
                if (wasClosed &&
                    connection.State == ConnectionState.Open)
                {
                    await connection.CloseAsync();
                }
            }

            return result;
        }

        // =========================================================
        // CONVERT ASPX URL TO HTML URL
        // =========================================================

        private static string ConvertToHtmlUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return "";

            //if (url.IndexOf(
            //        "PEEI_Risk_Calc_Master.aspx",
            //        StringComparison.OrdinalIgnoreCase) >= 0)
            //{
            //    return url.Replace(
            //        "PEEI_Risk_Calc_Master.aspx",
            //        "PEEI_Risk_Calc_Master.html",
            //        StringComparison.OrdinalIgnoreCase);
            //}

            if (url.IndexOf(
                    "Marine_Import.aspx",
                    StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var queryIndex = url.IndexOf('?');

                var query = queryIndex >= 0
                    ? url.Substring(queryIndex)
                    : "";

                return "/Marine/premium-calc.html" + query;
            }


            return url;
        }

        //private static string ConvertToHtmlUrl(string url)
        //{
        //    if (string.IsNullOrWhiteSpace(url))
        //        return "";

        //    return url.Replace(
        //        ".aspx",
        //        ".html",
        //        StringComparison.OrdinalIgnoreCase);
        //}


        //private async Task<List<MenuPermissionRow>> GetPermissionRowsAsync(long userId)
        //{
        //    var result = new List<MenuPermissionRow>();

        //    var connection = _db.Database.GetDbConnection();
        //    var wasClosed = connection.State != ConnectionState.Open;

        //    try
        //    {
        //        if (wasClosed)
        //            await connection.OpenAsync();

        //        await using var command = connection.CreateCommand();

        //        command.CommandType = CommandType.StoredProcedure;
        //        command.CommandText =
        //            "C358413_imguru.SP_Get_User_Permission_Master_New_ForMenu";

        //        // Exact parameter from the existing AdminLogin.aspx.cs.
        //        command.Parameters.Add(
        //            new SqlParameter("@UserID", userId));

        //        await using var reader =
        //            await command.ExecuteReaderAsync();

        //        while (await reader.ReadAsync())
        //        {
        //            result.Add(new MenuPermissionRow
        //            {
        //                PageId = GetValue(reader, "PK_PageID"),
        //                PageName = GetValue(reader, "Page_Name"),
        //                PageUrl = GetValue(reader, "Page_URL"),
        //                PageUnderId = GetValue(reader, "Page_UnderID")
        //            });
        //        }
        //    }
        //    finally
        //    {
        //        if (wasClosed &&
        //            connection.State == ConnectionState.Open)
        //        {
        //            await connection.CloseAsync();
        //        }
        //    }

        //    return result;
        //}


        private static string GetValue(
            DbDataReader reader,
            string columnName)
        {
            try
            {
                var value = reader[columnName];

                return value == null || value == DBNull.Value
                    ? ""
                    : value.ToString() ?? "";
            }
            catch
            {
                return "";
            }
        }

        private sealed class MenuPermissionRow
        {
            public string PageId { get; set; } = "";
            public string PageName { get; set; } = "";
            public string PageUrl { get; set; } = "";
            public string PageUnderId { get; set; } = "";
        }

        private MenuItemDto ConvertToDto(
            MenuPermissionRow row)
        {
            return new MenuItemDto
            {
                PageId = row.PageId,
                PageName = row.PageName,
                PageUrl = row.PageUrl,
                PageUnderId = row.PageUnderId,
                Children = new List<MenuItemDto>()
            };
        }

    }
}