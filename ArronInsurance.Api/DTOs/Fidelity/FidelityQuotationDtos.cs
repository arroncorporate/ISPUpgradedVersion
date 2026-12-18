using System.ComponentModel.DataAnnotations;

namespace ArronInsurance.Api.DTOs.Fidelity;

/// <summary>Authenticated user and location context for Fidelity quotation access.</summary>
public sealed record FidelityAccessContext(long ActorId, int LoginType, int LocationId, int AssignedLocationId);

/// <summary>Validated input for creating or updating a Fidelity Guarantee quotation.</summary>
public sealed record FidelityQuotationSaveRequest
{
    [Required, StringLength(300)]
    public string InsuredName { get; init; } = "";

    [Required, StringLength(4000)]
    public string InsuredAddress { get; init; } = "";

    [Required, StringLength(4000)]
    public string CoveredLocation { get; init; } = "";

    [EmailAddress, StringLength(100)]
    public string? EmailAddress { get; init; }

    [RegularExpression(@"^\d{10}$")]
    public string? MobileNumber { get; init; }

    [Range(1, long.MaxValue)]
    public long InsuranceCompanyId { get; init; }

    [StringLength(100)]
    public string? PreviousPolicyNumber { get; init; }

    [Required]
    public DateOnly? InceptionDate { get; init; }

    [Required]
    public DateOnly? ExpiryDate { get; init; }

    [Required, StringLength(200)]
    public string PolicyType { get; init; } = "";

    [Required, StringLength(500)]
    public string EmployeeCategory { get; init; } = "";

    [Range(1, int.MaxValue)]
    public int EmployeeCount { get; init; }

    [Range(typeof(decimal), "0.01", "999999999999999")]
    public decimal PerPersonSumInsured { get; init; }

    [StringLength(500)]
    public string? Excess { get; init; }

    [Range(typeof(decimal), "0", "9999.9999")]
    public decimal BasicPremiumRate { get; init; }

    [Range(typeof(decimal), "0", "100")]
    public decimal DiscountRate { get; init; }

    [StringLength(4000)]
    public string? Notes { get; init; }

    public string? RowVersion { get; init; }
}

/// <summary>Persisted Fidelity quotation including server-calculated premium values.</summary>
public sealed record FidelityQuotationDetails(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string InsuredName,
    string InsuredAddress,
    string CoveredLocation,
    string? EmailAddress,
    string? MobileNumber,
    long InsuranceCompanyId,
    string? PreviousPolicyNumber,
    DateOnly InceptionDate,
    DateOnly ExpiryDate,
    string PolicyType,
    string EmployeeCategory,
    int EmployeeCount,
    decimal PerPersonSumInsured,
    string? Excess,
    decimal BasicPremiumRate,
    decimal DiscountRate,
    decimal TotalSumInsured,
    decimal BasicPremium,
    decimal DiscountAmount,
    decimal GrossPremium,
    decimal GstRate,
    decimal GstAmount,
    decimal NetPayablePremium,
    string? Notes,
    string Status,
    DateTimeOffset CreatedOn,
    DateTimeOffset? GeneratedOn,
    string RowVersion);

/// <summary>Compact Fidelity quotation row used by the register page.</summary>
public sealed record FidelityQuotationListItem(
    long QuoteId,
    long QuotationId,
    int LocationId,
    string QuoteNumber,
    string InsuredName,
    long InsuranceCompanyId,
    DateOnly InceptionDate,
    DateOnly ExpiryDate,
    decimal TotalSumInsured,
    decimal NetPayablePremium,
    string Status,
    DateTimeOffset CreatedOn,
    DateTimeOffset? GeneratedOn);

/// <summary>Paginated set of Fidelity quotations owned by the authenticated user.</summary>
public sealed record FidelityQuotationListPage(
    int Page,
    int PageSize,
    long TotalCount,
    IReadOnlyList<FidelityQuotationListItem> Quotations);

/// <summary>Identifiers and concurrency token returned after saving a Fidelity quotation.</summary>
public sealed record FidelityQuotationSaveResponse(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string Status,
    string RowVersion);
