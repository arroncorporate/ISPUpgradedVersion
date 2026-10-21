using ArronInsurance.Api.Master.DTOs;
using ArronInsurance.Api.Master.Repositories;
namespace ArronInsurance.Api.Master.Services
{
    public class MenuMasterService : IMenuMasterService
    {
        private readonly IMenuMasterRepository _repository;
        public MenuMasterService(IMenuMasterRepository repository) => _repository = repository;
        public async Task<List<MenuMasterDto>> GetAllAsync() => (await _repository.GetAllAsync()).OrderBy(x => x.PageId).ToList();
        public async Task<List<MenuMasterDto>> GetParentsAsync() => (await _repository.GetAllAsync()).Where(x => x.PageUnderId == 0).OrderBy(x => x.PagePlaceOrder ?? int.MaxValue).ThenBy(x => x.PageId).ToList();
        public async Task<MenuMasterDto?> GetByIdAsync(long pageId) => pageId <= 0 ? null : (await _repository.GetAllAsync()).FirstOrDefault(x => x.PageId == pageId);
        public async Task<MenuMasterResponse> CreateAsync(MenuMasterRequest request) { Validate(request); var id = await _repository.CreateAsync(request); return new MenuMasterResponse { Success = true, Message = "Menu saved successfully.", PageId = id }; }
        public async Task<MenuMasterResponse> UpdateAsync(long pageId, MenuMasterRequest request) { if (pageId <= 0) throw new ArgumentException("Invalid Page ID."); Validate(request); await _repository.UpdateAsync(pageId, request); return new MenuMasterResponse { Success = true, Message = "Menu updated successfully.", PageId = pageId }; }
        private static void Validate(MenuMasterRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (string.IsNullOrWhiteSpace(request.PageName)) throw new ArgumentException("Page Name is required.");
            if (request.PageUnderId < 0) throw new ArgumentException("Invalid Page Under ID.");
            if (request.PageStage < 0) throw new ArgumentException("Invalid Page Stage.");
            if (request.PagePlaceOrder < 0) throw new ArgumentException("Invalid Order Place.");
            if (request.PageDisplayAll != 0 && request.PageDisplayAll != 1) throw new ArgumentException("Display All must be 0 or 1.");
        }
    }
}
