using ArronInsurance.Api.DTOs;

namespace ArronInsurance.Api.Services
{
    public interface IMenuService
    {
        //Task<List<MenuItemDto>> GetMenuAsync(long userId);
        Task<List<MenuItemDto>> GetMenuAsync(
               long userId,
               int loginType,
               int locationId);
     
    }
}
