namespace ArronInsurance.Api.DTOs
{
    public class QueryAttachmentDto
    {
        public long AttachmentId { get; set; }

        public long MessageId { get; set; }

        public string FileName { get; set; } = string.Empty;

        public string ContentType { get; set; } = string.Empty;

        public long FileSize { get; set; }

        public int UploadedByLoginId { get; set; }

        public string UploadedByType { get; set; } = string.Empty;

        public DateTime CreatedDate { get; set; }
    }
}
