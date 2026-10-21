namespace ArronInsurance.Api.Master.DTOs
{
    public class MenuMasterDto
    {
        public long PageId { get; set; }
        public string PageName { get; set; } = string.Empty;
        public string PageUrl { get; set; } = string.Empty;
        public long PageUnderId { get; set; }
        public string PageUnderName { get; set; } = string.Empty;
        public int PageStage { get; set; }
        public int? PagePlaceOrder { get; set; }
        public int? PageDisplayAll { get; set; }
    }

    public class MenuMasterRequest
    {
        public long? PageId { get; set; }
        public string PageName { get; set; } = string.Empty;
        public string PageUrl { get; set; } = string.Empty;
        public long PageUnderId { get; set; }
        public string PageUnderName { get; set; } = string.Empty;
        public int PageStage { get; set; }
        public int PagePlaceOrder { get; set; }
        public int PageDisplayAll { get; set; }
    }

    public class MenuMasterResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public long? PageId { get; set; }
    }
}
