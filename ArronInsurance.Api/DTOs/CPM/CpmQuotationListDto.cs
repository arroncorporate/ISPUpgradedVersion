// DTOs/CPM/CpmQuotationListDto.cs
namespace IAR.MVC10.DTOs.CPM;

/// <summary>
/// One row returned by sp_getAll_CPM_QuotationHeader / sp_get_Filtered_CPM.
/// Fields mirror the SP SELECT list exactly, including TotalRow for pagination.
/// </summary>
public sealed class CpmQuotationHeaderDto
{
    public long CpmQuoteId { get; init; }
    public string QuoteNumber { get; init; } = string.Empty;   // Quote No. column (CPM_QuotationHeader_Master.QuoteNumber)
    public DateTime CpmCdate { get; init; }
    public string CpmInsuredName { get; init; } = string.Empty;
    public int? ProductId { get; init; }
    public string LoginFirstName { get; init; } = string.Empty;
    public long PkLoginId { get; init; }

    // Payable premium from CPM_Quotation_master
    public decimal CpmPayablePremium { get; init; }

    // "yes" / null from CPM_Quotation_master
    public string? GenerateSlipStatus { get; init; }

    // From PlacementSlip_master (OUTER APPLY TOP 1)
    public DateTime? PsDate { get; init; }
    public bool PsIsTransfer { get; init; }
    public bool PsIsPrint { get; init; }

    // Pagination – returned by both SPs via DENSE_RANK window functions
    public long TotalRow { get; init; }

    // Convenience derived fields
    public bool IsGenerated =>
        string.Equals(GenerateSlipStatus, "yes", StringComparison.OrdinalIgnoreCase);
    public bool IsTransferred => PsIsTransfer;
}

/// <summary>
/// Paginated wrapper returned by ApiList / ApiSearch.
/// Carries both the current page rows and the grand total so the JS can
/// build the pagination bar without an extra round-trip.
/// </summary>
public sealed class CpmQuotationPagedDto
{
    public List<CpmQuotationHeaderDto> Rows { get; init; } = new();
    public long TotalRows { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
}

/// <summary>
/// One row in the sub-detail drill-down grid (sp_get_CPM_Quotation_master_byQuoteId).
/// </summary>
public sealed class CpmQuotationDetailDto
{
    public long CpmQuotationId { get; init; }
    public DateTime CpmCdate { get; init; }
    public string CpmInsuredName { get; init; } = string.Empty;
    public string InsCompanyName { get; init; } = string.Empty;
    public decimal CpmPayablePremium { get; init; }
    public string? GenerateSlipStatus { get; init; }
    public bool PsIsTransfer { get; init; }
    public bool PsIsPrint { get; init; }
}

/// <summary>Search / list request body (POST /CpmQuotation/ApiSearch, GET /CpmQuotation/ApiList).</summary>
public sealed class CpmQuotationSearchRequestDto
{
    /// <summary>"Month" | "Name" | "Date" | "" (plain load / reset)</summary>
    public string SearchMode { get; init; } = string.Empty;
    public bool CombineFilters { get; init; }

    public int Month { get; init; }
    public int Year { get; init; }
    public string Name { get; init; } = string.Empty;

    /// <summary>dd/MM/yyyy</summary>
    public string GenerateDate { get; init; } = string.Empty;

    /// <summary>Requested page number (1-based).</summary>
    public int Page { get; init; } = 1;
}

/// <summary>Response wrapper returned by the service's Search method.</summary>
public sealed class CpmQuotationSearchResultDto
{
    public bool Success { get; init; }
    public string Error { get; init; } = string.Empty;
    public CpmQuotationPagedDto? Paged { get; init; }

    public static CpmQuotationSearchResultDto Ok(CpmQuotationPagedDto paged) =>
        new() { Success = true, Paged = paged };

    public static CpmQuotationSearchResultDto Fail(string error) =>
        new() { Success = false, Error = error };
}

/// <summary>Response for /CpmQuotation/Latest/{quoteId}</summary>
public sealed class CpmLatestQuotationDto
{
    public long QuotationId { get; init; }
}