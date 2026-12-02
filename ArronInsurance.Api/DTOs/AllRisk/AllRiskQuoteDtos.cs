using System.ComponentModel.DataAnnotations;

namespace ArronInsurance.Api.DTOs.AllRisk;

/// <summary>Request data for creating or updating an AllRisk quotation.</summary>
public sealed record AllRiskQuoteSaveRequest
{
    public long? QuoteId { get; init; }
    public long? QuotationId { get; init; }

    [Range(1, int.MaxValue)]
    public required int ProductId { get; init; }

    [Range(1, long.MaxValue)]
    public required long GroupId { get; init; }

    [Required, MinLength(1)]
    public required IReadOnlyList<long> SelectedEntityIds { get; init; }

    [Required, MaxLength(200)]
    public required string InsuredName { get; init; }

    [MaxLength(50)]
    public required string Mobile { get; init; }

    [Required, EmailAddress, MaxLength(100)]
    public required string Email { get; init; }

    [MaxLength(100)]
    public string? TypeOfPolicy { get; init; }

    public long? DepartmentId { get; init; }
    public long? AssociatedProductId { get; init; }

    [Range(1, long.MaxValue)]
    public required long InsuranceCompanyId { get; init; }

    public required DateOnly InceptionDate { get; init; }
    public required DateOnly ExpiryDate { get; init; }

    [MaxLength(4000)]
    public string? Occupancy { get; init; }

    [Required, MaxLength(4000)]
    public required string SubjectMatterInsured { get; init; }

    [Required, MaxLength(4000)]
    public required string Coverage { get; init; }

    [Range(typeof(decimal), "0", "999999999999")]
    public decimal SumInsured { get; init; }

    [Range(typeof(decimal), "0", "999999999999")]
    public decimal NetPremium { get; init; }

    public decimal StfiPremium { get; init; }
    public decimal EqPremium { get; init; }
    public decimal TerrorismPremium { get; init; }
    public decimal ErfPremium { get; init; }
    public bool IsGstApplicable { get; init; }

    [MaxLength(4000)]
    public string? Notes { get; init; }

    public IReadOnlyList<AllRiskQuoteLocationRequest> Locations { get; init; } = [];
}

/// <summary>Location and entity-specific data attached to an AllRisk quotation.</summary>
public sealed record AllRiskQuoteLocationRequest
{
    [Range(1, 25)]
    public required int LocationNo { get; init; }

    [Range(1, long.MaxValue)]
    public required long EntityMigrationMasterId { get; init; }

    [MaxLength(200)]
    public string? TypeOfPlant { get; init; }

    public decimal? PaidUpCapital { get; init; }
    public decimal? Turnover { get; init; }
    public decimal? LimitOfLiability { get; init; }
    public decimal? AnnualTurnover { get; init; }
    [Range(typeof(decimal), "0", "999999999999.999999")]
    public decimal? NetPremium { get; init; }

    [Range(typeof(decimal), "0", "999999999999.999999")]
    public decimal? StfiPremium { get; init; }

    [Range(typeof(decimal), "0", "999999999999.999999")]
    public decimal? EqPremium { get; init; }

    [MaxLength(4000)]
    public string? Address { get; init; }

    [MaxLength(4000)]
    public string? Configuration { get; init; }
}

/// <summary>Result of saving an AllRisk quotation.</summary>
public sealed record AllRiskQuoteSaveResponse(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string Message);

/// <summary>A quotation shown in the AllRisk quotation list.</summary>
public sealed record AllRiskQuoteListItem(
    long QuoteId,
    string QuoteNumber,
    int ProductId,
    string InsuredName,
    decimal PremiumPayable,
    DateTimeOffset CreatedOn,
    DateTimeOffset? SlipGeneratedOn,
    string CreatedByName,
    bool SlipGenerated,
    bool IsTransferred,
    long QuotationId);

/// <summary>Saved location data for an AllRisk quotation.</summary>
public sealed record AllRiskQuoteLocation(
    int LocationNo,
    long EntityMigrationMasterId,
    string EntityName,
    string CoCode,
    string? TypeOfPlant,
    decimal? PaidUpCapital,
    decimal? Turnover,
    decimal? LimitOfLiability,
    decimal? AnnualTurnover,
    decimal? NetPremium,
    decimal? StfiPremium,
    decimal? EqPremium,
    string? Address,
    string? Configuration);

/// <summary>Complete quotation data used to view or edit an AllRisk quotation.</summary>
public sealed record AllRiskQuoteResponse(
    long QuoteId,
    string QuoteNumber,
    long? QuotationId,
    int ProductId,
    long? GroupId,
    string InsuredName,
    string? Mobile,
    string? Email,
    string TypeOfPolicy,
    long? DepartmentId,
    long? AssociatedProductId,
    long InsuranceCompanyId,
    string InsuranceCompanyName,
    DateOnly InceptionDate,
    DateOnly ExpiryDate,
    string Occupancy,
    string SubjectMatterInsured,
    string Coverage,
    string Location,
    decimal SumInsured,
    decimal NetPremium,
    decimal StfiPremium,
    decimal EqPremium,
    decimal TerrorismPremium,
    decimal ErfPremium,
    decimal TotalPremium,
    decimal TaxAmount,
    decimal? TaxPercent,
    decimal PremiumPayable,
    string? Notes,
    IReadOnlyList<long> SelectedEntityIds,
    IReadOnlyList<AllRiskQuoteLocation> Locations);

/// <summary>Confirmation that an AllRisk slip was marked as generated.</summary>
public sealed record AllRiskSlipGeneratedResponse(string Message);

/// <summary>Generated AllRisk slip file content and download metadata.</summary>
public sealed record AllRiskGeneratedDocument(byte[] Content, string ContentType, string FileName);

/// <summary>AllRisk slip data passed to document generation.</summary>
public sealed record AllRiskSlipResponse(AllRiskQuoteResponse Quote);
