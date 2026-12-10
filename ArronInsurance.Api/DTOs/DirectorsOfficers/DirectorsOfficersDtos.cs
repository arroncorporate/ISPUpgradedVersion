using System.ComponentModel.DataAnnotations;

namespace ArronInsurance.Api.DTOs.DirectorsOfficers;

public sealed record DirectorsOfficersAccessContext(
    long ActorId,
    int LoginType,
    int LocationId,
    int AssignedLocationId);

public sealed record DirectorsOfficersOptionDto(
    long OptionId,
    string Category,
    string OptionName,
    int DisplayOrder);

public sealed record DirectorsOfficersOptionSelection
{
    [Range(1, long.MaxValue)]
    public long OptionId { get; init; }

    public bool Selected { get; init; }

    [StringLength(500)]
    public string Value { get; init; } = "";
}

public sealed record DirectorsOfficersQuoteSaveRequest
{
    [Required, StringLength(300)]
    public string InsuredName { get; init; } = "";

    [Required, StringLength(4000)]
    public string Address { get; init; } = "";

    [EmailAddress, StringLength(100)]
    public string? EmailAddress { get; init; }

    [RegularExpression(@"^\d{10}$")]
    public string? MobileNumber { get; init; }

    [Range(1, long.MaxValue)]
    public long InsuranceCompanyId { get; init; }

    [Required, StringLength(200)]
    public string PolicyType { get; init; } = "";

    [StringLength(200)]
    public string? PendingPriorDate { get; init; }

    [Required]
    public DateTime? InceptionDate { get; init; }

    [Required]
    public DateTime? ExpiryDate { get; init; }

    [StringLength(1000)]
    public string? AdditionalInsured { get; init; }

    [StringLength(1000)]
    public string? Occupation { get; init; }

    [StringLength(2000)]
    public string? Territory { get; init; }

    [StringLength(2000)]
    public string? Jurisdiction { get; init; }

    [StringLength(12000)]
    public string? Deductibles { get; init; }

    [StringLength(500)]
    public string? QuoteCapacity { get; init; }

    [StringLength(50)]
    public string? PlacementType { get; init; }

    [StringLength(500)]
    public string? TreatyLeadReinsurer { get; init; }

    [StringLength(500)]
    public string? FacultativeLeadReinsurer { get; init; }

    [StringLength(1000)]
    public string? RiSlip { get; init; }

    [StringLength(4000)]
    public string? IntermediaryDetails { get; init; }

    [Range(typeof(decimal), "0.01", "999999999999999")]
    public decimal PrimaryLimit { get; init; }

    [StringLength(500)]
    public string? ExcessLimit { get; init; }

    [StringLength(500)]
    public string? SideALimit { get; init; }

    [StringLength(500)]
    public string? SideBLimit { get; init; }

    [StringLength(500)]
    public string? SideCLimit { get; init; }

    [StringLength(500)]
    public string? SideDLimit { get; init; }

    [Range(typeof(decimal), "0", "999999999999999")]
    public decimal NetPremium { get; init; }

    public bool GstIncluded { get; init; }

    [Range(typeof(decimal), "0", "999999999999999")]
    public decimal GstAmount { get; init; }

    [Range(typeof(decimal), "0", "999999999999999")]
    public decimal GrossPremiumPayable { get; init; }

    [StringLength(4000)]
    public string? Notes { get; init; }

    [Required]
    public IReadOnlyList<DirectorsOfficersOptionSelection> Options { get; init; } = [];

    public string? RowVersion { get; init; }
}

public sealed record DirectorsOfficersQuoteDetails(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string InsuredName,
    string Address,
    string? EmailAddress,
    string? MobileNumber,
    long InsuranceCompanyId,
    string PolicyType,
    string? PendingPriorDate,
    DateTime InceptionDate,
    DateTime ExpiryDate,
    string? AdditionalInsured,
    string? Occupation,
    string? Territory,
    string? Jurisdiction,
    string? Deductibles,
    string? QuoteCapacity,
    string? PlacementType,
    string? TreatyLeadReinsurer,
    string? FacultativeLeadReinsurer,
    string? RiSlip,
    string? IntermediaryDetails,
    decimal PrimaryLimit,
    string? ExcessLimit,
    string? SideALimit,
    string? SideBLimit,
    string? SideCLimit,
    string? SideDLimit,
    decimal NetPremium,
    bool GstIncluded,
    decimal GstAmount,
    decimal GrossPremiumPayable,
    string? Notes,
    string Status,
    DateTime CreatedOn,
    DateTime? GeneratedOn,
    string RowVersion,
    IReadOnlyList<DirectorsOfficersOptionSelection> Options);

public sealed record DirectorsOfficersQuoteListItem(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string InsuredName,
    long InsuranceCompanyId,
    DateTime InceptionDate,
    DateTime ExpiryDate,
    decimal PrimaryLimit,
    decimal GrossPremiumPayable,
    string Status,
    DateTime CreatedOn,
    DateTime? GeneratedOn,
    string CreatedByName);

public sealed record DirectorsOfficersQuoteListPage(
    int Page,
    int PageSize,
    long TotalCount,
    IReadOnlyList<DirectorsOfficersQuoteListItem> Quotations);

public sealed record DirectorsOfficersSaveResponse(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string Status,
    string RowVersion);
