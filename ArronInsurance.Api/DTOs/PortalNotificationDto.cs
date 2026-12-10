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

        // Populated for query notifications; existing notification fields remain unchanged.
        public bool IsQueryNotification { get; set; }
        public string InsuranceCompanyName { get; set; } = string.Empty;
        public string ProductCode { get; set; } = string.Empty;

        public string RfqNumber { get; set; } = "";
    }
}
