using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;

namespace IAR.MVC10.Models.Utilities;

public sealed class UtilitiesIndustrialPremiumCalcViewModel
{
    public long QuotationId { get; set; }
    public long QuoteId { get; set; }
    public int ProductId { get; set; }
    public string UniqueNumber { get; set; } = "";
    public string QuoteStatus { get; set; } = "Draft";

    // ---- Client information (Entity -> Company code -> Insured name) ----
    [Required] public string ClientType { get; set; } = "Corporate";
    [Required] public string InsuredName { get; set; } = "";
    public string EntityName { get; set; } = "";
    public string EntityId { get; set; } = "";
    /// <summary>Comma separated company-code option values selected for the entity.</summary>
    public string SelectedCompanyCodes { get; set; } = "";
    public string ClientDob { get; set; } = "";
    public string InsuredAddress { get; set; } = "";
    public string Mobile { get; set; } = "";
    public string Email { get; set; } = "";
    public long ClientId { get; set; }
    public long GroupId { get; set; }
    public long PlantId { get; set; }
    public string PlantName { get; set; } = "";
    public string Intermediary { get; set; } = "";
    public string OtherDetail { get; set; } = "";

    // ---- Header values derived from the first location (needed by the quotation master SP) ----
    public string Occupancy { get; set; } = "";
    public long BuildingTypeId { get; set; }
    public string PreviousPolicyNumber { get; set; } = "";
    public string PreviousPolicyDate { get; set; } = "";
    public string PreviousPolicyExpiryDate { get; set; } = "";
    public string InceptionDate { get; set; } = DateTime.Today.ToString("yyyy-MM-dd");
    public string ExpiryDate { get; set; } = DateTime.Today.AddDays(364).ToString("yyyy-MM-dd");
    public int ShortPeriodInsurance { get; set; } = 1;
    public int CountryId { get; set; } = 1;
    public int StateId { get; set; }
    public int DistrictId { get; set; }
    public string Zone { get; set; } = "";
    public long InsuranceCompanyId { get; set; }
    public string BuildingDescription { get; set; } = "";
    public decimal BuildingAmount { get; set; }
    public string OtherContentsDescription { get; set; } = "";
    public decimal OtherContentsAmount { get; set; }
    public decimal TotalSumInsured { get; set; }
    public decimal BuildingRate { get; set; }
    public decimal TotalFirePremium { get; set; }
    public decimal OdDiscount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal RateAfterDiscount { get; set; }
    public decimal PremiumAfterDiscount { get; set; }

    public bool Earthquake { get; set; } = true;
    public decimal EarthquakeAmount { get; set; }
    public decimal EarthquakeRate { get; set; }
    public decimal EarthquakePremium { get; set; }
    public decimal EarthquakeDiscount { get; set; }
    public bool Stfi { get; set; } = true;
    public decimal StfiAmount { get; set; }
    public decimal StfiRate { get; set; }
    public decimal StfiPremium { get; set; }
    public decimal StfiDiscount { get; set; }

    public bool Flop { get; set; }
    public decimal Agp { get; set; }
    public string Process { get; set; } = "0";
    public int Period { get; set; }
    public decimal FlopRate { get; set; }
    public decimal FlopPremium { get; set; }
    public decimal FlopServiceTax { get; set; }
    public decimal FlopGrossPremium { get; set; }

    public decimal NetPremium { get; set; }
    public decimal FloterRate { get; set; } = 10m;
    public decimal FloterPremium { get; set; }
    public decimal KcLoadRate { get; set; } = 4m;
    public decimal KcLoadPremium { get; set; }
    public decimal GrossNetPremium { get; set; }
    public decimal ServiceTaxRate { get; set; } = 18m;
    public decimal ServiceTax { get; set; }
    public decimal PremiumPayable { get; set; }
    public decimal ShortRatePremium { get; set; }
    public decimal ShortGstPremium { get; set; }
    public decimal ShortPremium { get; set; }

    // ---- Proposal ----
    /// <summary>Not stored by the existing quotation SPs; bound so the form round-trips without error.</summary>
    public string SubjectMatterInsured { get; set; } = "";
    public string SumInsuredSlab { get; set; } = "";
    public string CoverageDetails { get; set; } = "";

    // ---- Proposal details saved by quotation stored procedures ----

    public string ProposalPolicyInceptionDate { get; set; } = "";

    public string ProposalPolicyExpiryDate { get; set; } = "";

    public string Coverage { get; set; } = "";

    public string SpecialConditions { get; set; } = "";

    public string Notes { get; set; } = "";
    public string Hypothecation { get; set; } = "";
    public string ClausesCsv { get; set; } = "";
    public bool IsFloterPremium { get; set; }
    public string LocationFileName { get; set; } = "";


    public List<UtilitiesExtraDescriptionViewModel> ExtraDescriptions { get; set; } = [];
    public List<UtilitiesAddonViewModel> Addons { get; set; } = [];
    /// <summary>Null = not posted, so saved rows are left untouched.</summary>
    public List<UtilitiesDeductibleViewModel>? Deductibles { get; set; }
    public List<UtilitiesClaimExperienceViewModel> Claims { get; set; } = [];
    public List<UtilitiesInsuredLocationViewModel> Locations { get; set; } = [];
    /// <summary>Financial-year labels offered in the claim form, e.g. 2021-2022 ... 2025-2026.</summary>
    public List<string> ClaimYears { get; set; } = [];

    public List<SelectListItem> Entities { get; set; } = [];
    public List<SelectListItem> InsuranceCompanies { get; set; } = [];
    public List<SelectListItem> Occupancies { get; set; } = [];
    public List<SelectListItem> BuildingTypes { get; set; } = [];
    public List<SelectListItem> Countries { get; set; } = [];
    public List<SelectListItem> States { get; set; } = [];
    public List<SelectListItem> Districts { get; set; } = [];
    public List<SelectListItem> Intermediaries { get; set; } = [];
    public List<SelectListItem> StandardClauses { get; set; } = [];
}

public sealed class UtilitiesExtraDescriptionViewModel
{
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
}

public sealed class UtilitiesDeductibleViewModel
{
    public long DeductibleId { get; set; }
    public string Deductible { get; set; } = "";
    public string DeductibleValue { get; set; } = "";
}

public sealed class UtilitiesAddonViewModel
{
    public long AddonId { get; set; }
    public string AddonName { get; set; } = "";
    public bool Selected { get; set; }
    public decimal Amount { get; set; }
    /// <summary>Free-text value typed against the add-on (e.g. "Covered", "10% of SI"). Numeric text also drives Amount.</summary>
    public string Value { get; set; } = "";
    public decimal Rate { get; set; }
    public string Sign { get; set; } = "%";
    public decimal Premium { get; set; }
}

/// <summary>One row of [Utilities_Claim_Exp]: one company + line of business + year.</summary>
public sealed class UtilitiesClaimExperienceViewModel
{
    public long ClaimId { get; set; }                 // Utilities_Claim_Exp_Id
    public string CompanyName { get; set; } = "";     // Company_Name
    public string Year { get; set; } = "";            // Year
    public string LineOfBusiness { get; set; } = "";  // Line_of_Business
    public decimal PremiumBeforeGst { get; set; }     // Premium_bef_GST
    public decimal ClaimPaid { get; set; }            // Claim_Paid
    public decimal ClaimOutstanding { get; set; }     // Claim_Outstanding
    public decimal IncurredClaims { get; set; }       // Incurred_Claims
    public decimal ClaimsRatio { get; set; }          // Claims_Ratio
    public string Remarks { get; set; } = "";         // Remarks
}

/// <summary>One row of [Utilities_Industrial_Insured_Details_Location_Wise].</summary>
public sealed class UtilitiesInsuredLocationViewModel
{
    public long LocationId { get; set; }              // util_Location_Wise_ID
    public int LocationNo { get; set; }               // util_Location
    public string InsuredName { get; set; } = "";     // util_Insured_Name (company name picked in the form)
    public long OccupancyId { get; set; }             // util_OccupancyId
    public string Occupancy { get; set; } = "";       // util_Occupancy
    public int CountryId { get; set; } = 1;           // util_Country
    public int StateId { get; set; }                  // util_State
    public string StateName { get; set; } = "";       // display only
    public int DistrictId { get; set; }               // util_City
    public string DistrictName { get; set; } = "";    // display only
    public string Zone { get; set; } = "";            // util_Zone

    public string BuildingDescription { get; set; } = "";
    public decimal BuildingAmount { get; set; }
    public string OtherContentsDescription { get; set; } = "";
    public decimal OtherContentsAmount { get; set; }
    public decimal TotalSumInsured { get; set; }

    public decimal RiskRate { get; set; }             // util_Risk_rate
    public decimal RiskPremium { get; set; }          // util_Risk_premium
    public decimal Discount { get; set; }             // util_Discount (%)
    public decimal DiscountPremium { get; set; }      // util_Discount_premium
    public decimal AfterDiscountRate { get; set; }    // util_AfterDiscount_rate
    public decimal AfterDiscountPremium { get; set; } // util_AfterDiscount_premium

    public bool Earthquake { get; set; } = true;
    public decimal EarthquakeAmount { get; set; }
    public decimal EarthquakeRate { get; set; }
    public decimal EarthquakeDiscount { get; set; }
    public decimal EarthquakePremium { get; set; }

    public bool Stfi { get; set; } = true;
    public decimal StfiAmount { get; set; }
    public decimal StfiRate { get; set; }
    public decimal StfiDiscount { get; set; }
    public decimal StfiPremium { get; set; }

    public bool Flop { get; set; }
    public decimal Agp { get; set; }
    public string Process { get; set; } = "0";
    public int Period { get; set; }
    public decimal FlopRate { get; set; }
    public decimal FlopPremium { get; set; }
    public decimal FlopServiceTax { get; set; }
    public decimal FlopGrossPremium { get; set; }

    public decimal NetPremium { get; set; }
    public decimal FloterRate { get; set; }
    public decimal FloterPremium { get; set; }
    public decimal KcLoadRate { get; set; }
    public decimal KcLoadPremium { get; set; }
    public decimal GrossPremium { get; set; }
    public decimal ServiceTaxRate { get; set; }
    public decimal ServiceTax { get; set; }
    public decimal PayablePremium { get; set; }
}

public sealed record UtilitiesLookupItem(string Value, string Text);
