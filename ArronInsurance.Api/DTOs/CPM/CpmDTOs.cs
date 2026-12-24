using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ArronInsurance.Api.DTOs;

// ── Lookups ────────────────────────────────────────────────────────────────

/// <summary>
/// One row from CPM_Rate_master.
/// Column aliases used in the direct-table query in CpmRepository.GetRiskDescriptionsAsync()
/// and also compatible with sp_get_CPM_byId (same column set).
/// </summary>
public sealed record CpmRiskDescriptionDto(
    long Id,
    string Description,
    string RiskCode,
    string RiskGroup,
    decimal Rate);

/// <summary>
/// Maps to sp_getAll_CPM_Addon_Master result set.
/// Columns are prefixed CPM_ in the SP result — Dapper maps them directly.
/// Computed properties expose camelCase aliases for JSON/JS but are excluded
/// from serialization to avoid property-name collisions.
/// </summary>
public sealed class CpmAddonDto
{
    // System.Text.Json lowercases the first letter of each segment by default.
    // CPM_AddonId → "cPM_AddonId" which JS cannot read as "CPM_AddonId".
    // [JsonPropertyName] pins the exact JSON key the JS expects.
    [JsonPropertyName("CPM_AddonId")] public long CPM_AddonId { get; set; }
    [JsonPropertyName("CPM_AddonName")] public string CPM_AddonName { get; set; } = "";
    [JsonPropertyName("CPM_Percentage")] public decimal CPM_Percentage { get; set; }
    [JsonPropertyName("CPM_PerMille")] public decimal CPM_PerMille { get; set; }
    [JsonPropertyName("CPM_Factors")] public string CPM_Factors { get; set; } = "";
    [JsonPropertyName("CPM_FactorMulValue")] public decimal CPM_FactorMulValue { get; set; }
    [JsonPropertyName("CPM_FactorDivision")] public decimal CPM_FactorDivision { get; set; }
    [JsonPropertyName("CPM_subDiscount")] public bool CPM_subDiscount { get; set; }
    [JsonPropertyName("CPM_AddonStatus")] public bool CPM_AddonStatus { get; set; }
}

/// <summary>
/// Maps to sp_getAll_CPM_Clauses_master result set.
/// CPM_AddonId == 0 → standard clause (filter applied in repository).
/// </summary>
public sealed class CpmClauseDto
{
    [JsonPropertyName("CPM_ClauseId")] public int CPM_ClauseId { get; set; }
    [JsonPropertyName("CPM_AddonId")] public int CPM_AddonId { get; set; }  // 0 = standard clause
    [JsonPropertyName("CPM_ClauseName")] public string CPM_ClauseName { get; set; } = "";
    [JsonPropertyName("CPM_Status")] public bool CPM_Status { get; set; }
}

public sealed record CpmExcessDto(int ExcessId, string ValueOfEquipments);

public sealed record CpmInsuranceCompanyDto(long CompanyId, string CompanyName);

/// <summary>
/// SelectState SP → columns: PK_StateID, Statename, FK_CountryID, statestatus.
/// [JsonIgnore] on computed aliases avoids System.Text.Json property-name collision
/// (Statename and StateName both camelCase to "stateName").
/// </summary>
public sealed class CpmStateDto
{
    // Dapper maps PK_StateID from Tbl_State; pin JSON key so JS reads "PK_StateID" not "pK_StateID"
    [JsonPropertyName("PK_StateID")] public int PK_StateID { get; set; }
    [JsonPropertyName("Statename")] public string Statename { get; set; } = "";
}

/// <summary>
/// sp_get_District_byStateId → columns: PK_DistrictId, DistrictName, FK_StateId, DistrictStatus.
/// </summary>
public sealed class CpmDistrictDto
{
    // Dapper maps PK_DistrictId from Tbl_District; pin JSON key so JS reads "PK_DistrictId" not "pK_DistrictId"
    [JsonPropertyName("PK_DistrictId")] public int PK_DistrictId { get; set; }
    [JsonPropertyName("DistrictName")] public string DistrictName { get; set; } = "";
    [JsonPropertyName("FK_StateId")] public int FK_StateId { get; set; }
}

// ── Excel Template / Upload ────────────────────────────────────────────────

public sealed class CpmRiskRowDto
{
    public int SrNo { get; set; }
    public string RiskDescription { get; set; } = "";
    public string RiskCode { get; set; } = "";
    public string RiskGroup { get; set; } = "";
    public string MachineDescription { get; set; } = "";
    public decimal SumInsured { get; set; }
    public decimal Rate { get; set; }
    public decimal Premium { get; set; }
    // ── New columns added per CPM_Quotation_RiskRows table ──────────────
    public string Location { get; set; } = "";
    public int Year { get; set; }
    public int Quantity { get; set; }
}

public sealed class CpmUploadResultDto
{
    public List<CpmRiskRowDto> Rows { get; set; } = [];
    public decimal Subtotal { get; set; }
}

// ── Addon save payload ─────────────────────────────────────────────────────

public sealed class CpmAddonSaveDto
{
    public int AddonId { get; set; }
    public decimal Amount { get; set; }
    public decimal Rate { get; set; }
    public decimal Premium { get; set; }
    public bool DiscStatus { get; set; }
    public decimal ActualRate { get; set; }
    // Nullable: JS sends this as "cdate" (lowercase). If absent or unparseable,
    // the repository falls back to DateTime.Now — prevents SqlDateTime overflow
    // from DateTime.MinValue (0001-01-01) which is below SQL Server's minimum (1753-01-01).
    [System.Text.Json.Serialization.JsonPropertyName("cdate")]
    public DateTime? CpmCDate { get; set; }
}

// ── Main Save / Update request ─────────────────────────────────────────────

public sealed class SaveCpmQuotationRequest
{
    // ── IDs (0 = new) ──────────────────────────────────────────────────
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }

    // ── Client header ───────────────────────────────────────────────────
    /// <summary>
    /// Original CPM_Cdate from CPM_QuotationHeader_Master.
    /// Must be sent back on Update so sp_update_CPM_QuotationHeader_master
    /// receives its required @CPM_Cdate parameter.
    /// Leave empty on Insert — the repository uses DateTime.Now in that case.
    /// </summary>
    public string? CpmCdate { get; set; }
    [Required] public string ClientName { get; set; } = "";
    public string ClientDob { get; set; } = "";
    public string ClientAddress { get; set; } = "";
    public string Intermediary { get; set; } = "";
    public string ClientType { get; set; } = "Individual";
    public string MobileNo { get; set; } = "";
    public string EmailId { get; set; } = "";
    public long ClientId { get; set; }
    public long GroupId { get; set; }
    public long PlantId { get; set; }
    public string PlantName { get; set; } = "";
    public int ProductId { get; set; }
    public string OtherDetail { get; set; } = "";
    public List<string> AdditionalInsured { get; set; } = [];

    // ── Policy ──────────────────────────────────────────────────────────
    [Required] public string InceptionDate { get; set; } = "";
    [Required] public string ExpiryDate { get; set; } = "";
    public string PreviousPolicy { get; set; } = "";
    public string PreviousPolicyDate { get; set; } = "";
    public int ShortPeriodInsurance { get; set; }
    public int StateId { get; set; }
    public int DistrictId { get; set; }
    public string Zone { get; set; } = "";
    [Required] public long InsuranceCompanyId { get; set; }
    public List<string> Hypothication { get; set; } = [];

    // ── Risk rows uploaded via Excel ─────────────────────────────────────
    [Required] public List<CpmRiskRowDto> RiskRows { get; set; } = [];

    // ── Calculations ─────────────────────────────────────────────────────
    public decimal TotalSumInsured { get; set; }
    public decimal TotalPremium { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal PremiumAfterDiscount { get; set; }

    public bool EarthquakeIsDisc { get; set; }
    public decimal EarthquakeAmount { get; set; }
    public decimal EarthquakeRate { get; set; }
    public decimal EarthquakePremium { get; set; }

    public bool StfiIsDisc { get; set; }
    public decimal StfiAmount { get; set; }
    public decimal StfiRate { get; set; }
    public decimal StfiPremium { get; set; }

    public bool FloterIsDisc { get; set; }
    public decimal FloterPremium { get; set; }

    public decimal AllTotalPremium { get; set; }
    public decimal NetPremium { get; set; }
    public decimal ServiceTaxRate { get; set; }
    public decimal ServiceTax { get; set; }
    public decimal PayablePremium { get; set; }
    public decimal ShortRatePremium { get; set; }
    public decimal ShortRateGstPremium { get; set; }
    public decimal SortPeriodPremium { get; set; }

    // ── Addons / Clauses / Excess ─────────────────────────────────────────
    public List<CpmAddonSaveDto> Addons { get; set; } = [];
    public string Clauses { get; set; } = "";
    public string ExcessIds { get; set; } = "";

    // ── Annexure (optional) ───────────────────────────────────────────────
    public string? AnnexurePath { get; set; }
    public string? AnnexureFileName { get; set; }
    public string? AnnexureFileType { get; set; }
    public DateTime? AnnexureUploadDate { get; set; }

    // ── Issue 4 — Entity / QuoteNumber fields ─────────────────────────────
    /// <summary>Name of the entity selected from the entity dropdown (multiselect label).</summary>
    public string EntityName { get; set; } = "";
    /// <summary>Comma-separated company codes / IDs from the company picker.</summary>
    public string EntityCode { get; set; } = "";
    /// <summary>Auto-generated on save using EntityName + 4-digit random. Read-only on update.</summary>
    public string QuoteNumber { get; set; } = "";
    /// <summary>Free-text notes — kept NULL for now per requirements.</summary>
    public string? Notes { get; set; }

    // ── Issue 2 — Claim experience records ───────────────────────────────
    public List<CpmClaimRecordDto> ClaimRecords { get; set; } = [];
}

// ── Claim experience DTOs (Issue 2) ──────────────────────────────────────

/// <summary>
/// One "company + line-of-business" block with 5 year rows.
/// Mirrors the IAR_Claim_Exp table structure plus a rows sub-list.
/// </summary>
public sealed class CpmClaimRecordDto
{
    public string CompanyName { get; set; } = "";
    public string LineOfBusiness { get; set; } = "";
    /// <summary>Always 5 rows — one per FY (2021-2022 … 2025-2026).</summary>
    public List<CpmClaimRowDto> Rows { get; set; } = [];
}

/// <summary>One year-row inside a claim record.</summary>
public sealed class CpmClaimRowDto
{
    public string Year { get; set; } = "";           // e.g. "2024-2025"
    public decimal PremBefGst { get; set; }
    public decimal ClaimsPaid { get; set; }
    public decimal Outstanding { get; set; }
    public decimal Incurred { get; set; }            // = ClaimsPaid + Outstanding
    /// <summary>
    /// Claims ratio in percent: (Incurred / PremBefGst) × 100.
    /// Stored in CPM_Claim_Experience.Claims_Ratio.
    /// Null when PremBefGst is zero (avoid divide-by-zero).
    /// </summary>
    public decimal? ClaimsRatio { get; set; }
    public string Remarks { get; set; } = "";
}

// ── Read / list DTOs ──────────────────────────────────────────────────────

public sealed class CpmQuoteHeaderDto
{
    public long QuoteId { get; set; }
    public string InsuredName { get; set; } = "";
    public string ClientType { get; set; } = "";
    public DateTime CreatedDate { get; set; }
    public string IntermediaryName { get; set; } = "";
    public string LocationAddress { get; set; } = "";
    public bool Status { get; set; }
    public List<CpmQuotationSummaryDto> Quotations { get; set; } = [];
}

public sealed class CpmQuotationSummaryDto
{
    public long QuotationId { get; set; }
    public string InsuranceCompany { get; set; } = "";
    public decimal PayablePremium { get; set; }
    public decimal NetPremium { get; set; }
    public DateTime InceptionDate { get; set; }
    public DateTime ExpiryDate { get; set; }
    public bool GenerateSlipStatus { get; set; }
}

public sealed class CpmQuotationDetailDto
{
    public long QuotationId { get; set; }
    public long QuoteId { get; set; }

    // header
    /// <summary>Original CPM_Cdate from CPM_QuotationHeader_Master (ISO string).
    /// Returned to the client so it can be echoed back in the Update payload.</summary>
    public string? CpmCdate { get; set; }
    public string ClientName { get; set; } = "";
    public string ClientDob { get; set; } = "";
    public string ClientAddress { get; set; } = "";
    public string Intermediary { get; set; } = "";
    public string ClientType { get; set; } = "";
    public string MobileNo { get; set; } = "";
    public string EmailId { get; set; } = "";
    public long ClientId { get; set; }
    public long GroupId { get; set; }
    public long PlantId { get; set; }
    public string PlantName { get; set; } = "";
    public int ProductId { get; set; }
    public string OtherDetail { get; set; } = "";

    // Raw pipe-delimited string from SQL alias; split in repository
    [JsonIgnore] public string? _AdditionalInsuredRaw { get; set; }
    public List<string> AdditionalInsured { get; set; } = [];

    // policy
    public DateTime InceptionDate { get; set; }
    public DateTime ExpiryDate { get; set; }
    public string PreviousPolicy { get; set; } = "";
    public DateTime? PreviousPolicyDate { get; set; }
    public int ShortPeriodInsurance { get; set; }
    public int StateId { get; set; }
    public int DistrictId { get; set; }
    public string Zone { get; set; } = "";
    public long InsuranceCompanyId { get; set; }
    public string InsuranceCompanyName { get; set; } = "";

    // Raw comma-delimited string from SQL alias; split in repository
    [JsonIgnore] public string? _HypothicationRaw { get; set; }
    public List<string> Hypothication { get; set; } = [];

    // risk rows
    public List<CpmRiskRowDto> RiskRows { get; set; } = [];

    // calcs
    public decimal TotalSumInsured { get; set; }
    public decimal TotalPremium { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal PremiumAfterDiscount { get; set; }
    public bool EarthquakeIsDisc { get; set; }
    public decimal EarthquakeAmount { get; set; }
    public decimal EarthquakeRate { get; set; }
    public decimal EarthquakePremium { get; set; }
    public bool StfiIsDisc { get; set; }
    public decimal StfiAmount { get; set; }
    public decimal StfiRate { get; set; }
    public decimal StfiPremium { get; set; }
    public bool FloterIsDisc { get; set; }
    public decimal FloterPremium { get; set; }
    public decimal AllTotalPremium { get; set; }
    public decimal NetPremium { get; set; }
    public decimal ServiceTaxRate { get; set; }
    public decimal ServiceTax { get; set; }
    public decimal PayablePremium { get; set; }
    public decimal ShortRatePremium { get; set; }
    public decimal ShortRateGstPremium { get; set; }
    public decimal SortPeriodPremium { get; set; }

    public List<CpmAddonSaveDto> Addons { get; set; } = [];
    public string Clauses { get; set; } = "";
    public string ExcessIds { get; set; } = "";

    public string? AnnexurePath { get; set; }
    public string? AnnexureFileName { get; set; }
    public string? AnnexureFileType { get; set; }
    public DateTime? AnnexureUploadDate { get; set; }

    // ── Issue 4 — Entity / QuoteNumber ───────────────────────────────────
    public string EntityName { get; set; } = "";
    public string EntityCode { get; set; } = "";
    public string QuoteNumber { get; set; } = "";
    public string? Notes { get; set; }

    // ── Issue 2 — Claim experience ────────────────────────────────────────
    public List<CpmClaimRecordDto> ClaimRecords { get; set; } = [];
}

// ── Zone / rate lookups returned to front-end ──────────────────────────────

public sealed record CpmZoneRateDto(
    string Zone,
    decimal EarthquakeRate,
    decimal StfiRate,
    decimal ServiceTaxRate);

/// <summary>
/// Result returned to the client after save/update.
/// QuoteNumber is the generated quote number (empty string on update where it already exists).
/// </summary>
public sealed record CpmSaveResult(
    bool Success,
    string Message,
    long QuoteId,
    long QuotationId,
    string QuoteNumber = "");