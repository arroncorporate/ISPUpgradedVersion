using System.ComponentModel.DataAnnotations;

namespace ArronInsurance.Api.DTOs.Cyber;

public sealed record CyberAccessContext(
    long ActorId,
    int LoginType,
    int LocationId,
    int AssignedLocationId);

public sealed record CyberOptionDto(
    long OptionId,
    string Category,
    string Code,
    string Name,
    int DisplayOrder,
    bool HasResponse,
    string? DefaultResponse);

public sealed record CyberOptionSelection
{
    [Range(1, long.MaxValue)]
    public long OptionId { get; init; }

    public bool Selected { get; init; }

    [StringLength(4000)]
    public string? Response { get; init; }
}

public sealed record CyberQuotationSaveRequest
{
    [Required, StringLength(300)]
    public string InsuredName { get; init; } = "";

    [Required, StringLength(4000)]
    public string InsuredAddress { get; init; } = "";

    [Required, EmailAddress, StringLength(100)]
    public string EmailAddress { get; init; } = "";

    [Required, RegularExpression(@"^\d{10}$")]
    public string MobileNumber { get; init; } = "";

    [Range(1, long.MaxValue)]
    public long InsuranceCompanyId { get; init; }

    [StringLength(1000)]
    public string? BusinessActivity { get; init; }

    [StringLength(2000)]
    public string? Territory { get; init; }

    [StringLength(2000)]
    public string? Jurisdiction { get; init; }

    [StringLength(200)]
    public string? Turnover { get; init; }

    [StringLength(200)]
    public string? Trigger { get; init; }

    [StringLength(500)]
    public string? Defence { get; init; }

    public DateTime? RetroactiveDate { get; init; }

    [Required]
    public DateTime? InceptionDate { get; init; }

    [Required]
    public DateTime? ExpiryDate { get; init; }

    [RegularExpression(@"^\d{1,15}(?:\.\d{1,4})?$",
        ErrorMessage = "Upper Limit (Sum Insured) must be a non-negative number with up to 4 decimal places.")]
    public string? LimitOfLiability { get; init; }

    [StringLength(2000)]
    public string? Claims { get; init; }

    [StringLength(4000)]
    public string? Notes { get; init; }

    [Range(typeof(decimal), "0", "99999999999999999.99")]
    public decimal? NetPremium { get; init; }

    public bool GstIncluded { get; init; } = true;

    [Required]
    public IReadOnlyList<CyberOptionSelection> Options { get; init; } = [];

    public string? RowVersion { get; init; }
}

public sealed record CyberQuotationDetails(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string InsuredName,
    string InsuredAddress,
    string EmailAddress,
    string MobileNumber,
    long InsuranceCompanyId,
    string? BusinessActivity,
    string? Territory,
    string? Jurisdiction,
    string? Turnover,
    string? Trigger,
    string? Defence,
    DateTime? RetroactiveDate,
    DateTime InceptionDate,
    DateTime ExpiryDate,
    string? LimitOfLiability,
    string? Claims,
    string? Notes,
    string Status,
    DateTime CreatedOn,
    DateTime? GeneratedOn,
    string RowVersion,
    string? RevenueFileName,
    string? RevenueFileContentType,
    long? RevenueFileSize,
    decimal? NetPremium,
    bool GstIncluded,
    decimal GstRate,
    decimal? GstAmount,
    decimal? GrossPremiumPayable,
    IReadOnlyList<CyberOptionSelection> Options);

public sealed record CyberQuotationListItem(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string InsuredName,
    string? LimitOfLiability,
    string Status,
    DateTime? GeneratedOn,
    string? CreatedByName,
    decimal? GrossPremiumPayable);

public sealed record CyberQuotationListPage(
    int Page,
    int PageSize,
    long TotalCount,
    IReadOnlyList<CyberQuotationListItem> Quotations);

public sealed record CyberQuotationSaveResponse(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string Status,
    string RowVersion,
    decimal? NetPremium,
    bool GstIncluded,
    decimal GstRate,
    decimal? GstAmount,
    decimal? GrossPremiumPayable);

public sealed record CyberRevenueFileMetadata(
    long QuoteId,
    string OriginalFileName,
    string StorageKey,
    string ContentType,
    long FileSize);

public sealed record CyberRevenueFileResponse(
    string OriginalFileName,
    string ContentType,
    long FileSize);

public sealed record CyberFileDownload(Stream Content, string ContentType, string FileName);

public sealed record CyberGeneratedFile(byte[] Content, string ContentType, string FileName);

public sealed record CyberQuotationListQuery(
    int Page = 1,
    int PageSize = 20,
    string? Search = null,
    string? Status = null,
    DateTime? CreatedFrom = null,
    DateTime? CreatedTo = null,
    DateTime? GeneratedFrom = null,
    DateTime? GeneratedTo = null);
