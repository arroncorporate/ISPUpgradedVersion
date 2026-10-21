namespace ArronInsurance.Api.Services
{
    public interface IJwtService
    {
        string GenerateToken(
            long userId,
            string email,
            int loginType,
            int? locationId);
    }
}
