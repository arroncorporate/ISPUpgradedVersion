using ArronInsurance.Api.Common;
using ArronInsurance.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;


//namespace ArronInsurance.Api.Controllers
//{
//    [ApiController]
//    [Route("api/menu")]
//    public class MenuController : ControllerBase
//    {
//        private readonly IMenuService _menuService;

//        public MenuController(IMenuService menuService)
//        {
//            _menuService = menuService;
//        }

//        [HttpGet]
//        public async Task<IActionResult> GetMenu(
//            [FromQuery] long userId,
//            [FromQuery] int loginType = 1,
//            [FromQuery] int locationId = 1)
//        {
//            if (userId <= 0)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid user ID."
//                });
//            }

//            try
//            {
//                var menu = await _menuService.GetMenuAsync(
//                    userId,
//                    loginType,
//                    locationId);


//                return Ok(new
//                {
//                    success = true,
//                    data = menu
//                });
//            }
//            catch (Exception ex)
//            {
//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to load menu.",
//                    error = ex.Message
//                });
//            }
//        }
//    }
//}


namespace ArronInsurance.Api.Controllers
{
    [ApiController]
    [Route("api/menu")]
    [Authorize]
    public class MenuController : ControllerBase
    {
        private readonly IMenuService _menuService;

        public MenuController(IMenuService menuService)
        {
            _menuService = menuService;
        }

        [HttpGet]
        public async Task<IActionResult> GetMenu(
            [FromQuery] long userId,
            [FromQuery] int loginType = 1,
            [FromQuery] int locationId = 1)
        {
            // Get authenticated UserId from JWT
            var tokenUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                              ?? User.FindFirstValue("sub");

            if (!long.TryParse(tokenUserId, out var jwtUserId) || jwtUserId <= 0)
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Invalid or missing user identity."
                });
            }

            if (userId <= 0)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Invalid user ID."
                });
            }

            try
            {
                var menu = await _menuService.GetMenuAsync(
                    userId,
                    loginType,
                    locationId);

                // Map old WebForms URLs to new URLs
                MapMenuUrls(menu);

                return Ok(new
                {
                    success = true,
                    data = menu
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    success = false,
                    message = "Unable to load menu.",
                    error = ex.Message
                });
            }
        }

        private static void MapMenuUrls(
            IEnumerable<ArronInsurance.Api.DTOs.MenuItemDto> menu)
        {
            foreach (var item in menu)
            {
                // Parent URL
                item.PageUrl = LegacyUrlMapper.Map(item.PageUrl);

                // Child URLs
                if (item.Children != null && item.Children.Count > 0)
                {
                    MapMenuUrls(item.Children);
                }
            }
        }
    }
}