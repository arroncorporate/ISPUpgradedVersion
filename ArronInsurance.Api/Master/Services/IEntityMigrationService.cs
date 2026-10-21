using ArronInsurance.Api.Master.DTOs;

namespace ArronInsurance.Api.Master.Services;

public interface IEntityMigrationService
{
    Task<List<ListedEntityDto>> GetListedEntitiesAsync();
    Task<List<EntityMigrationDto>> GetListAsync(string? coCode, string? name);
    Task<EntityMigrationDto?> GetByIdAsync(int id);
    Task<EntityMigrationResponse> SaveAsync(EntityMigrationRequest request, int currentLoginId);
    Task<EntityMigrationResponse> UpdateAsync(EntityMigrationRequest request, int currentLoginId);
    Task<EntityMigrationResponse> DeleteAsync(int id, int currentLoginId);
    Task<EntityMigrationResponse> BulkDeleteAsync(List<int> ids, int currentLoginId);

    Task<List<EntityMigrationDto>> ValidateUploadAsync(Stream file);
    Task<EntityMigrationResponse> BulkSaveAsync(List<EntityMigrationDto> records, int currentLoginId);

    byte[] BuildTemplate();
    Task<byte[]> ExportAsync(string? coCode, string? name);
}