namespace ArronInsurance.Api.DTOs
{
    public class PortalNotificationDto
    {

        public long NotificationId { get; set; }

        public long ResponseId { get; set; }

        public string NotificationTitle { get; set; } = string.Empty;

        public string NotificationMessage { get; set; } = string.Empty;

        public bool IsRead { get; set; }

        public DateTime CreatedDate { get; set; }

        public long QuoteId { get; set; }
        public long QuotationId { get; set; }
    }
}
