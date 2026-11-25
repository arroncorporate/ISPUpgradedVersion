namespace ArronInsurance.Api.DTOs;

public class LoginRequest
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
}

public class LoginResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public long UserId { get; set; }
    public string Email { get; set; } = "";
    public int LoginType { get; set; }
    public int? LocationId { get; set; }
    public bool OtpRequired { get; set; }

    public string login_Firstname { get; set; } = "";
    public string login_lastname { get; set; } = "";
}

public class LoginResult
{
    public long pk_loginId { get; set; }
    public string login_Firstname { get; set; } = "";
    public string login_lastname { get; set; } = "";
    public int login_userType { get; set; }
    public bool login_status { get; set; }
    public int? FK_LocationID { get; set; }
    public string login_email { get; set; } = "";



}

public class OtpRequest
{
    public int UserId { get; set; }
    public string Email { get; set; } = "";
}

public class OtpVerifyRequest
{
    public int UserId { get; set; }
    public string Otp { get; set; } = "";
}

public class OtpResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public bool LockedOut { get; set; }
    public int MinutesRemaining { get; set; }

    // JWT token returned after successful OTP verification
    public string Token { get; set; } = "";

    // Token expiry time in minutes
    public int ExpiresIn { get; set; }
}

