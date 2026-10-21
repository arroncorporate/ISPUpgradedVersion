using ArronInsurance.Api.DTOs;

namespace ArronInsurance.Api.Services;

public interface IAuthService
{
    Task<LoginResponse> LoginAsync(LoginRequest request, string ipAddress);
}
