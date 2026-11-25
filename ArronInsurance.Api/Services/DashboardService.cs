using System.Data;
using System.Data.Common;
using System.Globalization;
using ArronInsurance.Api.DTOs;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ArronInsurance.Api.Data;

namespace ArronInsurance.Api.Services;

public class DashboardService : IDashboardService
{
    private readonly InsuranceDbContext _db;

    public DashboardService(InsuranceDbContext db)
    {
        _db = db;
    }

    public async Task<DashboardResponse> GetDashboardAsync(long userId, int loginType, int locationId)
    {
        var result = new DashboardResponse
        {
            UserId = userId,
            LoginType = loginType,
            LocationId = locationId,
            Visibility = GetVisibility(loginType)
        };

        try
        {
            var clients = await GetClientListAsync(locationId);
            result.Clients = clients;
            result.UserName = clients.FirstOrDefault(x => x.UserId == userId)?.DisplayName ?? "User";

            // This follows the Page_Load/GetVisiblePanelUserWise flow in the old Default.aspx.cs.
            if (loginType == 1)
            {
                result.RenewalPolicies = await GetRenewalPoliciesAsync(locationId);
                result.ProspectiveClients = await GetProspectiveClientsAsync(locationId);
                result.LostPolicies = await GetLostPoliciesAsync(locationId);
                result.MarketingRenewals = await GetMarketingRenewalsAsync(userId, loginType, locationId);
                result.RenewedPolicies = await GetRenewedPoliciesAsync(locationId);
                result.MarketingReminders = await GetMarketingNotificationsAsync(userId, loginType, locationId);
                result.NewMarketingRequests = await GetNewMarketingRequestsAsync(userId, loginType, locationId);
            }
            else if (loginType == 6)
            {
                result.MarketingReminders = await GetMarketingNotificationsAsync(userId, loginType, locationId);
                result.NewMarketingRequests = await GetNewMarketingRequestsAsync(userId, loginType, locationId);
            }
            else
            {
                result.NewMarketingRequests = await GetNewMarketingRequestsAsync(userId, loginType, locationId);
            }

            result.Counts = new DashboardCounts
            {
                Renewal = result.RenewalPolicies.Count,
                Prospective = result.ProspectiveClients.Count,
                Lost = result.LostPolicies.Count,
                MarketingRenewal = result.MarketingRenewals.Count,
                Renewed = result.RenewedPolicies.Count,
                FollowUp = result.MarketingReminders.Count,
                NewMarketingRequest = result.NewMarketingRequests.Count,
                TotalRenewalNotification = result.RenewalPolicies.Count
                    + result.ProspectiveClients.Count
                    + result.LostPolicies.Count
                    + result.MarketingRenewals.Count
            };

            result.Message = "Dashboard loaded successfully.";
            return result;
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.Message = ex.Message;
            return result;
        }
    }

    public async Task<CreateQuoteResponse> CreateQuoteAsync(CreateQuoteRequest request)
    {
        try
        {
            var value = await ExecuteScalarAsync(
                "C358413_imguru.SP_Insert_Marketing_UserWise_ClientDetail",
                ("@MarClientID", (object?)request.MarketingClientId),
                ("@ClientType", (object?)request.ClientType),
                ("@FK_UserID", (object?)request.UserId));

            var clientId = ToLong(value);
            if (clientId <= 0)
            {
                return new CreateQuoteResponse
                {
                    Success = false,
                    Message = "The client detail could not be created. The stored procedure did not return a ClientID."
                };
            }

            var requestUrl = GetProductUrl(request.PolicyTypeId);
            if (!string.IsNullOrWhiteSpace(requestUrl))
            {
                var separator = requestUrl.Contains('?') ? "&" : "?";
                requestUrl += $"{separator}clientid={clientId}&callid={request.CallId}&quoteId=0&quotationId=0";
            }

            return new CreateQuoteResponse
            {
                Success = true,
                Message = "Quote request created successfully.",
                ClientId = clientId,
                RequestUrl = requestUrl
            };
        }
        catch (Exception ex)
        {
            return new CreateQuoteResponse
            {
                Success = false,
                Message = ex.Message
            };
        }
    }

    private static DashboardVisibility GetVisibility(int userType)
    {
        if (userType == 1)
        {
            return new DashboardVisibility
            {
                Renewal = true,
                FollowUp = true,
                Renewed = true,
                Marketing = true,
                Other = false
            };
        }

        if (userType == 6)
        {
            return new DashboardVisibility
            {
                Renewal = false,
                FollowUp = true,
                Renewed = true,
                Marketing = true,
                Other = false
            };
        }

        return new DashboardVisibility
        {
            Renewal = true,
            FollowUp = false,
            Renewed = true,
            Marketing = false,
            Other = true
        };
    }

    private async Task<List<ClientDto>> GetClientListAsync(int locationId)
    {
        var rows = await ExecuteProcAsync(
            "C358413_imguru.sp_get_all_LoginDetails",
            ("@flag", (object?)1),
            ("@LocationID", (object?)locationId));

        return rows
            .Select(r => new ClientDto
            {
                UserId = GetLong(r, "pk_LogInId", "pk_loginId", "LoginId"),
                FirstName = GetString(r, "login_FirstName", "login_Firstname", "FirstName"),
                LastName = GetString(r, "login_LastName", "login_lastname", "LastName"),
                UserType = GetInt(r, "login_UserType", "UserType", "login_userType")
            })
            .Where(x => x.UserType != 6)
            .OrderBy(x => x.FirstName)
            .ThenBy(x => x.LastName)
            .ToList();
    }

    private async Task<List<RenewalPolicyDto>> GetRenewalPoliciesAsync(int locationId)
    {
        var fromDate = DateTime.Today;
        var toDate = fromDate.AddDays(10);
        var rows = await ExecuteProcAsync(
            "C358413_imguru.SP_Get_Marketing_RenewalPolicy_NotificationCounter",
            ("@FromDate", (object?)fromDate),
            ("@ToDate", (object?)toDate),
            ("@LocationID", (object?)locationId));

        return rows.Select(r => new RenewalPolicyDto
        {
            InsuredName = GetString(r, "PR_InsuredName", "InsuredName"),
            Product = GetString(r, "Product"),
            Premium = GetDecimal(r, "PR_Final_Amount", "Premium", "FinalAmount"),
            PolicyEndDate = GetDateString(r, "PR_Period_ToDate", "PolicyEndDate", "EndDate")
        }).ToList();
    }

    private async Task<List<ProspectiveClientDto>> GetProspectiveClientsAsync(int locationId)
    {
        var fromDate = DateTime.Today;
        var prosFromDate = fromDate;
        var prosToDate = fromDate.AddDays(-10);

        var rows = await ExecuteProcAsync(
            "C358413_imguru.SP_Get_Prospective_Client_Report",
            ("@FromDate", (object?)prosToDate),
            ("@ToDate", (object?)prosFromDate),
            ("@LocationID", (object?)locationId));

        return rows.Select(r => new ProspectiveClientDto
        {
            Product = GetString(r, "Product"),
            CreatedDate = GetDateString(r, "CDate"),
            InsuredName = GetString(r, "InsuredName"),
            TotalAmount = GetDecimal(r, "TotalAmount"),
            IntermediaryName = GetString(r, "IntermediatryName", "IntermediaryName"),
            Url = GetString(r, "URL", "Url"),
            QuotationId = GetLong(r, "QuotationID", "QuotationId"),
            QuoteId = GetLong(r, "QuoteID", "QuoteId"),
            Created = GetDateString(r, "Created")
        }).ToList();
    }

    private async Task<List<LostPolicyDto>> GetLostPoliciesAsync(int locationId)
    {
        var today = DateTime.Today;
        var lostFromDate = today.AddDays(-1);
        var lostToDate = today.AddDays(-10);

        var rows = await ExecuteProcAsync(
            "C358413_imguru.SP_Get_Lost_PolicyList",
            ("@FromDate", (object?)lostToDate),
            ("@ToDate", (object?)lostFromDate),
            ("@StartRow", (object?)1),
            ("@EndRow", (object?)100000),
            ("@LocationID", (object?)locationId));

        return rows.Select(r => new LostPolicyDto
        {
            InsurerName = GetString(r, "InsurerName"),
            Product = GetString(r, "Product"),
            Premium = GetDecimal(r, "Premium"),
            PolicyEndDate = GetDateString(r, "PolicyEndDate"),
            Created = GetDateString(r, "Created")
        }).ToList();
    }

    private async Task<List<MarketingRenewalDto>> GetMarketingRenewalsAsync(long userId, int userType, int locationId)
    {
        var fromDate = DateTime.Today;
        var toDate = fromDate.AddDays(10).AddYears(3);

        var rows = await ExecuteProcAsync(
            "C358413_imguru.SP_Get_Marketing_RenewalPolicy_List",
            ("@UserType", (object?)userType),
            ("@UserID", (object?)userId),
            ("@FromDate", (object?)fromDate),
            ("@ToDate", (object?)toDate),
            ("@LocationID", (object?)locationId));

        return rows.Select(r =>
        {
            var endDateValue = GetDateValue(r, "EndDate", "PolicyEndDate");
            return new MarketingRenewalDto
            {
                InsuredName = GetString(r, "InsuredName"),
                Product = GetString(r, "Product"),
                Premium = GetDecimal(r, "Premium"),
                EndDate = FormatDate(endDateValue),
                UserName = GetString(r, "login_FirstName", "login_Firstname"),
                LeftDays = endDateValue.HasValue ? (endDateValue.Value.Date - DateTime.Today).Days : 0
            };
        }).ToList();
    }

    private async Task<List<RenewedPolicyDto>> GetRenewedPoliciesAsync(int locationId)
    {
        var toDate = DateTime.Now;
        var fromDate = toDate.AddDays(-7);

        var rows = await ExecuteProcAsync(
            "C358413_imguru.SP_Get_Renewed_PolicyList",
            ("@FromDate", (object?)fromDate),
            ("@ToDate", (object?)toDate),
            ("@LocationID", (object?)locationId));

        return rows.Select(r => new RenewedPolicyDto
        {
            Product = GetString(r, "Product"),
            InsurerName = GetString(r, "InsurerName"),
            RenewDate = GetDateString(r, "Renew_Date", "RenewDate"),
            PolicyStartDate = GetDateString(r, "PolicyStartDate"),
            PolicyEndDate = GetDateString(r, "PolicyEndDate"),
            Premium = GetDecimal(r, "Premium"),
            Created = GetDateString(r, "Created"),
            Url = GetString(r, "URL", "Url")
        }).ToList();
    }

    private async Task<List<MarketingReminderDto>> GetMarketingNotificationsAsync(long userId, int userType, int locationId)
    {
        var fromDate = DateTime.Today;
        var toDate = fromDate.AddDays(4);

        var rows = await ExecuteProcAsync(
            "C358413_imguru.SP_Get_Marketing_Daily_Call_Master_Reminder",
            ("@LoginType", (object?)userType),
            ("@FK_LoginID", (object?)userId),
            ("@FromDate", (object?)fromDate),
            ("@ToDate", (object?)toDate),
            ("@LocationID", (object?)locationId));

        return rows.Select(r => new MarketingReminderDto
        {
            ClientName = GetString(r, "Call_ClientName", "ClientName"),
            TentativeDate = GetDateString(r, "Call_TentativeDate", "TentativeDate"),
            TentativePremium = GetDecimal(r, "Call_TentativePremium", "TentativePremium"),
            NextFollowDate = GetDateString(r, "NextFollowDate"),
            UserName = GetString(r, "login_Firstname", "login_FirstName", "UserName")
        }).ToList();
    }

    private async Task<List<NewMarketingRequestDto>> GetNewMarketingRequestsAsync(long userId, int userType, int locationId)
    {
        var rows = await ExecuteProcAsync(
            "C358413_imguru.SP_Get_Marketing_Daily_Call_Request_Detail",
            ("@UserType", (object?)userType),
            ("@FK_UserID", (object?)userId),
            ("@LocationID", (object?)locationId));

        var list = new List<NewMarketingRequestDto>();

        foreach (var row in rows)
        {
            var rawLog = GetString(row, "LogDetail");
            var parts = rawLog.Split('|');
            var step = 0;
            if (parts.Length > 0)
                int.TryParse(parts[0], out step);

            var quotationId = GetLong(row, "QuotationID", "QuotationId");
            var quoteId = GetLong(row, "QuoteID", "QuoteId");
            var psId = GetString(row, "PSID", "PsId");

            // Same filter used in the original GridNewMarketingRequest_RowDataBound.
            if (userType != 6 && quotationId.ToString() != "0")
                continue;
            if (userType == 6 && psId != "0" && !string.IsNullOrWhiteSpace(psId))
                continue;

            var item = new NewMarketingRequestDto
            {
                CallId = GetLong(row, "PK_CallID", "CallID", "CallId"),
                CallDate = GetDateString(row, "Call_CDate", "CDate"),
                ClientName = GetString(row, "Call_ClientName", "ClientName"),
                ClientGroupName = GetString(row, "Call_ClientGroupName", "ClientGroupName"),
                ClientType = GetString(row, "Call_ClientType", "ClientType"),
                PolicyType = GetString(row, "Call_PolicyType", "PolicyType"),
                CreatedBy = GetString(row, "CreatedBy"),
                AssignedTo = GetString(row, "AssignedTo"),
                AssignedDate = GetDateString(row, "Call_AssignedDate", "AssignedDate"),
                PolicyTypeId = GetInt(row, "FK_PolicyTypeID", "PolicyTypeID"),
                ClientId = GetLong(row, "FK_ClientID", "ClientID"),
                RawLogDetail = rawLog,
                Status = GetStepWiseStatus(step),
                RequestUrl = GetProductUrl(GetInt(row, "FK_PolicyTypeID", "PolicyTypeID")),
                QuotationId = quotationId,
                QuoteId = quoteId,
                PsId = string.IsNullOrWhiteSpace(psId) ? "0" : psId
            };

            item.PolicyCopies = await GetPolicyCopiesAsync(item.CallId);
            list.Add(item);
        }

        return list;
    }

    private async Task<List<string>> GetPolicyCopiesAsync(long callId)
    {
        if (callId <= 0)
            return new List<string>();

        var rows = await ExecuteProcAsync(
            "C358413_imguru.SP_Get_Marketing_Daily_Call_Policy_Master",
            ("@FK_CallID", (object?)callId));

        return rows
            .Select(r => GetString(r, "ScanPolicy"))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Replace("~", "."))
            .ToList();
    }

    // The old application uses common.StepWiseStatus(). The common.cs source was not part
    // of the supplied Default.aspx.cs, so this is a compile-safe fallback until that method
    // is migrated. The raw LogDetail is also returned to the UI.
    private static string GetStepWiseStatus(int step) => $"Step {step}";

    private static string GetProductUrl(int productTypeId)
    {
        return productTypeId switch
        {
            1 => "~/Fire Risk Quote/NonIndustrial_Fire_PremiumCalc.aspx?Info=1",
            2 => "~/Fire Risk Quote/Industrial_Fire_PremiumCalc.aspx?Info=2",
            3 => "~/Fire Risk Quote/Utilities_Industrial_PremiumCalc.aspx?Info=3",
            4 => "~/Fire Risk Quote/Storage_Fire_PremiumCalc.aspx?Info=4",
            5 => "~/Fire Risk Quote/Tanks_Industrial_PremiumCalc.aspx?Info=5",
            6 => "~/Fire Risk Quote/IAR_PremiumCalc.aspx?Info=6",
            8 => "~/Engineering Risk/Engineering_Above_Risk_Calc_Master.aspx?Info=8",
            9 => "~/CAR/CAR_Above_Risk_Calc_Master.aspx?Info=9",
            10 => "~/MBD/MBD.aspx?Info=10",
            11 => "~/EEI/EEI_Risk_Calc_Master.aspx?Info=11",
            12 => "~/Boiler/Boiler_Risk_Calc_Master.aspx?Info=12",
            13 => "~/CPM/CPM.aspx?Info=13",
            15 or 16 or 17 or 18 or 19 or 20 or 21 => $"~/Marine Insurance/Marine_Import.aspx?Info={productTypeId}",
            22 => "~/Private Vehicle/PrivateVahicale_PremiumCalc.aspx?Info=22",
            23 => "~/Two Wheelers Vehicle/TwoWheelers_PremiumCalc.aspx?Info=23",
            25 or 26 or 27 or 28 or 29 or 30 or 31 or 59 => $"~/Commercial Vehicle/Commercial_PremiumCalc.aspx?Info={productTypeId}",
            32 or 33 => $"~/Personal Accident/Group Personal Accident/GPA_Risk_Calc_Master.aspx?Info={productTypeId}",
            34 or 35 or 36 => $"~/Health/Health_PremiumCalc.aspx?Info={productTypeId}",
            39 => "~/Liability/Workmen_Compensation_PremiumCalc.aspx?Info=39",
            46 => "~/Money/Money_Risk_Calc_Master.aspx?Info=46",
            47 => "~/Liability/Fidelity_Insurance_PremiumCalc.aspx?Info=47",
            48 => "~/Money/Burglary_Risk_Calc_Master.aspx?Info=48",
            _ => ""
        };
    }

    private async Task<List<Dictionary<string, object?>>> ExecuteProcAsync(
        string procedureName,
        params (string Name, object? Value)[] parameters)
    {
        var connection = _db.Database.GetDbConnection();
        var wasClosed = connection.State != ConnectionState.Open;

        try
        {
            if (wasClosed)
                await connection.OpenAsync();

            await using var command = connection.CreateCommand();
            command.CommandText = procedureName;
            command.CommandType = CommandType.StoredProcedure;
            command.CommandTimeout = 120;

            foreach (var parameter in parameters)
            {
                var sqlParameter = new SqlParameter(parameter.Name, parameter.Value ?? DBNull.Value);
                command.Parameters.Add(sqlParameter);
            }

            var rows = new List<Dictionary<string, object?>>();
            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < reader.FieldCount; i++)
                    row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                rows.Add(row);
            }

            return rows;
        }
        finally
        {
            if (wasClosed && connection.State == ConnectionState.Open)
                await connection.CloseAsync();
        }
    }

    private async Task<object?> ExecuteScalarAsync(
        string procedureName,
        params (string Name, object? Value)[] parameters)
    {
        var connection = _db.Database.GetDbConnection();
        var wasClosed = connection.State != ConnectionState.Open;

        try
        {
            if (wasClosed)
                await connection.OpenAsync();

            await using var command = connection.CreateCommand();
            command.CommandText = procedureName;
            command.CommandType = CommandType.StoredProcedure;
            command.CommandTimeout = 120;

            foreach (var parameter in parameters)
                command.Parameters.Add(new SqlParameter(parameter.Name, parameter.Value ?? DBNull.Value));

            return await command.ExecuteScalarAsync();
        }
        finally
        {
            if (wasClosed && connection.State == ConnectionState.Open)
                await connection.CloseAsync();
        }
    }

    private static object? GetValue(Dictionary<string, object?> row, params string[] names)
    {
        foreach (var name in names)
            if (row.TryGetValue(name, out var value))
                return value;
        return null;
    }

    private static string GetString(Dictionary<string, object?> row, params string[] names)
    {
        var value = GetValue(row, names);
        return value == null || value == DBNull.Value ? "" : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    }

    private static int GetInt(Dictionary<string, object?> row, params string[] names)
    {
        var value = GetValue(row, names);
        if (value == null || value == DBNull.Value) return 0;
        return int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var n) ? n : 0;
    }

    private static long GetLong(Dictionary<string, object?> row, params string[] names)
    {
        var value = GetValue(row, names);
        if (value == null || value == DBNull.Value) return 0;
        return long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var n) ? n : 0;
    }

    private static long ToLong(object? value)
    {
        if (value == null || value == DBNull.Value) return 0;
        return long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var n) ? n : 0;
    }

    private static decimal GetDecimal(Dictionary<string, object?> row, params string[] names)
    {
        var value = GetValue(row, names);
        if (value == null || value == DBNull.Value) return 0m;
        return decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out var n) ? n : 0m;
    }

    private static DateTime? GetDateValue(Dictionary<string, object?> row, params string[] names)
    {
        var value = GetValue(row, names);
        if (value == null || value == DBNull.Value) return null;
        if (value is DateTime dt) return dt;
        if (DateTime.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var parsed)) return parsed;
        return null;
    }

    private static string GetDateString(Dictionary<string, object?> row, params string[] names)
        => FormatDate(GetDateValue(row, names));

    private static string FormatDate(DateTime? value)
        => value.HasValue ? value.Value.ToString("dd/MM/yyyy") : "";
    public async Task<DashboardVisibilityDto> GetVisiblePanelUserWiseAsync(
           int userType,
           int userId,
           int locationId)
    {
        var result = new DashboardVisibilityDto();

        if (userType == 1)
        {
            // Same logic as old:
            // GetDetail();
            // GetMarketingNotification();
            // GetNewMarketingRequest();

            await GetDetailAsync(locationId, userId, userType);

            await GetMarketingNotificationAsync(
                locationId,
                userId,
                userType);

            await GetNewMarketingRequestAsync(
                locationId,
                userId,
                userType);

            result.RenewalVisible = true;
            result.FollowUpVisible = true;
            result.RenewedVisible = true;
            result.MarketingVisible = true;
            result.OtherVisible = false;
        }
        else if (userType == 6)
        {
            // Same logic as old:
            // GetMarketingNotification();
            // GetNewMarketingRequest();

            await GetMarketingNotificationAsync(
                locationId,
                userId,
                userType);

            await GetNewMarketingRequestAsync(
                locationId,
                userId,
                userType);

            result.RenewalVisible = false;
            result.FollowUpVisible = true;
            result.RenewedVisible = true;
            result.MarketingVisible = true;
            result.OtherVisible = false;
        }
        else
        {
            // Same logic as old:
            // GetNewMarketingRequest();

            await GetNewMarketingRequestAsync(
                locationId,
                userId,
                userType);

            result.RenewalVisible = true;
            result.FollowUpVisible = false;
            result.RenewedVisible = true;
            result.MarketingVisible = false;
            result.OtherVisible = true;
        }

        return result;
    }

    private async Task GetDetailAsync(
        int locationId,
        int userId,
        int userType)
    {
        // Your existing GetDetail() stored procedure logic
        // will be moved here.
        await Task.CompletedTask;
    }

    private async Task GetMarketingNotificationAsync(
        int locationId,
        int userId,
        int userType)
    {
        // Your existing GetMarketingNotification()
        // stored procedure logic will be moved here.
        await Task.CompletedTask;
    }

    private async Task GetNewMarketingRequestAsync(
        int locationId,
        int userId,
        int userType)
    {
        // Your existing GetNewMarketingRequest()
        // stored procedure logic will be moved here.
        await Task.CompletedTask;
    }




    // Dashboard


    // =====================================================================
    // AGEL - ALL PRODUCTS  (IAR, CGL, Marine, EAR, PEEI, SAT)
    // Rights are applied inside usp_GetAgelRfqPage using @UserId (from JWT):
    //   Super Admin = all, Admin = same branch, others = own records
    // entity = insured name card (AEL, APSEZ, ... Others). Empty / AGEL = all.
    // =====================================================================
    public async Task<AgelProductsResponse> GetAgelProductsAsync(long userId, string? search, string? product, string? entity, int pageNumber, int pageSize)
    {
        var response = new AgelProductsResponse();

        try
        {
            if (pageNumber < 1) pageNumber = 1;
            if (pageSize < 1) pageSize = 10;
            if (pageSize > 100) pageSize = 100;

            var rows = await ExecuteProcAsync(
                "C358413_imguru.usp_GetAgelRfqPage",
                ("@Search", (object?)NullIfEmpty(search)),
                ("@Product", (object?)NullIfEmpty(product)),
                ("@PageNumber", (object?)pageNumber),
                ("@PageSize", (object?)pageSize),
                ("@UserId", (object?)userId),
                ("@Entity", (object?)NullIfEmpty(entity)));

            response.Items = rows.Select(r => new RfqItemDto
            {
                RfqId = GetLong(r, "RfqId"),
                RfqNo = GetString(r, "RfqNo"),
                InsuredName = GetString(r, "InsuredName"),
                Product = GetString(r, "Product"),
                CreatedDate = GetDateString(r, "CreatedDate"),
                CreatedBy = GetString(r, "CreatedBy"),
                Status = "New"
            }).ToList();

            response.Total = rows.Count == 0 ? 0 : GetInt(rows[0], "TotalRecords");
            response.PageNumber = pageNumber;
            response.PageSize = pageSize;
            response.Message = "AGEL products loaded successfully.";
        }
        catch (Exception ex)
        {
            response.Success = false;
            response.Message = ex.Message;
        }

        return response;
    }

    // AGEL summary for the cards (usp_GetAgelProductCounts) - rights wise
    public async Task<AgelProductsResponse> GetAgelSummaryAsync(long userId)
    {
        var response = new AgelProductsResponse();

        try
        {
            var c = await GetAgelCountsAsync(userId);

            response.Total = c.Total;
            response.ProductCounts = new List<ProductCountDto>
            {
                new() { Product = "CGL",    Count = c.CGL },
                new() { Product = "PEEI",   Count = c.PEEI },
                new() { Product = "IAR",    Count = c.IAR },
                new() { Product = "Marine", Count = c.Marine },
                new() { Product = "EAR",    Count = c.EAR },
                new() { Product = "SAT",    Count = c.SAT }
            };
            response.EntityCounts = new List<ProductCountDto>
            {
                new() { Product = "AEL",    Count = c.AEL },
                new() { Product = "APSEZ",  Count = c.APSEZ },
                new() { Product = "ATGL",   Count = c.ATGL },
                new() { Product = "AESL",   Count = c.AESL },
                new() { Product = "APPL",   Count = c.APPL },
                new() { Product = "Others", Count = c.Others },
                new() { Product = "APL",    Count = c.APL },
                new() { Product = "ACC",    Count = c.ACC },
                new() { Product = "Ambuja", Count = c.Ambuja },
                new() { Product = "NDTV",   Count = c.NDTV }
            };
            response.Message = "AGEL counts loaded successfully.";
        }
        catch (Exception ex)
        {
            response.Success = false;
            response.Message = ex.Message;
        }

        return response;
    }

    // AGEL counts from usp_GetAgelProductCounts (single row)
    private async Task<AgelCountsDto> GetAgelCountsAsync(long userId)
    {
        var rows = await ExecuteProcAsync(
            "C358413_imguru.usp_GetAgelProductCounts",
            ("@UserId", (object?)userId));

        if (rows.Count == 0)
            return new AgelCountsDto();

        var r = rows[0];

        return new AgelCountsDto
        {
            CGL = GetInt(r, "CGL"),
            PEEI = GetInt(r, "PEEI"),
            IAR = GetInt(r, "IAR"),
            Marine = GetInt(r, "Marine"),
            EAR = GetInt(r, "EAR"),
            SAT = GetInt(r, "SAT"),
            Total = GetInt(r, "Total"),

            AEL = GetInt(r, "AEL"),
            APSEZ = GetInt(r, "APSEZ"),
            ATGL = GetInt(r, "ATGL"),
            AESL = GetInt(r, "AESL"),
            APPL = GetInt(r, "APPL"),
            APL = GetInt(r, "APL"),
            ACC = GetInt(r, "ACC"),
            Ambuja = GetInt(r, "Ambuja"),
            NDTV = GetInt(r, "NDTV"),
            Others = GetInt(r, "Others")
        };
    }

    private static string? NullIfEmpty(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // Plain SQL helper (parameterised)
    private async Task<List<Dictionary<string, object?>>> ExecuteSqlAsync(
        string sql,
        params (string Name, object? Value)[] parameters)
    {
        var connection = _db.Database.GetDbConnection();
        var wasClosed = connection.State != ConnectionState.Open;

        try
        {
            if (wasClosed)
                await connection.OpenAsync();

            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandType = CommandType.Text;
            command.CommandTimeout = 120;

            foreach (var parameter in parameters)
                command.Parameters.Add(new SqlParameter(parameter.Name, parameter.Value ?? DBNull.Value));

            var rows = new List<Dictionary<string, object?>>();
            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < reader.FieldCount; i++)
                    row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                rows.Add(row);
            }

            return rows;
        }
        finally
        {
            if (wasClosed && connection.State == ConnectionState.Open)
                await connection.CloseAsync();
        }
    }



}
