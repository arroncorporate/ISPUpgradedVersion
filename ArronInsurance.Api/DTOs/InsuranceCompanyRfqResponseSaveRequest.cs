
//namespace ArronInsurance.Api.DTOs
//{
//    public class InsuranceCompanyRfqResponseSaveRequest
//    {
//        public List<InsuranceCompanyRfqResponseDetailDto> Details { get; set; } = new();

//        public List<InsuranceCompanyRfqResponseFieldDto> Fields { get; set; } = new();
//    }

//    public class InsuranceCompanyRfqResponseDetailDto
//    {
//        public string SectionCode { get; set; } = string.Empty;

//        public string ItemKey { get; set; } = string.Empty;

//        public string? ItemDescription { get; set; }

//        public bool? Agreed { get; set; }

//        public string? Remark { get; set; }
//    }

//    public class InsuranceCompanyRfqResponseFieldDto
//    {
//        public string FieldCode { get; set; } = string.Empty;

//        public string? FieldValue { get; set; }
//    }

//    public class InsuranceCompanyRfqResponseSaveResultDto
//    {
//        public long ResponseId { get; set; }

//        public string Message { get; set; } = string.Empty;
//    }
//}


namespace ArronInsurance.Api.DTOs
{
    // Common request and response DTO
    //public class InsuranceCompanyRfqResponseDto
    //{
    //    public long ResponseId { get; set; }

    //    public long AssignmentId { get; set; }

    //    public string ResponseStatus { get; set; } = "";

    //    public List<InsuranceCompanyRfqResponseDetailDto> Details { get; set; } = new();

    //    public List<InsuranceCompanyRfqResponseFieldDto> Fields { get; set; } = new();

    //    public List<InsuranceCompanyRfqResponseAttachmentDto> Attachments { get; set; } = new();
    //}

    public class InsuranceCompanyRfqResponseDto
    {
        public long ResponseId { get; set; }
        public long AssignmentId { get; set; }
        public string ResponseStatus { get; set; } = "";
        public string? OverallRemark { get; set; }
        public List<InsuranceCompanyRfqResponseDetailDto> Details { get; set; } = new();
        public List<InsuranceCompanyRfqResponseFieldDto> Fields { get; set; } = new();
        public List<InsuranceCompanyRfqResponseAttachmentDto> Attachments { get; set; } = new();
    }

    // Common save request
    public class InsuranceCompanyRfqResponseSaveRequest
    {
        public List<InsuranceCompanyRfqResponseDetailDto> Details { get; set; } = new();

        public List<InsuranceCompanyRfqResponseFieldDto> Fields { get; set; } = new();
        public string? OverallRemark { get; set; }
    }

    public class InsuranceCompanyRfqResponseDetailDto
    {
        public string SectionCode { get; set; } = string.Empty;

        public string ItemKey { get; set; } = string.Empty;

        public string? ItemDescription { get; set; }

        public bool? Agreed { get; set; }

        public string? Remark { get; set; }
    }

    public class InsuranceCompanyRfqResponseFieldDto
    {
        public string FieldCode { get; set; } = string.Empty;

        public string? FieldValue { get; set; }
    }

    public class InsuranceCompanyRfqResponseSaveResultDto
    {
        public long ResponseId { get; set; }

        public string Message { get; set; } = string.Empty;
    }

    public class IarInsuranceCompanyResponseRemarkDto
    {
        public long ResponseId { get; set; }
        public string? OverallRemark { get; set; }
    }

    public class InsuranceCompanyRfqResponseAttachmentDto
    {
        public long AttachmentId { get; set; }

        public string FileName { get; set; } = string.Empty;

        public string? ContentType { get; set; }

        public long FileSize { get; set; }

        public string? FileUrl { get; set; }
    }


    public class IarInsuranceCompanyOverallRemarkRequestDto
    {
        public string? OverallRemark { get; set; }
    }
}