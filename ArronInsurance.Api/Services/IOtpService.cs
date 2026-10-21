using ArronInsurance.Api.DTOs;

namespace ArronInsurance.Api.Services;

public interface IOtpService
{
    Task<OtpResponse> RequestOtpAsync(int userId, string email);
    Task<OtpResponse> VerifyOtpAsync(int userId, string otp);
}
