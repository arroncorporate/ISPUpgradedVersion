//using ArronInsurance.Api.Master.UserPermission.DTOs;

//namespace ArronInsurance.Api.Master.UserPermission.Repositories;

//public interface IUserPermissionRepository
//{
//    Task<IReadOnlyList<PermissionUserDto>> GetUsersAsync(int locationId, CancellationToken cancellationToken = default);
//    Task<IReadOnlyList<PermissionModuleDto>> GetModulesAsync(CancellationToken cancellationToken = default);
//    Task<IReadOnlyList<PermissionRowDto>> GetPermissionsAsync(int userId, int locationId, string mode, CancellationToken cancellationToken = default);
//    Task SaveAsync(SaveUserPermissionRequest request, CancellationToken cancellationToken = default);
//}


using ArronInsurance.Api.Master.UserPermission.DTOs;

namespace ArronInsurance.Api.Master.UserPermission.Repositories;

public interface IUserPermissionRepository
{
    Task<IReadOnlyList<PermissionUserDto>> GetUsersAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PermissionModuleDto>> GetModulesAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PermissionRowDto>> GetPermissionsAsync(
        int userId,
        string mode,
        CancellationToken cancellationToken = default);

    Task SaveAsync(
        SaveUserPermissionRequest request,
        CancellationToken cancellationToken = default);
}