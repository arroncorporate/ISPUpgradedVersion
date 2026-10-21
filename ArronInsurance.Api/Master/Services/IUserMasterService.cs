using ArronInsurance.Api.Master.DTOs;

namespace ArronInsurance.Api.Master.Services;

public interface IUserMasterService
{
    Task<List<LocationDto>> GetLocationsAsync();
    Task<List<UserMasterListDto>> GetUsersAsync(int locationId);
    Task<List<UnderAccountDto>> GetUnderAccountsAsync(int locationId);
    Task<UserMasterResponse> SaveAsync(UserMasterRequest request, int currentLoginId);
    Task<UserMasterResponse> UpdateAsync(UserMasterRequest request, int currentLoginId);
    Task<UserMasterResponse> DeleteAsync(int userId, int currentLoginId);
    Task<UserMasterRequest?> GetByIdAsync(int userId, int currentLoginId);
}
