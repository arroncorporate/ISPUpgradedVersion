using System.ComponentModel.DataAnnotations;

namespace ArronInsurance.Api.DTOs.CGL;

/// <summary>A clause or special requirement available to a CGL quotation.</summary>
public sealed record CglClauseDto(long Id, string ItemText);

/// <summary>A CGL quotation row displayed in the quotation list.</summary>
public sealed record CglQuoteListItemDto(
    int QuoteId,
    string QuoteNumber,
    string InsuredName,
    DateTimeOffset CreatedOn,
    string CreatedByName,
    int? QuotationId,
    decimal? GrossPremiumPayable,
    DateTimeOffset? SlipGeneratedOn);

/// <summary>Confirms that a CGL quotation was soft-deleted.</summary>
public sealed record CglQuoteDeleteResponse(string Message);

/// <summary>Saved quote details used to reopen the premium calculation page.</summary>
public sealed record CglQuoteResponse(
    int QuoteId,
    string QuoteNumber,
    int? QuotationId,
    long? GroupId,
    string InsuredName,
    string Address,
    string EmailAddress,
    string MobileNo,
    long? InsuranceCompanyId,
    string Occupancy,
    DateOnly? InceptionDate,
    DateOnly? ExpiryDate,
    decimal SumInsured,
    decimal NetPremium,
    bool IsGSTApplicable,
    decimal? GSTPercent,
    decimal GSTAmount,
    decimal GrossPremiumPayable,
    string Notes,
    IReadOnlyList<long> ClauseIds,
    IReadOnlyList<long> SpecialRequirementIds,
    IReadOnlyList<long> SelectedEntityIds,
    IReadOnlyList<CglLocationDto> Locations);

/// <summary>A saved CGL location row.</summary>
public sealed record CglLocationDto(
    long Id,
    int LocationNo,
    long EntityMigrationMasterId,
    string EntityName,
    string TypeOfPlant,
    string OpsProject,
    string Location,
    string Site,
    decimal? MwAc,
    decimal? LimitInCr,
    decimal? AnnualTurnoverInCr);

/// <summary>Quote information and locations to create or update a CGL quotation.</summary>
public sealed record CglQuoteSaveRequest
{
    public int? QuoteId { get; init; }
    public int? QuotationId { get; init; }

    [Range(1, long.MaxValue)]
    public long GroupId { get; init; }

    [Required, StringLength(300)]
    public string InsuredName { get; init; } = "";

    [Required]
    public string Address { get; init; } = "";

    [Required, EmailAddress, StringLength(200)]
    public string EmailAddress { get; init; } = "";

    [Required, RegularExpression(@"^\d{10}$")]
    public string MobileNo { get; init; } = "";

    [Range(1, long.MaxValue)]
    public long InsuranceCompanyId { get; init; }

    [Required, StringLength(500)]
    public string Occupancy { get; init; } = "";

    public DateOnly? InceptionDate { get; init; }
    public DateOnly? ExpiryDate { get; init; }
    public decimal SumInsured { get; init; }
    public decimal NetPremium { get; init; }
    public bool IsGSTApplicable { get; init; }
    public decimal? GSTPercent { get; init; }
    public decimal GSTAmount { get; init; }
    public decimal GrossPremiumPayable { get; init; }
    public string Notes { get; init; } = "";

    [Required]
    public List<long> ClauseIds { get; init; } = [];

    [Required]
    public List<long> SpecialRequirementIds { get; init; } = [];

    [Required]
    public List<long> SelectedEntityIds { get; init; } = [];

    [Required, MaxLength(25)]
    public List<CglLocationSaveRequest> Locations { get; init; } = [];
}

/// <summary>Location details submitted with a CGL quotation.</summary>
public sealed record CglLocationSaveRequest
{
    public long? Id { get; init; }

    [Range(1, 25)]
    public int LocationNo { get; init; }

    [Range(1, long.MaxValue)]
    public long EntityMigrationMasterId { get; init; }

    [StringLength(100)]
    public string TypeOfPlant { get; init; } = "";

    [StringLength(100)]
    public string OpsProject { get; init; } = "";

    [StringLength(200)]
    public string Location { get; init; } = "";

    [StringLength(200)]
    public string Site { get; init; } = "";

    public decimal? MwAc { get; init; }
    public decimal? LimitInCr { get; init; }
    public decimal? AnnualTurnoverInCr { get; init; }
}

/// <summary>Identifiers and quote number returned after saving a CGL quotation.</summary>
public sealed record CglQuoteSaveResponse(int QuoteId, int QuotationId, string QuoteNumber, string Message);

/// <summary>Saved quotation data formatted for the CGL slip.</summary>
public sealed record CglSlipResponse(
    CglQuoteResponse Quote,
    IReadOnlyList<string> Clauses,
    IReadOnlyList<string> SpecialRequirements);

/// <summary>An active email recipient returned by group or address search.</summary>
public sealed record CglEmailRecipientDto(string EmailAddress, string GroupName, string DisplayName);

/// <summary>Request to email the Excel copy of a CGL slip.</summary>
public sealed record CglSlipEmailRequest
{
    [Required, StringLength(4000)]
    public required string To { get; init; }

    [StringLength(1000)]
    public string Cc { get; init; } = "";

    [StringLength(200)]
    public string Subject { get; init; } = "Commercial General Liability (CGL) - Quotation";

    [StringLength(10000)]
    public string Message { get; init; } =
        "Dear Sir/Madam,\n\nWe request you to kindly provide your quotation for the captioned insurance based on the enclosed information and documents.\n\nKindly review the attached information and share your most competitive terms and conditions, including:\n\n- Scope of coverage\n- Premium\n\nShould you require any additional information or clarification, please let us know.\n\nWe appreciate receiving your quotation at your earliest.";
}

/// <summary>Confirms successful delivery of a CGL slip email.</summary>
public sealed record CglSlipEmailResponse(string Message);

/// <summary>Confirms that the slip was marked as generated.</summary>
public sealed record CglSlipGeneratedResponse(string Message);
