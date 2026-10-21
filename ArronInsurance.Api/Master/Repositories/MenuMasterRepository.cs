using System.Data;
using Microsoft.Data.SqlClient;
using ArronInsurance.Api.Master.DTOs;

namespace ArronInsurance.Api.Master.Repositories
{
    public class MenuMasterRepository : IMenuMasterRepository
    {
        private readonly IConfiguration _configuration;
        public MenuMasterRepository(IConfiguration configuration) => _configuration = configuration;

        private string ConnectionString => _configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("InsuranceDb is not configured.");

        public async Task<List<MenuMasterDto>> GetAllAsync()
        {
            var result = new List<MenuMasterDto>();
            await using var connection = new SqlConnection(ConnectionString);
            await using var command = new SqlCommand("C358413_imguru.SP_Get_Menu_Master", connection)
            { CommandType = CommandType.StoredProcedure, CommandTimeout = 120 };
            await connection.OpenAsync();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                result.Add(new MenuMasterDto
                {
                    PageId = GetLong(reader, "PK_PageID"),
                    PageName = GetString(reader, "Page_Name"),
                    PageUrl = GetString(reader, "Page_URL"),
                    PageUnderId = GetLong(reader, "Page_UnderID"),
                    PageUnderName = GetString(reader, "Page_UnderName"),
                    PageStage = GetInt(reader, "Page_Stage"),
                    PagePlaceOrder = GetNullableInt(reader, "Page_PlaceOrder"),
                    PageDisplayAll = GetNullableInt(reader, "Page_DisplayAll")
                });
            }
            return result;
        }

        public async Task<long?> CreateAsync(MenuMasterRequest request)
        {
            await using var connection = new SqlConnection(ConnectionString);
            await using var command = new SqlCommand("C358413_imguru.SP_Insert_Menu_Master", connection)
            { CommandType = CommandType.StoredProcedure, CommandTimeout = 120 };
            command.Parameters.Add("@Page_Name", SqlDbType.NVarChar, 500).Value = request.PageName.Trim();
            command.Parameters.Add("@Page_URL", SqlDbType.NVarChar, -1).Value = string.IsNullOrWhiteSpace(request.PageUrl) ? "Default.aspx" : request.PageUrl.Trim();
            command.Parameters.Add("@Page_UnderID", SqlDbType.BigInt).Value = request.PageUnderId;
            command.Parameters.Add("@Page_UnderName", SqlDbType.NVarChar, 500).Value = request.PageUnderName?.Trim() ?? string.Empty;
            command.Parameters.Add("@Page_Stage", SqlDbType.Int).Value = request.PageStage;
            command.Parameters.Add("@Page_PlaceOrder", SqlDbType.Int).Value = request.PagePlaceOrder;
            command.Parameters.Add("@Page_DisplayAll", SqlDbType.Int).Value = request.PageDisplayAll == 1 ? 1 : 0;
            await connection.OpenAsync();
            var result = await command.ExecuteScalarAsync();
            if (result == null || result == DBNull.Value) return null;
            return long.TryParse(result.ToString(), out var pageId) ? pageId : null;
        }

        public async Task UpdateAsync(long pageId, MenuMasterRequest request)
        {
            await using var connection = new SqlConnection(ConnectionString);

            await using var command = new SqlCommand(
                "C358413_imguru.SP_Update_Menu_Master",
                connection)
            {
                CommandType = CommandType.StoredProcedure,
                CommandTimeout = 120
            };

            command.Parameters.Add("@PK_PageID", SqlDbType.BigInt)
                .Value = pageId;

            command.Parameters.Add("@Page_Name", SqlDbType.NVarChar, 500)
                .Value = request.PageName?.Trim() ?? string.Empty;

            command.Parameters.Add("@Page_URL", SqlDbType.NVarChar, -1)
                .Value = string.IsNullOrWhiteSpace(request.PageUrl)
                    ? "Default.aspx"
                    : request.PageUrl.Trim();

            command.Parameters.Add("@Page_UnderID", SqlDbType.BigInt)
                .Value = request.PageUnderId;

            command.Parameters.Add("@Page_UnderName", SqlDbType.NVarChar, 500)
                .Value = request.PageUnderName?.Trim() ?? string.Empty;

            command.Parameters.Add("@Page_Stage", SqlDbType.Int)
                .Value = request.PageStage;

            command.Parameters.Add("@Page_DisplayAll", SqlDbType.Int)
                .Value = request.PageDisplayAll == 1 ? 1 : 0;

            await connection.OpenAsync();

            await command.ExecuteNonQueryAsync();
        }
        public async Task UpdateAsyncold(long pageId, MenuMasterRequest request)
        {
            await using var connection = new SqlConnection(ConnectionString);
            await using var command = new SqlCommand("C358413_imguru.SP_Update_Menu_Master", connection)
            { CommandType = CommandType.StoredProcedure, CommandTimeout = 120 };
            command.Parameters.Add("@PK_PageID", SqlDbType.BigInt).Value = pageId;
            command.Parameters.Add("@Page_Name", SqlDbType.NVarChar, 500).Value = request.PageName.Trim();
            command.Parameters.Add("@Page_URL", SqlDbType.NVarChar, -1).Value = string.IsNullOrWhiteSpace(request.PageUrl) ? "Default.aspx" : request.PageUrl.Trim();
            command.Parameters.Add("@Page_UnderID", SqlDbType.BigInt).Value = request.PageUnderId;
            command.Parameters.Add("@Page_UnderName", SqlDbType.NVarChar, 500).Value = request.PageUnderName?.Trim() ?? string.Empty;
            command.Parameters.Add("@Page_Stage", SqlDbType.Int).Value = request.PageStage;
            command.Parameters.Add("@Page_PlaceOrder", SqlDbType.Int).Value = request.PagePlaceOrder;
            command.Parameters.Add("@Page_DisplayAll", SqlDbType.Int).Value = request.PageDisplayAll == 1 ? 1 : 0;
            await connection.OpenAsync();
            await command.ExecuteScalarAsync();
        }

        private static string GetString(SqlDataReader r, string c) { var i = r.GetOrdinal(c); return r.IsDBNull(i) ? string.Empty : r.GetValue(i)?.ToString() ?? string.Empty; }
        private static long GetLong(SqlDataReader r, string c) { var i = r.GetOrdinal(c); return r.IsDBNull(i) ? 0 : Convert.ToInt64(r.GetValue(i)); }
        private static int GetInt(SqlDataReader r, string c) { var i = r.GetOrdinal(c); return r.IsDBNull(i) ? 0 : Convert.ToInt32(r.GetValue(i)); }
        private static int? GetNullableInt(SqlDataReader r, string c) { var i = r.GetOrdinal(c); return r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i)); }
    }
}
