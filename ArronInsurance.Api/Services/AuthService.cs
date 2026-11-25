using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace ArronInsurance.Api.Services;

public class AuthService : IAuthService
{
    private readonly InsuranceDbContext _db;
    private readonly IConfiguration _config;

    public AuthService(InsuranceDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request, string ipAddress)
    {
        if (string.IsNullOrWhiteSpace(request.Username))
            return Fail("Please Enter User Name..!!");

        if (string.IsNullOrWhiteSpace(request.Password))
            return Fail("Please Enter Password..!!");

        var p1 = new SqlParameter("@loginName", request.Username.Trim());
        var p2 = new SqlParameter("@loginPass", request.Password.Trim());

        var users = await _db.Database.SqlQueryRaw<LoginResult>(
            "EXEC C358413_imguru.sp_login @loginName, @loginPass",
            p1, p2).ToListAsync();

        if (users.Count == 0)
            return Fail("Invalid Username or Password.");

        // Select only the active user.
        // This handles the case where an old inactive user
        // and a newly recreated active user have the same username.
        var user = users.FirstOrDefault(x => x.login_status);

        if (user == null)
        {
            // Username/password matched an inactive account.
            return Fail(
                "Your Account is Shutdown.. Please contact Administration..!!");
        }

        //if (!IsIpAllowed(user.pk_loginId, ipAddress))
        //{
        //    return new LoginResponse
        //    {
        //        Success = false,
        //        Message = "IP_DENIED"
        //    };
        //}

        var date = new SqlParameter(
            "@DateTime",
            SqlDbType.DateTime)
        {
            Value = DateTime.Now
        };

        var loginId = new SqlParameter(
            "@LoginId",
            SqlDbType.Int)
        {
            Value = checked((int)user.pk_loginId)
        };

        var ip = new SqlParameter(
            "@ConnectingIP",
            SqlDbType.VarChar,
            50)
        {
            Value = ipAddress ?? ""
        };

        await _db.Database.ExecuteSqlRawAsync(
            "EXEC C358413_imguru.SP_Insert_LoginLogMaster @DateTime, @LoginId, @ConnectingIP",
            date,
            loginId,
            ip);

        return new LoginResponse
        {
            Success = true,
            Message = "Login successful. OTP required.",
            UserId = user.pk_loginId,
            Email = user.login_email,
            LoginType = user.login_userType,
            LocationId = user.FK_LocationID,
            login_Firstname = user.login_Firstname,
            login_lastname= user.login_lastname,
            OtpRequired = true
        };
    }
    public async Task<LoginResponse> LoginAsyncold(LoginRequest request, string ipAddress)
    {
        if (string.IsNullOrWhiteSpace(request.Username))
            return Fail("Please Enter User Name..!!");

        if (string.IsNullOrWhiteSpace(request.Password))
            return Fail("Please Enter Password..!!");

        var p1 = new SqlParameter("@loginName", request.Username.Trim());
        var p2 = new SqlParameter("@loginPass", request.Password.Trim());

        var users = await _db.Database.SqlQueryRaw<LoginResult>(
            "EXEC C358413_imguru.sp_login @loginName, @loginPass",
            p1, p2).ToListAsync();

        if (users.Count == 0)
            return Fail("Invalid Username or Password.");

        var user = users[0];

        if (!user.login_status)
            return Fail("Your Account is Shutdown.. Please contact Administration..!!");

        if (!IsIpAllowed(user.pk_loginId, ipAddress))
            return new LoginResponse { Success = false, Message = "IP_DENIED" };

        var date = new SqlParameter("@DateTime", SqlDbType.DateTime) { Value = DateTime.Now };
        var loginId = new SqlParameter("@LoginId", SqlDbType.Int)
        {
            Value = checked((int)user.pk_loginId)
        };
        var ip = new SqlParameter("@ConnectingIP", SqlDbType.VarChar, 50)
        {
            Value = ipAddress ?? ""
        };

        await _db.Database.ExecuteSqlRawAsync(
            "EXEC C358413_imguru.SP_Insert_LoginLogMaster @DateTime, @LoginId, @ConnectingIP",
            date, loginId, ip);

        return new LoginResponse
        {
            Success = true,
            Message = "Login successful. OTP required.",
            UserId = user.pk_loginId,
            Email = user.login_email,
            LoginType = user.login_userType,
            LocationId = user.FK_LocationID,
            OtpRequired = true
        };
    }

    private bool IsIpAllowed(long userId, string ip)
    {
        var bypass = _config.GetSection("Auth:BypassUserIds").Get<int[]>() ?? Array.Empty<int>();
        if (bypass.Contains((int)userId))
            return true;

        if (ip == "127.0.0.1" || ip == "::1")
            return true;

        var allowed = _config.GetSection("Auth:AllowedIpAddresses").Get<string[]>() ?? Array.Empty<string>();
        return allowed.Contains(ip);
    }

    private static LoginResponse Fail(string message) =>
        new() { Success = false, Message = message };
}
