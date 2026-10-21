using ArronInsurance.Api.Master.DTOs;
namespace ArronInsurance.Api.Master.Services
{
    public interface IMenuMasterService
    {
        Task<List<MenuMasterDto>> GetAllAsync();
        Task<List<MenuMasterDto>> GetParentsAsync();
        Task<MenuMasterDto?> GetByIdAsync(long pageId);
        Task<MenuMasterResponse> CreateAsync(MenuMasterRequest request);
        Task<MenuMasterResponse> UpdateAsync(long pageId, MenuMasterRequest request);
    }
}
