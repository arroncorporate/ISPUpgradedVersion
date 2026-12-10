using System.ComponentModel.DataAnnotations;

namespace ArronInsurance.Api.DTOs;

/// <summary>A policy type returned by the Marine policy-type search.</summary>
public sealed record MarinePolicyTypeDto(
    long Id,
    string Description,
    string ModeOfTransit,
    string BasisOfValuation,
    int? ClausesStatus);

/// <summary>The tax percentage effective on a requested policy date.</summary>
public sealed record MarineTaxRateDto(DateOnly EffectiveDate, decimal Rate);

/// <summary>A clause or special-requirement option available to the Marine form.</summary>
public sealed record MarineLookupItemDto(long Id, string ItemText, int? AddonId);

/// <summary>An insurer option used by the Marine quotation form.</summary>
public sealed record MarineInsuranceCompanyDto(long Id, string Name);

/// <summary>A Marine quotation row displayed on the quotation list.</summary>
public sealed record MarineQuoteListItemDto(
    long QuoteId,
    string QuoteNumber,
    string InsuredName,
    DateTimeOffset CreatedOn,
    int? ProductId,
    DateTimeOffset? PlacementDate,
    decimal PremiumPayable,
    string CreatedByName,
    bool SlipGenerated,
    bool IsTransferred);

public sealed record MarineQuoteListQuery(
    int Page,
    int? ProductId,
    string? SearchMode,
    int? Month,
    int? Year,
    string? InsuredName,
    DateOnly? GenerateDate);

public sealed record MarineQuoteListPageDto(
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<MarineQuoteListItemDto> Quotations);

/// <summary>Marine quotation save or update payload for the legacy Marine fields.</summary>
public sealed record MarineQuoteSaveRequest
{
    public long? QuoteId { get; init; }
    public long? QuotationId { get; init; }
    public required int ProductId { get; init; }
    public long ListedEntityId { get; init; }
    public string CompanyCode { get; init; } = "";
    public required string Entity { get; init; }
    public required string InsuredName { get; init; }
    public required string Address { get; init; }
    public string Email { get; init; } = "";
    public string Mobile { get; init; } = "";
    public string ClientType { get; init; } = "Corporate";
    public DateOnly? PolicyStartDate { get; init; }
    public DateOnly? PolicyEndDate { get; init; }
    public string PreviousPolicyNumber { get; init; } = "";
    public required string PolicyType { get; init; }
    public string Conveyance { get; init; } = "";
    public string OtherConveyance { get; init; } = "";
    public string PackingDetails { get; init; } = "";
    public string OtherPackingDetails { get; init; } = "";
    public string IntermediateStorage { get; init; } = "";
    public string ModeOfTransit { get; init; } = "";
    public string OtherModeOfTransit { get; init; } = "";
    public string JourneyFrom { get; init; } = "";
    public string JourneyTo { get; init; } = "";
    public string CommodityDescription { get; init; } = "";
    public string BasisOfValuation { get; init; } = "";
    public string OtherBasisOfValuation { get; init; } = "";
    public string SumInsuredInrBasis { get; init; } = "";
    public string SumInsuredUsdBasis { get; init; } = "";
    public decimal SumInsuredUsd { get; init; }
    public string LimitPerLocation { get; init; } = "";
    public decimal PerBottomLimit { get; init; }
    public long InsuranceCompanyId { get; init; }
    public string Description { get; init; } = "";
    public decimal SumInsured { get; init; }
    public decimal Rate { get; init; }
    public decimal Premium { get; init; }
    public bool StampDuty { get; init; }
    public decimal TotalPremium { get; init; }
    public decimal GrossPremium { get; init; }
    public decimal TaxAmount { get; init; }
    public decimal TaxRate { get; init; }
    public decimal PremiumPayable { get; init; }
    public decimal ExcessRate { get; init; }
    public decimal ExcessPremium { get; init; }
    public string Excess { get; init; } = "";
    public string Declaration { get; init; } = "";
    public string Deductibles { get; init; } = "";
    public string Notes { get; init; } = "";
    public string GenerateSlipStatus { get; init; } = "";
    public string StopApply { get; init; } = "";
    public string DomesticPurchase { get; init; } = "";
    public string DomesticSales { get; init; } = "";
    public string Exports { get; init; } = "";
    public string Imports { get; init; } = "";
    public string CifImport { get; init; } = "";
    public string StockTransfer { get; init; } = "";
    public string CarrierInfo { get; init; } = "";
    public string DomesticValuation { get; init; } = "";
    public string ExportValuation { get; init; } = "";
    public string IgmValuation { get; init; } = "";
    public string ImportValuation { get; init; } = "";
    public string ContainerValuation { get; init; } = "";
    public string EstimatedTurnover { get; init; } = "";
    public bool CheckSales { get; init; }
    public bool CheckPurchase { get; init; }
    public bool CheckCif { get; init; }
    public IReadOnlyList<long> ClauseIds { get; init; } = [];
    public IReadOnlyList<MarineConditionRequest> SpecialConditions { get; init; } = [];
    public IReadOnlyList<MarineLocationRequest> Locations { get; init; } = [];
    public IReadOnlyList<MarineClaimRequest> Claims { get; init; } = [];
}

/// <summary>A selected Marine special condition and its user-entered requirement text.</summary>
public sealed record MarineConditionRequest(int Id, string Condition, string SpecialRequirement);

/// <summary>A location and sum-insured breakdown included in a Marine quotation.</summary>
public sealed record MarineLocationRequest(
    string Company,
    decimal Import,
    decimal Domestic,
    decimal ExportSales,
    decimal DomesticSales,
    decimal Rate,
    bool StampDuty,
    bool ApplyTax,
    decimal TaxRate);

/// <summary>Claim experience for a company and policy year.</summary>
public sealed record MarineClaimRequest(
    string Company,
    string LineOfBusiness,
    string Year,
    decimal Premium,
    decimal ClaimPaid,
    decimal ClaimOutstanding,
    decimal Incurred,
    decimal ClaimExperience,
    string Remarks);

/// <summary>Identifiers returned after creating or updating a Marine quotation.</summary>
public sealed record MarineQuoteSaveResponse(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string Message);

/// <summary>Confirms that a Marine quotation slip was opened successfully.</summary>
public sealed record MarineSlipGeneratedResponse(string Message);

/// <summary>A condition saved against a Marine quotation outside the master checklist.</summary>
public sealed record MarineFreeformConditionDto(string Condition, string Value);

/// <summary>A Marine special requirement selected for a quotation.</summary>
public sealed record MarineSlipRequirementDto(string Requirement, string Condition);

/// <summary>Quotation information and selected checklist items used to generate a Marine slip.</summary>
public sealed record MarineSlipResponse(
    MarineQuoteResponse Quotation,
    string InsuranceCompanyName,
    IReadOnlyList<string> Clauses,
    IReadOnlyList<MarineSlipRequirementDto> SpecialRequirements);

/// <summary>Request to email a Marine slip with optional Excel and PDF attachments.</summary>
public sealed record MarineSlipEmailRequest
{
    [Required, StringLength(4000)]
    public required string To { get; init; }

    [StringLength(1000)]
    public string Cc { get; init; } = "";

    [Required, StringLength(200)]
    public string Subject { get; init; } = "Marine Insurance - Quotation";

    [StringLength(10000)]
    public string Message { get; init; } = "";

    public bool AttachExcel { get; init; } = true;
    public bool AttachPdf { get; init; } = true;
}

/// <summary>Confirms that a Marine slip email was sent.</summary>
public sealed record MarineSlipEmailResponse(string Message);

/// <summary>Confirms that a Marine quotation was deleted.</summary>
public sealed record MarineQuoteDeleteResponse(string Message);

/// <summary>A legacy Marine quotation and its related location, claim, and condition rows.</summary>
public sealed record MarineQuoteResponse(
    long QuoteId,
    long QuotationId,
    IReadOnlyDictionary<string, object?> Header,
    IReadOnlyDictionary<string, object?> Details,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Locations,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Claims,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> SpecialConditions,
    IReadOnlyList<MarineFreeformConditionDto> FreeformSpecialConditions);

/// <summary>One item-wise answer of an insurer to the Marine RFQ (clause / special condition ...).</summary>
public sealed class MarineRfqDetailDto
{
    public string SectionCode { get; set; } = "";      // e.g. MARINE_CLAUSE / MARINE_SPECIAL_CONDITION
    public string ItemKey { get; set; } = "";          // CLAUSE_1, SPECIAL_1 ...
    public string ItemDescription { get; set; } = "";
    public bool? Agreed { get; set; }                  // null = not answered
    public string Remark { get; set; } = "";
}

/// <summary>One insurance company column of the Marine Add To Compare page (same shape as the PEEI one).</summary>
public sealed class MarineRfqCompanyDto
{
    public int CompanyId { get; set; }                 // Ins_CompanyId (the page resolves the name from /api/insurance-company-rfq/companies)
    public string CompanyName { get; set; } = "";
    public long AssignmentId { get; set; }
    public long ResponseId { get; set; }               // 0 = no response yet
    public string ResponseStatus { get; set; } = "";
    public DateTime? SentDate { get; set; }
    public DateTime? ResponseDate { get; set; }
    public string RecipientEmails { get; set; } = "";
    public string PremiumInclGst { get; set; } = "";
    public string Capacity { get; set; } = "";
    public string OverallRemark { get; set; } = "";
    // every saved response field (PREMIUM_INCL_GST, CAPACITY, ... )
    public Dictionary<string, string> Fields { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<MarineRfqDetailDto> Details { get; set; } = new();
}