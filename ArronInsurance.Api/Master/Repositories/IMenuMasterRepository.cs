using ArronInsurance.Api.Master.DTOs;

namespace ArronInsurance.Api.Master.Repositories
{
    public interface IMenuMasterRepository
    {
        Task<List<MenuMasterDto>> GetAllAsync();
        Task<long?> CreateAsync(MenuMasterRequest request);
        Task UpdateAsync(long pageId, MenuMasterRequest request);
    }
}
