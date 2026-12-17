namespace ArronInsurance.Api.DTOs.InsuranceCompanyRfq;

public sealed class InsuranceCompanyQueryCreateRequest
{
    public string Subject { get; set; } = "";
    public string Message { get; set; } = "";
}

public sealed class InsuranceCompanyQueryReplyRequest
{
    public string Message { get; set; } = "";
}

public sealed class InsuranceCompanyQueryMessageDto
{
    public long MessageId { get; set; }
    public long QueryId { get; set; }
    public int SenderLoginId { get; set; }
    public string SenderType { get; set; } = "";
    public string Message { get; set; } = "";
    public DateTime CreatedDate { get; set; }

    public List<QueryAttachmentDto> Attachments { get; set; } = new();
}

public sealed class InsuranceCompanyQueryDto
{
    public long QueryId { get; set; }
    public long AssignmentId { get; set; }
    public long ResponseId { get; set; }
    public string ProductCode { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Status { get; set; } = "";
    public int CreatedByLoginId { get; set; }
    public string CreatedByType { get; set; } = "";
    public DateTime CreatedDate { get; set; }
    public List<InsuranceCompanyQueryMessageDto> Messages { get; set; } = new();
}
