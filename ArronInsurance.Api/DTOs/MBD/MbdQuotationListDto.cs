// DTOs/MBD/MbdQuotationListDto.cs
// MBD quotation list (replaces MBD/View_MBD_Details.aspx) — same shape as CpmQuotationListDto.
namespace ArronInsurance.Api.DTOs.MBD;

/// <summary>One row of SP_Get_MBD_Quotaqtion_Header_Master / sp_get_Filtered_MBD.</summary>
public sealed class MbdQuotationHeaderDto
{
    public long MbdQuoteId { get; init; }
    /// <summary>MBD_QuotationHeader_Master.QuoteNumber (looked up separately — the old SPs don't return it).</summary>
    public string QuoteNumber { get; set; } = string.Empty;
    public DateTime MbdCdate { get; init; }
    public string MbdInsuredName { get; init; } = string.Empty;
    public int? ProductId { get; init; }
    public string LoginFirstName { get; init; } = string.Empty;
    public long PkLoginId { get; init; }
    public decimal MbdPayablePremium { get; init; }

    /// <summary>"Yes" / null from MBD_Quotation_master.</summary>
    public string? GenerateSlipStatus { get; init; }

    /// <summary>From PlacementSlip_master (placement date/time on the old grid).</summary>
    public DateTime? PsDate { get; set; }
    public bool PsIsTransfer { get; set; }
    public bool PsIsPrint { get; set; }

    public long TotalRow { get; init; }

    public bool IsGenerated =>
        string.Equals(GenerateSlipStatus, "yes", StringComparison.OrdinalIgnoreCase);
    public bool IsTransferred => PsIsTransfer;
}

public sealed class MbdQuotationPagedDto
{
    public List<MbdQuotationHeaderDto> Rows { get; init; } = new();
    public long TotalRows { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
}

/// <summary>One row of sp_get_MBD_Quotation_ForCompare (detail grid of the old page).</summary>
public sealed class MbdQuotationDetailRowDto
{
    public long MbdQuotationId { get; init; }
    public DateTime MbdCdate { get; init; }
    public string MbdInsuredName { get; init; } = string.Empty;
    public string InsCompanyName { get; init; } = string.Empty;
    public decimal MbdPayablePremium { get; init; }
    public string? GenerateSlipStatus { get; init; }
}

public sealed class MbdQuotationSearchRequestDto
{
    public string SearchMode { get; init; } = string.Empty;
    public bool CombineFilters { get; init; }
    public int Month { get; init; }
    public int Year { get; init; }
    public string Name { get; init; } = string.Empty;
    /// <summary>dd/MM/yyyy</summary>
    public string GenerateDate { get; init; } = string.Empty;
    public int Page { get; init; } = 1;
}

public sealed class MbdQuotationSearchResultDto
{
    public bool Success { get; init; }
    public string Error { get; init; } = string.Empty;
    public MbdQuotationPagedDto? Paged { get; init; }

    public static MbdQuotationSearchResultDto Ok(MbdQuotationPagedDto paged) => new() { Success = true, Paged = paged };
    public static MbdQuotationSearchResultDto Fail(string error) => new() { Success = false, Error = error };
}
