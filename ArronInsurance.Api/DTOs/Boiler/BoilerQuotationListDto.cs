// DTOs/Boiler/BoilerQuotationListDto.cs
// Boiler quotation list (replaces Boiler/View_Boiler_Risk_Calc.aspx) — same shape as CpmQuotationListDto.
namespace ArronInsurance.Api.DTOs.Boiler;

/// <summary>One row of SP_Get_Boiler_Risk_Desc_Header_Master / sp_get_Filtered_Boiler.</summary>
public sealed class BoilerQuotationHeaderDto
{
    public long BoilerQuoteId { get; init; }
    /// <summary>Boiler_Risk_Desc_Header_Master.QuoteNumber (looked up separately — the old SPs don't return it).</summary>
    public string QuoteNumber { get; set; } = string.Empty;
    public DateTime BoilerCdate { get; init; }
    public string BoilerInsuredName { get; init; } = string.Empty;
    public int? ProductId { get; init; }
    public string LoginFirstName { get; init; } = string.Empty;
    public long PkLoginId { get; init; }
    public decimal BoilerPayablePremium { get; init; }

    /// <summary>"Yes" / null from Boiler_Risk_Desc_Calc_Master.</summary>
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

public sealed class BoilerQuotationPagedDto
{
    public List<BoilerQuotationHeaderDto> Rows { get; init; } = new();
    public long TotalRows { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
}

/// <summary>One row of SP_Get_Boiler_Risk_Desc_Detail_ByQouteID (detail grid of the old page).</summary>
public sealed class BoilerQuotationDetailRowDto
{
    public long BoilerQuotationId { get; init; }
    public DateTime BoilerCdate { get; init; }
    public string BoilerInsuredName { get; init; } = string.Empty;
    public string InsCompanyName { get; init; } = string.Empty;
    /// <summary>Boiler_Discount (%), shown in the old detail grid.</summary>
    public decimal BoilerDiscount { get; init; }
    public decimal BoilerPayablePremium { get; init; }
    public string? GenerateSlipStatus { get; init; }
}

public sealed class BoilerQuotationSearchRequestDto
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

public sealed class BoilerQuotationSearchResultDto
{
    public bool Success { get; init; }
    public string Error { get; init; } = string.Empty;
    public BoilerQuotationPagedDto? Paged { get; init; }

    public static BoilerQuotationSearchResultDto Ok(BoilerQuotationPagedDto paged) => new() { Success = true, Paged = paged };
    public static BoilerQuotationSearchResultDto Fail(string error) => new() { Success = false, Error = error };
}
