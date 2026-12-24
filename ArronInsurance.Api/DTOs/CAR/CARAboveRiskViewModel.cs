using Microsoft.AspNetCore.Mvc.Rendering;

namespace IAR.MVC10.Models.CAR;

// ──────────────────────────────────────────────────────────────────────────────
// Top-level view-model  (mirrors EngineeringAboveRiskViewModel exactly,
// with CAR-specific field names where the legacy table columns differ)
// ──────────────────────────────────────────────────────────────────────────────
public sealed class CARAboveRiskViewModel
{
    // ── Identity ──────────────────────────────────────────────────────────────
    public long   QuoteId      { get; set; }
    public long   QuotationId  { get; set; }
    public string UniqueNumber { get; set; } = "";
    public int    ProductId    { get; set; }
    public string ProductName  { get; set; } = "CAR Risk Calculation Master";

    // ── Client info (EAR-style Entity / CompanyCode multi-select) ─────────────
    public string ClientType   { get; set; } = "Corporate";
    public int    EntityId     { get; set; }
    public string EntityName   { get; set; } = "";
    public List<SelectListItem> Entities     { get; set; } = new();
    public List<SelectListItem> CompanyCodes { get; set; } = new();
    public List<string> SelectedCompanyCodes { get; set; } = new();

    public string InsuredName  { get; set; } = "";
    public string Address      { get; set; } = "";
    public string MobileNo     { get; set; } = "";
    public string EmailId      { get; set; } = "";
    public string Intermediate { get; set; } = "";
    public List<SelectListItem> Intermediaries     { get; set; } = new();
    public int    InsuranceCompanyId               { get; set; }
    public List<SelectListItem> InsuranceCompanies { get; set; } = new();
    public string OtherDetail  { get; set; } = "";

    // ── Policy / project dates ─────────────────────────────────────────────────
    public int       PolicyPeriod      { get; set; } = 12;
    public DateTime? PolicyStartDate   { get; set; }
    public DateTime? PolicyEndDate     { get; set; }
    public DateTime? ProjectStartDate  { get; set; }
    public DateTime? ProjectEndDate    { get; set; }

    /// <summary>CAR_Project_Description (risk heading / occupancy category)</summary>
    public string ProjectDescription { get; set; } = "";

    /// <summary>CAR_Erection_Site – project / erection-site name (shown as "Project Name" in the UI)</summary>
    public string ProjectName { get; set; } = "";

    /// <summary>Pipe-delimited hypothecation entries, same as EAR</summary>
    public string Hypothecation { get; set; } = "";

    // ── CAR-specific risk description  ────────────────────────────────────────
    /// <summary>
    /// Header-level category (DDLHeader in legacy ASPX).
    /// Drives the DDLDescription sub-list via SP_Get_CAR_Risk_Desc_Master_ByHeaderID.
    /// </summary>
    public long   DescriptionHeaderId { get; set; }

    /// <summary>Detailed risk description text selected by the user (DDLDescription)</summary>
    public string RiskDescription { get; set; } = "";

    /// <summary>PK_CAR_DescID resolved after selecting the description text</summary>
    public long   DescriptionId { get; set; }

    // ── Locations (one entry per Add-Location click, mirrors EAR) ────────────
    public List<CARLocationViewModel> Locations { get; set; } = new();
    public List<SelectListItem>       States    { get; set; } = new();

    // ── Computed totals (read-only aggregates across all locations) ───────────
    public decimal TotalSumInsured    => Locations.Sum(x => x.TotalSI);
    public decimal BasicPremium       => Locations.Sum(x => x.BasicPremium);
    public decimal STFIPremium        => Locations.Sum(x => x.StfiAmt);
    public decimal EQPremium          => Locations.Sum(x => x.EqAmt);
    public decimal NatcatTotal        => Locations.Sum(x => x.NatcatTotal);
    public decimal NatcatDiscountAmount => Locations.Sum(x => x.NatcatDiscountAmt);
    public decimal TerrorismPremium   => Locations.Sum(x => x.TerrorismAmt);
    public decimal PremiumBeforeGST   => Locations.Sum(x => x.TotalPremium);
    public decimal GstRate            { get; set; } = 18m;
    public decimal GstAmount          => Locations.Sum(x => x.GstAmt);
    public decimal FinalPremium       => Locations.Sum(x => x.FinalPremium);

    // ── Accordions (same as EAR) ───────────────────────────────────────────────
    public List<CARAddonViewModel>  Addons            { get; set; } = new();
    public List<CARClauseViewModel> Clauses           { get; set; } = new();
    public List<string>             Deductibles       { get; set; } = new();
    public List<string>             SpecialConditions { get; set; } = new();
    public List<string>             Exclusions        { get; set; } = new();
    public string Notes { get; set; } = "";
    public List<string>? SavedDeductibleNames { get; set; }

    /// <summary>Value typed against each ticked deductible, keyed by deductible name.</summary>
    public Dictionary<string, string> DeductibleValues { get; set; } = new();

    /// <summary>Installment option chosen on the main premium table.</summary>
    public string InstallmentType { get; set; } = "no-installment";
}

// ──────────────────────────────────────────────────────────────────────────────
// Per-location model  (parallel to EARLocationViewModel)
// CAR uses: Contract Price + Issure Material → Project Cost as the SI;
// rate table is two-tier (Min3Month + Add3Month) instead of EAR 1+10+24 months.
// ──────────────────────────────────────────────────────────────────────────────
public sealed class CARLocationViewModel
{
    public int    LocationNo   { get; set; }
    public string CompanyName  { get; set; } = "";   // selected company code / name for this location
    public string Occupancy    { get; set; } = "";   // risk description text
    public int DescriptionHeaderId { get; set; }
    public string RiskCode     { get; set; } = "";
    public int    StateId      { get; set; }
    public string StateName    { get; set; } = "";
    public int    DistrictId   { get; set; }
    public string DistrictName { get; set; } = "";
    public string EQZone       { get; set; } = "";
    public decimal LocationRate { get; set; }        // annual EQ rate
    public string ProjectName  { get; set; } = "";

    // ── Sum Insured (CAR = ContractPrice + IssueMaterial) ─────────────────────
    public decimal ContractPrice  { get; set; }
    public decimal IssueMaterial  { get; set; }
    public decimal TotalSI        { get; set; }   // = ContractPrice + IssueMaterial

    // ── CAR rate components (legacy: LblFirst3Month / LblAddFirst3Month) ──────
    /// <summary>Min-3-month base rate per mille (CAR_MinThreeM_Rate from SP_Get_CAR_Risk_Desc_Master_ByID)</summary>
    public decimal RateFMonth     { get; set; }   // first-3-month per-month rate
    /// <summary>First-3-month period amount (rateFMonth × 1, stored as LblFirst3MonthTotal)</summary>
    public decimal Pc10Months     { get; set; }   // reused field name to keep parity with EAR JSON shape

    /// <summary>Additional-month rate per mille (CAR_AddThreeM_Rate)</summary>
    public decimal RateTenMonth   { get; set; }   // additional-month per-month rate
    /// <summary>Additional months count (PolicyPeriod - 3)</summary>
    public decimal Pc24Months     { get; set; }   // additional-month count

    public decimal Rate24Month    { get; set; }   // = 0 for CAR (no 3rd tier), kept for JSON parity
    public decimal Discount       { get; set; }

    public bool    StfiChecked    { get; set; }
    public decimal StfiRate       { get; set; }   // project-period STFI rate per mille
    public bool    EqChecked      { get; set; }
    public decimal EqRate         { get; set; }   // project-period EQ rate per mille

    // NATCAT
    public decimal NatcatDiscount    { get; set; }
    public decimal NatcatDiscountAmt { get; set; }
    public decimal NatcatTotal       { get; set; }
    public decimal AfterNatcat       { get; set; }

    // Terrorism (CAR: slab-based on escalation total, identical to EAR)
    public decimal Escalation     { get; set; }
    public decimal EscalationAmt  { get; set; }
    public decimal EscalationTotal { get; set; }
    public bool    Terrorism500   { get; set; }
    public decimal TerrorismAmt   { get; set; }
    public decimal LongTermDiscount { get; set; }
    public decimal LongTermAmt    { get; set; }

    // ── Premium results ───────────────────────────────────────────────────────
    public decimal BasicPremium   { get; set; }
    public decimal TotalEARPremium { get; set; }
    public decimal StfiAmt        { get; set; }
    public decimal EqAmt          { get; set; }
    public decimal TotalPremium   { get; set; }
    public decimal GstAmt         { get; set; }
    public decimal FinalPremium   { get; set; }

    // Installments
    public string  InstallOption    { get; set; } = "no-installment";
    public int     NoOfInstallment  { get; set; } = 1;
    public decimal FirstInstallment  { get; set; }
    public decimal OtherInstallment  { get; set; }

    // Detail rows (SI breakdown, same as EAR DetailRows)
    public List<CARDetailRowViewModel> DetailRows { get; set; } = new();
}

public sealed class CARDetailRowViewModel
{
    public int     Sr       { get; set; }
    public string  Heading  { get; set; } = "";
    public decimal Amount   { get; set; }
    public string  Remarks  { get; set; } = "";
}

// ──────────────────────────────────────────────────────────────────────────────
// Addon / Clause (same shape as EAR)
// ──────────────────────────────────────────────────────────────────────────────
public sealed class CARAddonViewModel
{
    public long   AddonId    { get; set; }
    public string AddonName  { get; set; } = "";
    public bool   Checked    { get; set; }
    public string AddonValue { get; set; } = "";

    public string? DefaultValue { get; set; }
}

public sealed class CARClauseViewModel
{
    public long   ClauseId    { get; set; }
    public string ClauseName  { get; set; } = "";
    public bool   Checked     { get; set; }
    public string ClauseValue { get; set; } = "";

    public string? DefaultValue { get; set; }
}

// ──────────────────────────────────────────────────────────────────────────────
// API request / result shapes
// ──────────────────────────────────────────────────────────────────────────────
public sealed class CARLocationRequest
{
    public long                QuoteId     { get; set; }
    public long                QuotationId { get; set; }
    public CARLocationViewModel Location   { get; set; } = new();
}

public sealed class CARCalculationRequest
{
    public long                   QuoteId     { get; set; }
    public long                   QuotationId { get; set; }
    public int                    ProductId   { get; set; }
    public List<CARLocationViewModel> Locations { get; set; } = new();
}

public sealed class CARSaveResult
{
    public bool   Success      { get; set; }
    public long   QuoteId      { get; set; }
    public long   QuotationId  { get; set; }
    public string UniqueNumber { get; set; } = "";
    public string Message      { get; set; } = "";
}

// Rate result returned by /LocationRates – matches EARLocationRateResult shape
public sealed class CARLocationRateResult
{
    public string  Zone            { get; set; } = "";
    public decimal EqAnnualRate    { get; set; }
    public decimal RateFMonth      { get; set; }   // CAR_MinThreeM_Rate
    public decimal RateTenMonth    { get; set; }   // CAR_AddThreeM_Rate
    public decimal Rate24Month     { get; set; }   // = 0 for CAR
    public decimal Pc10Months      { get; set; }   // period-driven (PolicyPeriod - 3)
    public decimal Pc24Months      { get; set; }   // = 0 for CAR ≤12 months
    public decimal StfiAnnualRate  { get; set; }
    public decimal TerrorismRate   { get; set; }
    public string  RiskCode        { get; set; } = "";
}
