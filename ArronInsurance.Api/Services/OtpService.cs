using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Net;
using System.Net.Mail;
namespace ArronInsurance.Api.Services;

public class OtpService : IOtpService
{
    private readonly InsuranceDbContext _db;
    private readonly IConfiguration _config;
    private readonly IJwtService _jwtService;

    public OtpService(InsuranceDbContext db, IConfiguration config, IJwtService jwtService)
    {
        _db = db;
        _config = config;
        _jwtService = jwtService;
    }

    public async Task<OtpResponse> RequestOtpAsync(int userId, string email)
    {
        var locked = await GetLockAsync(userId);
        if (locked.LockedOut)
            return locked;

        int window = _config.GetValue<int>("Otp:RequestWindowMinutes", 10);
        int max = _config.GetValue<int>("Otp:MaxRequestsPerWindow", 3);

        var allowed = new SqlParameter("@Allowed", SqlDbType.Bit)
        {
            Direction = ParameterDirection.InputOutput,
            Value = false
        };

        await _db.Database.ExecuteSqlRawAsync(
            "EXEC C358413_imguru.SP_OTP_CanRequestOTP @UserID,@WindowMinutes,@MaxRequests,@Allowed OUTPUT",
            new SqlParameter("@UserID", userId),
            new SqlParameter("@WindowMinutes", window),
            new SqlParameter("@MaxRequests", max),
            allowed);

        if (allowed.Value == DBNull.Value || !Convert.ToBoolean(allowed.Value))
            return new OtpResponse
            {
                Success = false,
                Message = "Too many OTP requests. Please wait a few minutes before trying again."
            };

        string otp = Random.Shared.Next(100000, 1000000).ToString();

        await _db.Database.ExecuteSqlRawAsync(
            "EXEC C358413_imguru.SP_OTP_SaveOTP @UserID,@Email,@OTP",
            new SqlParameter("@UserID", userId),
            new SqlParameter("@Email", email),
            new SqlParameter("@OTP", otp));

        await SendOtpAsync(email, otp);

        return new OtpResponse
        {
            Success = true,
            Message = "A new OTP has been sent to your registered email."
        };
    }

    public async Task<OtpResponse> VerifyOtpAsync(int userId, string otp)
    {
        var locked = await GetLockAsync(userId);
        if (locked.LockedOut)
            return locked;

        var success = new SqlParameter("@Success", SqlDbType.Bit)
        {
            Direction = ParameterDirection.InputOutput,
            Value = false
        };

        await _db.Database.ExecuteSqlRawAsync(
            "EXEC C358413_imguru.SP_OTP_VerifyOTP @UserID,@OTP,@Success OUTPUT",
            new SqlParameter("@UserID", userId),
            new SqlParameter("@OTP", otp?.Trim() ?? ""),
            success);

        //if (success.Value != DBNull.Value && Convert.ToBoolean(success.Value))
        //    return new OtpResponse
        //    {
        //        Success = true,
        //        Message = "OTP verified successfully."
        //    }; hz

        if (success.Value != DBNull.Value && Convert.ToBoolean(success.Value))
        {
            // Get user details after successful OTP verification
            var userInfo = await _db.Database
                .SqlQueryRaw<LoginResult>(
                    @"SELECT
                pk_loginId,
                login_Firstname,
                login_lastname,
                login_userType,
                login_status,
                FK_LocationID,
                login_email
              FROM C358413_imguru.User_Login_master
              WHERE pk_loginId = @UserID",
                    new SqlParameter("@UserID", userId))
                .FirstOrDefaultAsync();

            if (userInfo == null)
            {
                return new OtpResponse
                {
                    Success = false,
                    Message = "User information could not be found."
                };
            }

            // Generate JWT only after successful OTP verification
            var token = _jwtService.GenerateToken(
                userInfo.pk_loginId,
                userInfo.login_email,
                userInfo.login_userType,
                userInfo.FK_LocationID
            );

            var expiryMinutes =
                _config.GetValue<int>(
                    "Jwt:ExpiryMinutes",
                    30
                );

            return new OtpResponse
            {
                Success = true,
                Message = "OTP verified successfully.",
                Token = token,
                ExpiresIn = expiryMinutes
            };
        }

        int maxFailed = _config.GetValue<int>("Otp:MaxFailedVerifyAttempts", 3);
        int lockout = _config.GetValue<int>("Otp:BaseLockoutMinutes", 15);

        await _db.Database.ExecuteSqlRawAsync(
            "EXEC C358413_imguru.SP_OTP_RecordFailedVerify @UserID,@CaptchaThreshold,@MaxFailedAttempts,@BaseLockoutMinutes",
            new SqlParameter("@UserID", userId),
            new SqlParameter("@CaptchaThreshold", 3),
            new SqlParameter("@MaxFailedAttempts", maxFailed),
            new SqlParameter("@BaseLockoutMinutes", lockout));

        locked = await GetLockAsync(userId);
        return locked.LockedOut
            ? locked
            : new OtpResponse
            {
                Success = false,
                Message = "Invalid or Expired OTP"
            };
    }

    private async Task<OtpResponse> GetLockAsync(int userId)
    {
        var minutes = new SqlParameter("@MinutesRemaining", SqlDbType.Int)
        {
            Direction = ParameterDirection.InputOutput,
            Value = 0
        };

        var isLocked = new SqlParameter("@IsLocked", SqlDbType.Bit)
        {
            Direction = ParameterDirection.InputOutput,
            Value = false
        };

        await _db.Database.ExecuteSqlRawAsync(
            "EXEC C358413_imguru.SP_OTP_IsUserLockedOut @UserID,@MinutesRemaining OUTPUT,@IsLocked OUTPUT",
            new SqlParameter("@UserID", userId),
            minutes,
            isLocked);

        bool locked = isLocked.Value != DBNull.Value && Convert.ToBoolean(isLocked.Value);
        int remaining = minutes.Value == DBNull.Value ? 0 : Convert.ToInt32(minutes.Value);

        return new OtpResponse
        {
            Success = !locked,
            LockedOut = locked,
            MinutesRemaining = remaining,
            Message = locked
                ? $"Too many failed attempts. Please try again in {remaining} minute(s)."
                : ""
        };
    }

    private async Task SendOtpAsyncAdani(string email, string otp)
    {
        string username = Environment.GetEnvironmentVariable("ARRON_SMTP_USERNAME")
            ?? _config["Smtp:Username"] ?? "";

        string password = Environment.GetEnvironmentVariable("ARRON_SMTP_PASSWORD")
            ?? _config["Smtp:Password"] ?? "";

        using var mail = new MailMessage();

        mail.From = new MailAddress(
            _config["Smtp:FromEmail"] ?? "insuranceportal@adani.com",
            _config["Smtp:FromName"] ?? "Adani Insurance Portal");

        mail.To.Add(email);
        mail.Subject = "Your One-Time Password (OTP) - Adani Insurance Portal";
        mail.IsBodyHtml = true;

        mail.Body = @"
<!DOCTYPE html>
<html>
<head>
    <meta charset='UTF-8' />
    <title>Adani Insurance Portal - OTP</title>
</head>

<body style='margin:0;padding:0;background-color:#f4f6f9;
             font-family:Segoe UI,Arial,Helvetica,sans-serif;'>

<table width='100%' cellpadding='0' cellspacing='0' border='0'
       style='background-color:#f4f6f9;padding:30px 0;'>
    <tr>
        <td align='center'>
            <table width='680' cellpadding='0' cellspacing='0' border='0'
                   style='background-color:#ffffff;border-collapse:collapse;'>

                <tr>
                    <td align='center'
                        style='background-color:#063b70;color:#ffffff;
                               padding:26px 20px;font-size:30px;font-weight:bold;'>
                        Adani Insurance Portal
                    </td>
                </tr>

                <tr>
                    <td style='padding:55px 40px 40px 40px;color:#333333;'>

                        <p style='margin:0 0 22px 0;font-size:17px;line-height:28px;'>
                            Dear User,
                        </p>

                        <p style='margin:0 0 22px 0;font-size:17px;
                                  line-height:30px;color:#444444;'>
                            We received a request to sign in to your
                            Adani Insurance Portal account. Please use
                            the following One-Time Password (OTP):
                        </p>

                        <table width='100%' cellpadding='0' cellspacing='0' border='0'>
                            <tr>
                                <td align='center' style='padding:18px 0 30px 0;'>
                                    <div style='display:inline-block;
                                                background-color:#eef4ff;
                                                border:2px dashed #063b70;
                                                border-radius:8px;
                                                padding:18px 45px;
                                                color:#063b70;
                                                font-size:38px;
                                                font-weight:bold;
                                                letter-spacing:10px;'>
                                        " + WebUtility.HtmlEncode(otp) + @"
                                    </div>
                                </td>
                            </tr>
                        </table>

                        <p style='margin:8px 0 22px 0;font-size:17px;
                                  line-height:28px;color:#444444;'>
                            <strong>OTP Validity:</strong> 5 Minutes
                        </p>

                        <p style='margin:0 0 22px 0;font-size:17px;
                                  line-height:30px;color:#444444;'>
                            For your security, please do not share this OTP
                            with anyone. Adani will never ask for your OTP
                            via phone, email, or message.
                        </p>

                        <p style='margin:0 0 35px 0;font-size:17px;
                                  line-height:30px;color:#444444;'>
                            If you did not request this OTP, please ignore
                            this email.
                        </p>

                        <p style='margin:0;font-size:17px;line-height:28px;color:#333333;'>
                            Regards,<br />
                            <strong>Adani Insurance Brokers Private Limited</strong>
                        </p>

                    </td>
                </tr>

                <tr>
                    <td align='center'
                        style='background-color:#f2f2f2;padding:15px;
                               color:#777777;font-size:12px;line-height:20px;'>
                        This is an automatically generated email.
                        Please do not reply.
                    </td>
                </tr>

            </table>
        </td>
    </tr>
</table>

</body>
</html>";

        string smtpHost = _config["Smtp:Host"] ?? "smtp.adani.com";
        int smtpPort = _config.GetValue<int>("Smtp:Port", 25);
        bool enableSsl = _config.GetValue<bool>("Smtp:EnableSsl", false);
        bool useDefaultCredentials =
            _config.GetValue<bool>("Smtp:UseDefaultCredentials", true);

        using var smtp = new SmtpClient(smtpHost, smtpPort)
        {
            EnableSsl = enableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = useDefaultCredentials
        };

        if (!useDefaultCredentials)
        {
            if (string.IsNullOrWhiteSpace(username) ||
                string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException(
                    "SMTP username/password are required when default credentials are disabled.");
            }

            smtp.Credentials = new System.Net.NetworkCredential(username, password);
        }

        await smtp.SendMailAsync(mail);
    }


    private async Task SendOtpAsync(string email, string otp)
    {
        string username = Environment.GetEnvironmentVariable("ARRON_SMTP_USERNAME")
            ?? _config["Smtp:Username"] ?? "";

        string password = Environment.GetEnvironmentVariable("ARRON_SMTP_PASSWORD")
            ?? _config["Smtp:Password"] ?? "";

        using var mail = new MailMessage();
        mail.From = new MailAddress(
            _config["Smtp:FromEmail"] ?? username,
            _config["Smtp:FromName"] ?? "Adani Insurance Portal");
        mail.To.Add(email);
        mail.Subject = "Your One-Time Password (OTP) - Adani Insurance Portal";
        mail.IsBodyHtml = true;
        //mail.Body = "<html><body style='font-family:Segoe UI,Arial'>" +
        //            "<h2>Adani Insurance Portal</h2>" +
        //            "<p>Dear User,</p>" +
        //            "<p>We received a request to sign in to your account.</p>" +
        //            "<p style='font-size:30px;font-weight:bold;letter-spacing:8px'>" +
        //            WebUtility.HtmlEncode(otp) +
        //            "</p><p><b>OTP Validity:</b> 5 Minutes</p>" +
        //            "<p>For your security, please do not share this OTP with anyone.</p>" +
        //            "<p>Regards,<br/><b>Arron Insurance Brokers Private Limited</b></p>" +
        //            "<p style='font-size:12px'>This is an automatically generated email. Please do not reply.</p>" +
        //            "</body></html>";
        mail.Body = @"
<!DOCTYPE html>
<html>
<head>
    <meta charset='UTF-8' />
    <title>Adani Insurance Portal - OTP</title>
</head>

<body style='margin:0;padding:0;background-color:#f4f6f9;
             font-family:Segoe UI,Arial,Helvetica,sans-serif;'>

<table width='100%' cellpadding='0' cellspacing='0' border='0'
       style='background-color:#f4f6f9;padding:30px 0;'>

    <tr>
        <td align='center'>

            <!-- Main Email Container -->
            <table width='680' cellpadding='0' cellspacing='0' border='0'
                   style='background-color:#ffffff;
                          border-collapse:collapse;'>

                <!-- Header -->
                <tr>
                    <td align='center'
                        style='background-color:#063b70;
                               color:#ffffff;
                               padding:26px 20px;
                               font-size:30px;
                               font-weight:bold;'>
                        Adani Insurance Portal
                    </td>
                </tr>

                <!-- Body -->
                <tr>
                    <td style='padding:55px 40px 40px 40px;
                               color:#333333;'>

                        <p style='margin:0 0 22px 0;
                                  font-size:17px;
                                  line-height:28px;'>
                            Dear User,
                        </p>

                        <p style='margin:0 0 22px 0;
                                  font-size:17px;
                                  line-height:30px;
                                  color:#444444;'>
                            We received a request to sign in to your
                            Adani Insurance Portal account. Please use
                            the following One-Time Password (OTP):
                        </p>

                        <!-- OTP -->
                        <table width='100%' cellpadding='0' cellspacing='0'
                               border='0'>
                            <tr>
                                <td align='center'
                                    style='padding:18px 0 30px 0;'>

                                    <div style='display:inline-block;
                                                background-color:#eef4ff;
                                                border:2px dashed #063b70;
                                                border-radius:8px;
                                                padding:18px 45px;
                                                color:#063b70;
                                                font-size:38px;
                                                font-weight:bold;
                                                letter-spacing:10px;'>

                                        " + WebUtility.HtmlEncode(otp) + @"

                                    </div>

                                </td>
                            </tr>
                        </table>

                        <p style='margin:8px 0 22px 0;
                                  font-size:17px;
                                  line-height:28px;
                                  color:#444444;'>
                            <strong>OTP Validity:</strong> 5 Minutes
                        </p>

                        <p style='margin:0 0 22px 0;
                                  font-size:17px;
                                  line-height:30px;
                                  color:#444444;'>
                            For your security, please do not share this OTP
                            with anyone. Adani will never ask for your OTP
                            via phone, email, or message.
                        </p>

                        <p style='margin:0 0 35px 0;
                                  font-size:17px;
                                  line-height:30px;
                                  color:#444444;'>
                            If you did not request this OTP, please ignore
                            this email.
                        </p>

                        <p style='margin:0;
                                  font-size:17px;
                                  line-height:28px;
                                  color:#333333;'>
                            Regards,<br />
                            <strong>
                                Arron Insurance Brokers Private Limited
                            </strong>
                        </p>

                    </td>
                </tr>

                <!-- Footer -->
                <tr>
                    <td align='center'
                        style='background-color:#f2f2f2;
                               padding:15px;
                               color:#777777;
                               font-size:12px;
                               line-height:20px;'>

                        This is an automatically generated email.
                        Please do not reply.

                    </td>
                </tr>

            </table>

        </td>
    </tr>

</table>

</body>
</html>";

        using var smtp = new SmtpClient(
            _config["Smtp:Host"] ?? "smtp.office365.com",
            _config.GetValue<int>("Smtp:Port", 587))
        {
            //EnableSsl = true,
            EnableSsl = _config.GetValue<bool>("Smtp:EnableSsl", true),
            UseDefaultCredentials = false,
            Credentials = new System.Net.NetworkCredential(username, password)
        };

        await smtp.SendMailAsync(mail);
    }
}
