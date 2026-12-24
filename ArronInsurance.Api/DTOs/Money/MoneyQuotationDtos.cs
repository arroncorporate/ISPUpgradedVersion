using System.ComponentModel.DataAnnotations;

namespace ArronInsurance.Api.DTOs.Money;

/// <summary>Authenticated user and selected location context for Money quotations.</summary>
public sealed record MoneyAccessContext(long ActorId, int LoginType, int LocationId, int AssignedLocationId);

/// <summary>Validated input for saving or updating a Money Insurance quotation.</summary>
public sealed record MoneyQuotationSaveRequest
{
    [Required, StringLength(300)]
    public string InsuredName { get; init; } = "";

    [StringLength(500)]
    public string? CoInsured { get; init; }

    [Required, StringLength(4000)]
    public string InsuredAddress { get; init; } = "";

    [Range(1, long.MaxValue)]
    public long InsuranceCompanyId { get; init; }

    [Required]
    public DateOnly? InceptionDate { get; init; }

    [Required]
    public DateOnly? ExpiryDate { get; init; }

    [Required, StringLength(1000)]
    public string NatureOfWork { get; init; } = "";

    [Required, StringLength(2000)]
    public string TollsCovered { get; init; } = "";

    [Required, StringLength(4000)]
    public string RiskLocation { get; init; } = "";

    [StringLength(2000)]
    public string? AddOnCovers { get; init; }

    [StringLength(1000)]
    public string? Excess { get; init; }

    [StringLength(4000)]
    public string? SingleDayAddress { get; init; }

    [Range(typeof(decimal), "0", "99999999999999999.99")]
    public decimal SingleDayLimit { get; init; }

    [StringLength(4000)]
    public string? TransitAddress { get; init; }

    [Range(typeof(decimal), "0", "99999999999999999.99")]
    public decimal AnnualTransitLimit { get; init; }

    [StringLength(4000)]
    public string? SafeAddress { get; init; }

    [Range(typeof(decimal), "0", "99999999999999999.99")]
    public decimal SafeLimit { get; init; }

    [StringLength(4000)]
    public string? TillAddress { get; init; }

    [Range(typeof(decimal), "0", "99999999999999999.99")]
    public decimal TillLimit { get; init; }

    [Range(typeof(decimal), "0", "9999.9999")]
    public decimal TransitRatePerThousand { get; init; }

    [Range(typeof(decimal), "0", "9999.9999")]
    public decimal SrccRatePerThousand { get; init; }

    [Range(typeof(decimal), "0", "9999.9999")]
    public decimal TerrorismRatePerThousand { get; init; }

    [Range(typeof(decimal), "0", "100")]
    public decimal SafeRatePercent { get; init; }

    [Range(typeof(decimal), "0", "100")]
    public decimal TillRatePercent { get; init; }

    [StringLength(4000)]
    public string? Notes { get; init; }

    public string? RowVersion { get; init; }
}

/// <summary>Persisted Money quotation with server-calculated premium values.</summary>
public sealed record MoneyQuotationDetails(
    long QuoteId,
    long QuotationId,
    int LocationId,
    string QuoteNumber,
    string InsuredName,
    string? CoInsured,
    string InsuredAddress,
    long InsuranceCompanyId,
    DateOnly InceptionDate,
    DateOnly ExpiryDate,
    string NatureOfWork,
    string? TollsCovered,
    string? RiskLocation,
    string? AddOnCovers,
    string? Excess,
    string? SingleDayAddress,
    decimal SingleDayLimit,
    string? TransitAddress,
    decimal AnnualTransitLimit,
    string? SafeAddress,
    decimal SafeLimit,
    string? TillAddress,
    decimal TillLimit,
    decimal TransitRatePerThousand,
    decimal SrccRatePerThousand,
    decimal TerrorismRatePerThousand,
    decimal SafeRatePercent,
    decimal TillRatePercent,
    decimal TransitPremium,
    decimal SrccPremium,
    decimal TerrorismPremium,
    decimal SafePremium,
    decimal TillPremium,
    decimal TotalPremium,
    decimal GstRate,
    decimal GstAmount,
    decimal NetPremium,
    string? Notes,
    string Status,
    DateTimeOffset CreatedOn,
    DateTimeOffset? GeneratedOn,
    string RowVersion);

/// <summary>Compact Money quotation row used by the quotation register.</summary>
public sealed record MoneyQuotationListItem(
    long QuoteId,
    long QuotationId,
    int LocationId,
    string QuoteNumber,
    string InsuredName,
    long InsuranceCompanyId,
    DateOnly InceptionDate,
    DateOnly ExpiryDate,
    decimal TotalPremium,
    decimal NetPremium,
    string Status,
    DateTimeOffset CreatedOn,
    DateTimeOffset? GeneratedOn,
    decimal TotalSumInsured,
    string CreatedByName);

/// <summary>Paginated set of Money quotations visible to the authenticated user.</summary>
public sealed record MoneyQuotationListPage(
    int Page,
    int PageSize,
    long TotalCount,
    IReadOnlyList<MoneyQuotationListItem> Quotations);

/// <summary>Identifiers and concurrency token returned after saving a Money quotation.</summary>
public sealed record MoneyQuotationSaveResponse(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string Status,
    string RowVersion);

/// <summary>Generated document bytes, media type, and download filename.</summary>
public sealed record MoneyGeneratedFile(byte[] Content, string ContentType, string FileName);
