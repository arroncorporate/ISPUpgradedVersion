using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ArronInsurance.Api.DTOs.Boiler;

// ── Lookups ────────────────────────────────────────────────────────────────

/// <summary>
/// One active row of Boiler_Risk_Desc_Master (old "Project Description" auto-complete).
/// Rates are the values the old page showed in LblBasicRate / LblStipulatedRate (ToString("n2")).
/// </summary>
public sealed record BoilerDescriptionDto(
    long Id,
    string Description,
    decimal BasicRate,
    decimal StipulatedRate);

/// <summary>
/// One row of SP_Get_Boiler_Risk_Desc_Addon_Master (Boiler_AddonStatus = 1).
/// JSON keys are pinned so the page reads the same names as the table columns.
/// </summary>
public sealed class BoilerAddonDto
{
    [JsonPropertyName("Boiler_AddonId")] public long Boiler_AddonId { get; set; }
    [JsonPropertyName("Boiler_AddonName")] public string Boiler_AddonName { get; set; } = "";
    [JsonPropertyName("Boiler_Percentage")] public decimal Boiler_Percentage { get; set; }
    [JsonPropertyName("Boiler_PerMille")] public decimal Boiler_PerMille { get; set; }
    [JsonPropertyName("Boiler_SumInsured")] public bool Boiler_SumInsured { get; set; }
    [JsonPropertyName("Boiler_PerMile_Percent")] public decimal Boiler_PerMile_Percent { get; set; }
    [JsonPropertyName("Boiler_Factors")] public string Boiler_Factors { get; set; } = "";
    [JsonPropertyName("Boiler_Formula")] public string Boiler_Formula { get; set; } = "";
}

public sealed record BoilerServiceTaxDto(decimal ServiceTaxRate);

// ── Category rows (old GridCategory) ───────────────────────────────────────

/// <summary>
/// One boiler added with "Add to Category List".
/// Each row carries two premiums, exactly as the old grid:
///   Boiler premium      = Round(BoilerSumInsured × BoilerRate / 1000, 2)  (Boiler Premium Rate = Basic rate)
///   Surrounding premium = Round(SurrSumInsured × SurrRate / 1000, 2)      (Stipulated Age For Basic rate)
/// </summary>
public sealed class BoilerCategoryRowDto
{
    public int Index { get; set; }
    public string Description { get; set; } = "";
    public string RegNo { get; set; } = "";
    public int MfgYear { get; set; }
    public decimal BoilerSumInsured { get; set; }
    public decimal BoilerRate { get; set; }
    public decimal BoilerPremium { get; set; }
    public decimal SurrSumInsured { get; set; }
    public decimal SurrRate { get; set; }
    public decimal SurrPremium { get; set; }
}

// ── Add-on save payload (Boiler_Risk_Addon_Calc_Master) ────────────────────

public sealed class BoilerAddonSaveDto
{
    public long AddonId { get; set; }
    public decimal Amount { get; set; }
    public decimal Rate { get; set; }
    public decimal Premium { get; set; }
}

// ── Save / Update request ──────────────────────────────────────────────────

public sealed class SaveBoilerQuotationRequest
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }

    // ── Client information (CPM flow: entity + company codes) ────────────
    [Required] public string ClientName { get; set; } = "";
    public string ClientAddress { get; set; } = "";
    public string MobileNo { get; set; } = "";
    public string EmailId { get; set; } = "";
    public string ClientType { get; set; } = "Corporate";
    public string Intermediary { get; set; } = "";
    public long ClientId { get; set; }
    public long GroupId { get; set; }
    public long PlantId { get; set; }
    public int ProductId { get; set; }
    public string EntityName { get; set; } = "";
    public string EntityCode { get; set; } = "";
    /// <summary>Generated server-side on first save; ignored on update.</summary>
    public string QuoteNumber { get; set; } = "";
    /// <summary>Optional: no longer captured on the calculator page (sent as null).</summary>
    public string? OtherDetail { get; set; }

    // ── Policy (old Boiler_Risk_Calc_Master.aspx fields) ─────────────────
    public string PreviousPolicyNo { get; set; } = "";
    public string PreviousPolicyExpiryDate { get; set; } = "";
    [Required] public string InceptionDate { get; set; } = "";
    [Required] public string ExpiryDate { get; set; } = "";
    [Required] public long InsuranceCompanyId { get; set; }
    /// <summary>"Property Cover At" (Boiler_CoverAt).</summary>
    public string CoverAt { get; set; } = "";
    /// <summary>"Description of Boiler" (Boiler_Description).</summary>
    public string BoilerDescription { get; set; } = "";

    // ── Category rows + add-ons ──────────────────────────────────────────
    public List<BoilerCategoryRowDto> Categories { get; set; } = [];
    public List<BoilerAddonSaveDto> Addons { get; set; } = [];
    /// <summary>Claims Details (same as MBD / CPM), stored in Boiler_Claim_Experience.</summary>
    public List<BoilerClaimRecordDto> ClaimRecords { get; set; } = [];

    // ── Totals (client values are informational — server recomputes) ─────
    public decimal DiscountPercent { get; set; }
    public decimal ServiceTaxRate { get; set; }
}

/// <summary>Premium breakdown — computed by BoilerService with the old PremiumCalculation() formulas.</summary>
public sealed class BoilerPremiumSummaryDto
{
    public decimal TotalBoilerSumInsured { get; set; }
    public decimal TotalSurrSumInsured { get; set; }
    /// <summary>Highest Boiler rate across the categories (old ViewState["BoilerRate"]).</summary>
    public decimal BoilerRate { get; set; }
    public decimal BoilerPremium { get; set; }       // LblBoilerPre
    public decimal SurrPremium { get; set; }         // LblSurroundingPre
    public decimal TplPremium { get; set; }          // LblTPLPre (sum of add-ons)
    public decimal Total { get; set; }               // LblTotal
    public decimal DiscountPercent { get; set; }     // TxtDiscount
    public decimal DiscountAmount { get; set; }      // LblDisTotal
    public decimal AfterDiscount { get; set; }       // LblAftrDiscount / LblTotalPremum
    public decimal ServiceTaxRate { get; set; }      // LblSTax
    public decimal ServiceTax { get; set; }          // LblSTaxPremium
    public decimal PayablePremium { get; set; }      // LblPremiumPayable
}

public sealed record BoilerSaveResult(
    bool Success,
    string Message,
    long QuoteId,
    long QuotationId,
    string QuoteNumber = "");

/// <summary>Body of POST /api/boiler/calculate — preview of the server-side premium.</summary>
public sealed class BoilerCalculateRequest
{
    public List<BoilerCategoryRowDto> Categories { get; set; } = [];
    public List<BoilerAddonSaveDto> Addons { get; set; } = [];
    public decimal DiscountPercent { get; set; }
    public decimal ServiceTaxRate { get; set; }
}

// ── Duplicate check (old CheckDuplication → SP_Check_Duplication_Boiler) ──

public sealed class BoilerDuplicateCheckRequest
{
    public string ClientType { get; set; } = "Corporate";
    public string ClientName { get; set; } = "";
    public long InsuranceCompanyId { get; set; }
    public string PreviousPolicyNo { get; set; } = "";
    public string InceptionDate { get; set; } = "";
}

public sealed class BoilerDuplicateRowDto
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public string InsuredName { get; set; } = "";
    public string InsuranceCompany { get; set; } = "";
    public DateTime? InceptionDate { get; set; }
    public decimal PayablePremium { get; set; }
}

// ── Read DTO ───────────────────────────────────────────────────────────────

public sealed class BoilerQuotationDetailDto
{
    public long QuotationId { get; set; }
    public long QuoteId { get; set; }

    // header
    public string ClientName { get; set; } = "";
    public string ClientAddress { get; set; } = "";
    public string MobileNo { get; set; } = "";
    public string EmailId { get; set; } = "";
    public string ClientType { get; set; } = "";
    public string Intermediary { get; set; } = "";
    public long ClientId { get; set; }
    public long GroupId { get; set; }
    public long PlantId { get; set; }
    public int ProductId { get; set; }
    public string EntityName { get; set; } = "";
    public string EntityCode { get; set; } = "";
    public string QuoteNumber { get; set; } = "";
    public string OtherDetail { get; set; } = "";

    // policy
    public string PreviousPolicyNo { get; set; } = "";
    public DateTime? PreviousPolicyExpiryDate { get; set; }
    public DateTime InceptionDate { get; set; }
    public DateTime ExpiryDate { get; set; }
    public long InsuranceCompanyId { get; set; }
    public string CoverAt { get; set; } = "";
    public string BoilerDescription { get; set; } = "";
    public string GenerateSlipStatus { get; set; } = "";

    // rows
    public List<BoilerCategoryRowDto> Categories { get; set; } = [];
    public List<BoilerAddonSaveDto> Addons { get; set; } = [];
    public List<BoilerClaimRecordDto> ClaimRecords { get; set; } = [];

    // totals (as stored)
    public decimal BoilerPremium { get; set; }
    public decimal SurrPremium { get; set; }
    public decimal TplPremium { get; set; }
    public decimal Total { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal AfterDiscount { get; set; }
    public decimal ServiceTaxRate { get; set; }
    public decimal ServiceTax { get; set; }
    public decimal PayablePremium { get; set; }
}

// ── Claims Details (same shape as MBD / CPM) ───────────────────────────────

/// <summary>One "company + line-of-business" block with its year rows.</summary>
public sealed class BoilerClaimRecordDto
{
    public string CompanyName { get; set; } = "";
    public string LineOfBusiness { get; set; } = "";
    public List<BoilerClaimRowDto> Rows { get; set; } = [];
}

public sealed class BoilerClaimRowDto
{
    public string Year { get; set; } = "";
    public decimal PremBefGst { get; set; }
    public decimal ClaimsPaid { get; set; }
    public decimal Outstanding { get; set; }
    public decimal Incurred { get; set; }
    /// <summary>(Incurred / PremBefGst) × 100; null when PremBefGst is zero.</summary>
    public decimal? ClaimsRatio { get; set; }
    public string Remarks { get; set; } = "";
}
