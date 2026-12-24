using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ArronInsurance.Api.DTOs.MBD;

// ── Lookups ────────────────────────────────────────────────────────────────

/// <summary>One active row of MBD_Desc_Master (used to build the Excel template).</summary>
public sealed record MbdDescriptionDto(
    long Id,
    string Description,
    string RiskCode,
    decimal Rate);

/// <summary>
/// One row of SP_Get_MBD_Addon_master (MBD_Addon_master WHERE MBD_AddonStatus = 1).
/// JSON keys are pinned so the page reads the same names as the table columns.
/// </summary>
public sealed class MbdAddonDto
{
    [JsonPropertyName("MBD_AddonID")] public long MBD_AddonID { get; set; }
    [JsonPropertyName("MBD_AddonName")] public string MBD_AddonName { get; set; } = "";
    [JsonPropertyName("MBD_Percentage")] public decimal MBD_Percentage { get; set; }
    [JsonPropertyName("MBD_PrecentageValue")] public decimal MBD_PrecentageValue { get; set; }
    [JsonPropertyName("MBD_Formula")] public string MBD_Formula { get; set; } = "";

    /// <summary>
    /// Add-on rate, exactly as old MBD.aspx.cs getAddonRates():
    ///   Percentage &gt; 0 → rate = Percentage, and if PrecentageValue &gt; 0 → Percentage × PrecentageValue.
    ///   Otherwise 0. Rounded to 3 decimals (lblRate = Math.Round(rates, 3)).
    /// </summary>
    [JsonPropertyName("Rate")] public decimal Rate { get; set; }
}

public sealed record MbdServiceTaxDto(decimal ServiceTaxRate);

// ── Description rows (Excel template / upload) ─────────────────────────────

public sealed class MbdRiskRowDto
{
    public int SrNo { get; set; }
    public long DescriptionId { get; set; }
    public string Description { get; set; } = "";
    public string Details { get; set; } = "";
    public decimal SumInsured { get; set; }
    public string RiskCode { get; set; } = "";
    public decimal Rate { get; set; }
    public decimal Premium { get; set; }
}

public sealed class MbdUploadResultDto
{
    public List<MbdRiskRowDto> Rows { get; set; } = [];
    public decimal TotalSumInsured { get; set; }
    public decimal Subtotal { get; set; }
}

// ── Add-on save payload ────────────────────────────────────────────────────

public sealed class MbdAddonSaveDto
{
    public long AddonId { get; set; }
    public decimal Amount { get; set; }
    public decimal Rate { get; set; }
    public decimal Premium { get; set; }
}

// ── Save / Update request ──────────────────────────────────────────────────

public sealed class SaveMbdQuotationRequest
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }

    // ── Client information (CPM flow: entity + company codes) ────────────
    [Required] public string ClientName { get; set; } = "";
    public string ClientAddress { get; set; } = "";
    public string MobileNo { get; set; } = "";
    public string EmailId { get; set; } = "";
    public string ClientType { get; set; } = "Individual";
    public string Intermediary { get; set; } = "";
    public long ClientId { get; set; }
    public long GroupId { get; set; }
    public long PlantId { get; set; }
    public int ProductId { get; set; }
    public string EntityName { get; set; } = "";
    public string EntityCode { get; set; } = "";
    /// <summary>Generated server-side on first save; ignored on update.</summary>
    public string QuoteNumber { get; set; } = "";

    // ── Policy ────────────────────────────────────────────────────────────
    [Required] public string InceptionDate { get; set; } = "";
    [Required] public string ExpiryDate { get; set; } = "";
    public string PreviousPolicyExpiryDate { get; set; } = "";
    public string ExpiringYearPolicyNo { get; set; } = "";
    public string LocationCover { get; set; } = "";
    public string PolicyType { get; set; } = "";
    public int ShortPeriodInsurance { get; set; }
    [Required] public long InsuranceCompanyId { get; set; }
    public string Excess { get; set; } = "";
    public List<string> Hypothecation { get; set; } = [];
    public string Coverage { get; set; } = "";
    public string OtherTerms { get; set; } = "";
    /// <summary>Excel file path returned by POST /api/mbd/description-file.</summary>
    public string? DescriptionFilePath { get; set; }

    /// <summary>Expiry-policy file path returned by POST /api/mbd/annexure (stored in MBD_LocationFile).</summary>
    public string? AnnexurePath { get; set; }

    // ── Description rows + add-ons + claims ──────────────────────────────
    public List<MbdRiskRowDto> RiskRows { get; set; } = [];
    public List<MbdAddonSaveDto> Addons { get; set; } = [];
    public List<MbdClaimRecordDto> ClaimRecords { get; set; } = [];

    // ── Totals (client values are informational — server recomputes) ─────
    public decimal DiscountPercent { get; set; }
    public decimal ServiceTaxRate { get; set; }
}

// ── Claim experience (same shape as CPM) ───────────────────────────────────

/// <summary>One "company + line-of-business" block with its year rows.</summary>
public sealed class MbdClaimRecordDto
{
    public string CompanyName { get; set; } = "";
    public string LineOfBusiness { get; set; } = "";
    public List<MbdClaimRowDto> Rows { get; set; } = [];
}

public sealed class MbdClaimRowDto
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

/// <summary>Premium breakdown — computed by MbdService with the old MBD.aspx.cs formulas.</summary>
public sealed class MbdPremiumSummaryDto
{
    public decimal TotalSumInsured { get; set; }
    public decimal DescriptionPremium { get; set; }
    public decimal AddonPremium { get; set; }
    public decimal TotalPremium { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal NetPremium { get; set; }
    public decimal ServiceTaxRate { get; set; }
    public decimal ServiceTax { get; set; }
    public decimal PayablePremium { get; set; }
}

public sealed record MbdSaveResult(
    bool Success,
    string Message,
    long QuoteId,
    long QuotationId,
    string QuoteNumber = "",
    string? Warning = null);

// ── Read DTOs ──────────────────────────────────────────────────────────────

public sealed class MbdQuoteHeaderDto
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public string QuoteNumber { get; set; } = "";
    public string InsuredName { get; set; } = "";
    public string EntityName { get; set; } = "";
    public DateTime CreatedDate { get; set; }
    public DateTime InceptionDate { get; set; }
    public decimal PayablePremium { get; set; }
}

public sealed class MbdQuotationDetailDto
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

    // policy
    public DateTime InceptionDate { get; set; }
    public DateTime ExpiryDate { get; set; }
    public DateTime? PreviousPolicyExpiryDate { get; set; }
    public string ExpiringYearPolicyNo { get; set; } = "";
    public string LocationCover { get; set; } = "";
    public string PolicyType { get; set; } = "";
    public int ShortPeriodInsurance { get; set; }
    public long InsuranceCompanyId { get; set; }
    public string Excess { get; set; } = "";
    [JsonIgnore] public string? _HypothecationRaw { get; set; }
    public List<string> Hypothecation { get; set; } = [];
    public string GenerateSlipStatus { get; set; } = "";
    public string Coverage { get; set; } = "";
    public string OtherTerms { get; set; } = "";
    public string? DescriptionFilePath { get; set; }
    public string? DescriptionFileName { get; set; }
    public string? AnnexurePath { get; set; }
    /// <summary>Original file name, recovered from the stored file name (see MbdController.UploadAnnexure).</summary>
    public string? AnnexureFileName { get; set; }

    // rows
    public List<MbdRiskRowDto> RiskRows { get; set; } = [];
    public List<MbdAddonSaveDto> Addons { get; set; } = [];
    public List<MbdClaimRecordDto> ClaimRecords { get; set; } = [];

    // totals (as stored)
    public decimal TotalPremium { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal NetPremium { get; set; }
    public decimal ServiceTaxRate { get; set; }
    public decimal ServiceTax { get; set; }
    public decimal PayablePremium { get; set; }
}
