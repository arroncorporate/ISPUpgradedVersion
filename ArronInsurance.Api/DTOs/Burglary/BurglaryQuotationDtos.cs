using System.ComponentModel.DataAnnotations;

namespace ArronInsurance.Api.DTOs.Burglary;

/// <summary>Payload for creating or updating a Burglary quotation.</summary>
public sealed record BurglaryQuotationSaveRequest
{
    [Range(1, int.MaxValue)]
    public required int ListedEntityId { get; init; }

    [Required, StringLength(200)]
    public required string EntityName { get; init; }

    [Required, MinLength(1), MaxLength(100)]
    public required IReadOnlyList<BurglarySelectedCompanyRequest> SelectedCompanies { get; init; }

    [Required, StringLength(500)]
    public required string InsuredName { get; init; }

    [Required, EmailAddress, StringLength(100)]
    public required string Email { get; init; }

    [Required, RegularExpression(@"^[0-9]{10}$")]
    public required string Mobile { get; init; }

    [StringLength(2000)]
    public string OtherDetail { get; init; } = "";

    [Range(1, long.MaxValue)]
    public required long InsuranceCompanyId { get; init; }

    [StringLength(200)]
    public string InsuranceCompanyName { get; init; } = "";

    [StringLength(200)]
    public string PolicyNumber { get; init; } = "";

    public required DateTimeOffset InceptionDate { get; init; }

    public required DateTimeOffset ExpiryDate { get; init; }

    [Range(0, 100)]
    public int? ShortPeriodInsurance { get; init; }

    [StringLength(500)]
    public string Occupancy { get; init; } = "";

    [Range(typeof(decimal), "0", "1000")]
    public required decimal PremiumRate { get; init; }

    public bool FloaterEnabled { get; init; }

    public bool NormalExcessEnabled { get; init; }

    [StringLength(2000)]
    public string NormalExcess { get; init; } = "";

    public bool TheftExcessEnabled { get; init; }

    [StringLength(2000)]
    public string TheftExcess { get; init; } = "";

    [Required, MinLength(1), MaxLength(25)]
    public required IReadOnlyList<BurglaryLocationRequest> Locations { get; init; }

    [MaxLength(100)]
    public IReadOnlyList<BurglaryClauseRequest> Clauses { get; init; } = [];

    [MaxLength(100)]
    public IReadOnlyList<BurglaryTextSectionRequest> Conditions { get; init; } = [];

    [MaxLength(100)]
    public IReadOnlyList<BurglaryTextSectionRequest> Hypothecations { get; init; } = [];

    [StringLength(4000)]
    public string Notes { get; init; } = "";
}

/// <summary>A company selected for the Burglary insured-name composition.</summary>
public sealed record BurglarySelectedCompanyRequest(
    [param: Range(1, long.MaxValue)] long Id,
    [param: StringLength(200)] string EntityName,
    [param: StringLength(100)] string CoCode,
    [param: Range(0, 100)] int SortOrder);

/// <summary>An insured premises and its component-level Sum Insured details.</summary>
public sealed record BurglaryLocationRequest
{
    [Range(1, 25)]
    public required int LocationNumber { get; init; }

    [Range(1, long.MaxValue)]
    public required long CompanyId { get; init; }

    [StringLength(200)]
    public string CompanyName { get; init; } = "";

    [Required, StringLength(200)]
    public required string PremisesName { get; init; }

    [Required, StringLength(2000)]
    public required string Address { get; init; }

    [Required, MinLength(1), MaxLength(4)]
    public required IReadOnlyList<BurglaryComponentRequest> Components { get; init; }
}

/// <summary>A selectable Sum Insured component attached to one insured premises.</summary>
public sealed record BurglaryComponentRequest
{
    [Required, StringLength(20)]
    public required string Key { get; init; }

    [Required, StringLength(100)]
    public required string Name { get; init; }

    [StringLength(2000)]
    public string Description { get; init; } = "";

    public bool Enabled { get; init; }

    [Range(typeof(decimal), "0", "999999999999.99")]
    public required decimal Amount { get; init; }
}

/// <summary>A selected Burglary clause and its optional user-entered value.</summary>
public sealed record BurglaryClauseRequest
{
    [Required, StringLength(80)]
    public required string Code { get; init; }

    [Required, StringLength(300)]
    public required string Name { get; init; }

    [StringLength(1000)]
    public string Value { get; init; } = "";

    [Range(0, 100)]
    public int SortOrder { get; init; }
}

/// <summary>A repeatable free-text row in a Burglary quotation section.</summary>
public sealed record BurglaryTextSectionRequest(
    [param: Required, StringLength(2000)] string Text,
    [param: Range(0, 100)] int SortOrder);

/// <summary>A selected company associated with a saved Burglary quotation.</summary>
public sealed record BurglarySelectedCompanyResponse(
    long Id,
    string EntityName,
    string CoCode);

/// <summary>A saved Burglary Sum Insured component for one location.</summary>
public sealed record BurglaryComponentResponse(
    string Key,
    string Name,
    string Description,
    bool Enabled,
    decimal Amount);

/// <summary>A saved insured premises and its Sum Insured components.</summary>
public sealed record BurglaryLocationResponse(
    int LocationNumber,
    long CompanyId,
    string CompanyName,
    string PremisesName,
    string Address,
    decimal SumInsured,
    IReadOnlyList<BurglaryComponentResponse> Components);

/// <summary>A selected clause in a saved Burglary quotation.</summary>
public sealed record BurglaryClauseResponse(
    string Code,
    string Name,
    string Value,
    int SortOrder);

/// <summary>A repeatable text row in a saved Burglary quotation.</summary>
public sealed record BurglaryTextSectionResponse(string Text, int SortOrder);

/// <summary>A Burglary quotation loaded for viewing or editing.</summary>
public sealed record BurglaryQuotationResponse(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    int ListedEntityId,
    string EntityName,
    IReadOnlyList<BurglarySelectedCompanyResponse> SelectedCompanies,
    string InsuredName,
    string Email,
    string Mobile,
    string OtherDetail,
    long InsuranceCompanyId,
    string InsuranceCompanyName,
    string PolicyNumber,
    DateTimeOffset InceptionDate,
    DateTimeOffset ExpiryDate,
    int? ShortPeriodInsurance,
    string Occupancy,
    decimal PremiumRate,
    bool FloaterEnabled,
    decimal SumInsured,
    decimal BasePremium,
    decimal FloaterPremium,
    decimal GrossPremium,
    decimal TaxAmount,
    decimal PremiumPayable,
    bool NormalExcessEnabled,
    string NormalExcess,
    bool TheftExcessEnabled,
    string TheftExcess,
    IReadOnlyList<BurglaryLocationResponse> Locations,
    IReadOnlyList<BurglaryClauseResponse> Clauses,
    IReadOnlyList<BurglaryTextSectionResponse> Conditions,
    IReadOnlyList<BurglaryTextSectionResponse> Hypothecations,
    string Notes,
    string? LocationFileName);

/// <summary>Identifiers and calculated premium totals returned after a save.</summary>
public sealed record BurglaryQuotationSaveResponse(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    decimal SumInsured,
    decimal BasePremium,
    decimal FloaterPremium,
    decimal GrossPremium,
    decimal TaxAmount,
    decimal PremiumPayable,
    string Message);

/// <summary>Query filters and pagination for the Burglary quotation list.</summary>
public sealed record BurglaryQuotationListQuery(
    int Page,
    string? SearchMode,
    int? Month,
    int? Year,
    string? InsuredName,
    DateOnly? GenerateDate);

/// <summary>A Burglary quotation row displayed in the quotation list.</summary>
public sealed record BurglaryQuotationListItem(
    long QuoteId,
    long QuotationId,
    int LocationId,
    string QuoteNumber,
    string InsuredName,
    DateTimeOffset? CreatedOn,
    string CreatedByName,
    decimal PremiumPayable,
    bool SlipGenerated);

/// <summary>A paginated collection of Burglary quotations.</summary>
public sealed record BurglaryQuotationListPage(
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<BurglaryQuotationListItem> Quotations);

/// <summary>Metadata for a saved Burglary location file.</summary>
public sealed record BurglaryLocationFileResponse(string FileName, long Length);

/// <summary>Confirms that a Burglary quotation slip was generated.</summary>
public sealed record BurglarySlipGeneratedResponse(string Message);

/// <summary>Generated Burglary slip file content and download metadata.</summary>
public sealed record BurglaryGeneratedDocument(byte[] Content, string ContentType, string FileName);
