//using ArronInsurance.Api.Master.UserPermission.DTOs;
//using ArronInsurance.Api.Master.UserPermission.Repositories;

//namespace ArronInsurance.Api.Master.UserPermission.Services;

//public sealed class UserPermissionService : IUserPermissionService
//{
//    private readonly IUserPermissionRepository _repository;

//    public UserPermissionService(IUserPermissionRepository repository)
//    {
//        _repository = repository;
//    }

//    public Task<IReadOnlyList<PermissionUserDto>> GetUsersAsync(int locationId, CancellationToken cancellationToken = default)
//        => _repository.GetUsersAsync(locationId, cancellationToken);

//    public Task<IReadOnlyList<PermissionModuleDto>> GetModulesAsync(CancellationToken cancellationToken = default)
//        => _repository.GetModulesAsync(cancellationToken);

//    public Task<IReadOnlyList<PermissionRowDto>> GetPermissionsAsync(int userId, int locationId, string mode, CancellationToken cancellationToken = default)
//        => _repository.GetPermissionsAsync(userId, locationId, mode, cancellationToken);

//    public Task SaveAsync(SaveUserPermissionRequest request, CancellationToken cancellationToken = default)
//        => _repository.SaveAsync(request, cancellationToken);
//}


using ArronInsurance.Api.Master.UserPermission.DTOs;
using ArronInsurance.Api.Master.UserPermission.Repositories;

namespace ArronInsurance.Api.Master.UserPermission.Services;

public sealed class UserPermissionService : IUserPermissionService
{
    private readonly IUserPermissionRepository _repository;

    public UserPermissionService(
        IUserPermissionRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<PermissionUserDto>> GetUsersAsync(
        CancellationToken cancellationToken = default)
        => _repository.GetUsersAsync(cancellationToken);

    public Task<IReadOnlyList<PermissionModuleDto>> GetModulesAsync(
        CancellationToken cancellationToken = default)
        => _repository.GetModulesAsync(cancellationToken);

    public Task<IReadOnlyList<PermissionRowDto>> GetPermissionsAsync(
        int userId,
        string mode,
        CancellationToken cancellationToken = default)
        => _repository.GetPermissionsAsync(
            userId,
            mode,
            cancellationToken);

    public Task SaveAsync(
        SaveUserPermissionRequest request,
        CancellationToken cancellationToken = default)
        => _repository.SaveAsync(
            request,
            cancellationToken);
}