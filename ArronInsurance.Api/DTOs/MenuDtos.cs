namespace ArronInsurance.Api.DTOs
{
    public class MenuItemDto
    {
        public string PageId { get; set; } = "";
        public string PageName { get; set; } = "";
        public string PageUrl { get; set; } = "";
        public string PageUnderId { get; set; } = "";
        public List<MenuItemDto> Children { get; set; } = new();
       

    }
}
