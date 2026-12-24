using System.ComponentModel.DataAnnotations;
namespace IAR.MVC10.Models.TanksIndustrial;

public class TanksIndustrialQuotationViewModel
{
    public long QuoteId { get; set; } public long QuotationId { get; set; }
    public int ProductId { get; set; } public string UniqueNumber { get; set; } = "";
    public string? Entity { get; set; }
    [Required] public string ClientType { get; set; } = "Corporate";
    [Required] public string InsuredName { get; set; } = "";
    public string EntityName { get; set; } = ""; public string EntityId { get; set; } = "";
    public string SelectedCompanyCodes { get; set; } = ""; public string ClientDob { get; set; } = "";
    public string InsuredAddress { get; set; } = ""; public string Mobile { get; set; } = ""; public string Email { get; set; } = "";
    public long ClientId { get; set; } public long GroupId { get; set; } public long PlantId { get; set; }
    public string PlantName { get; set; } = ""; public string Intermediary { get; set; } = ""; public string OtherDetail { get; set; } = "";
    public string Occupancy { get; set; } = ""; public long OccupancyId { get; set; }
    public string ExpiringInsurerDetails { get; set; } = ""; public string FinancierDetails { get; set; } = "";
    public string PreviousPolicyNumber { get; set; } = ""; public string PreviousPolicyDate { get; set; } = ""; public string PreviousPolicyExpiryDate { get; set; } = "";
    public string InceptionDate { get; set; } = DateTime.Today.ToString("yyyy-MM-dd"); public string ExpiryDate { get; set; } = DateTime.Today.AddDays(364).ToString("yyyy-MM-dd");
    public int ShortPeriodInsurance { get; set; } = 1; public int CountryId { get; set; } = 1; public int StateId { get; set; } public int DistrictId { get; set; }
    public string Zone { get; set; } = ""; public long InsuranceCompanyId { get; set; }
    public string BuildingDescription { get; set; } = ""; public decimal BuildingAmount { get; set; }
    public string PlantAndMachineryDescription { get; set; } = ""; public decimal PlantAndMachineryAmount { get; set; }
    public string StockAndProcessDescription { get; set; } = ""; public decimal StockAndProcessAmount { get; set; }
    public string FurnitureDescription { get; set; } = ""; public decimal FurnitureAmount { get; set; }
    public string OtherContentsDescription { get; set; } = ""; public decimal OtherContentsAmount { get; set; }
    public decimal TotalSumInsured { get; set; } public decimal BuildingRate { get => RiskRate; set => RiskRate=value; } public decimal TotalFirePremium { get => RiskPremium; set => RiskPremium=value; } public decimal OdDiscount { get => Discount; set => Discount=value; } public decimal DiscountAmount { get => DiscountPremium; set => DiscountPremium=value; } public decimal RateAfterDiscount { get => AfterDiscountRate; set => AfterDiscountRate=value; } public decimal PremiumAfterDiscount { get => AfterDiscountPremium; set => AfterDiscountPremium=value; } public decimal RiskRate { get; set; } public decimal RiskPremium { get; set; }
    public decimal Discount { get; set; } public decimal DiscountPremium { get; set; } public decimal AfterDiscountRate { get; set; } public decimal AfterDiscountPremium { get; set; }
    public bool Earthquake { get; set; } public decimal EarthquakeAmount { get; set; } public decimal EarthquakeRate { get; set; } public decimal EarthquakePremium { get; set; } public decimal EarthquakeDiscount { get; set; }
    public bool Stfi { get; set; } public decimal StfiAmount { get; set; } public decimal StfiRate { get; set; } public decimal StfiPremium { get; set; } public decimal StfiDiscount { get; set; }
    public bool Sfsp { get; set; } public decimal SfspAmount { get; set; } public decimal SfspRate { get; set; } public decimal SfspPremium { get; set; }
    public bool Flop { get; set; } public decimal Agp { get; set; } public string Process { get; set; } = "0"; public int Period { get; set; }
    public decimal FlopRate { get; set; } public decimal FlopPremium { get; set; } public decimal FlopServiceTax { get; set; } public decimal FlopGrossPremium { get; set; }
    public decimal NetPremium { get; set; } public decimal FloterRate { get; set; } public decimal FloterPremium { get; set; } public decimal KcLoadRate { get; set; } public decimal KcLoadPremium { get; set; }
    public decimal GrossPremium { get; set; } public decimal GrossNetPremium { get => GrossPremium; set => GrossPremium=value; } public decimal PremiumPayable { get => PayablePremium; set => PayablePremium=value; } public decimal ServiceTaxRate { get; set; } = 18m; public decimal ServiceTax { get; set; } public decimal PayablePremium { get; set; }
    public decimal ShortRatePremium { get; set; } public decimal ShortGstPremium { get; set; } public decimal ShortPremium { get; set; }
    public string ClausesCsv { get; set; } = ""; public string LocationFileName { get; set; } = ""; public string SumInsuredSlab { get; set; } = "";
    public string CoverageDetails { get; set; } = ""; public string ProposalPolicyInceptionDate { get; set; } = ""; public string ProposalPolicyExpiryDate { get; set; } = "";
    public string SubjectMatterInsured { get; set; } = ""; public string Coverage { get; set; } = ""; public string SpecialConditions { get; set; } = ""; public string Notes { get; set; } = ""; public string Hypothecation { get; set; } = "";
    
    public List<TanksIndustrialLocationViewModel> Locations { get; set; } = [];
    public List<TanksIndustrialClaimViewModel> Claims { get; set; } = [];
    public List<TanksIndustrialAddonViewModel> Addons { get; set; } = [];
    public List<TanksIndustrialDeductibleViewModel>? Deductibles { get; set; }
    public List<TanksIndustrialLookupItem> StandardClauses { get; set; } = [];
    public List<TanksIndustrialExtraDescriptionViewModel> ExtraDescriptions { get; set; } = [];
    public List<TanksIndustrialLookupItem> InsuranceCompanies { get; set; } = [];
    public List<TanksIndustrialLookupItem> Occupancies { get; set; } = [];
    public List<TanksIndustrialLookupItem> States { get; set; } = [];
}
public sealed class TanksIndustrialDeductibleViewModel
{
    public long DeductibleId { get; set; }
    public string Deductible { get; set; } = "";
    public string DeductibleValue { get; set; } = "";
}
public sealed class TanksIndustrialLocationViewModel : TanksIndustrialQuotationViewModel { public long LocationWiseId { get; set; } public int LocationNo { get; set; } public string Address { get; set; } = ""; public string ListedEntity { get; set; } = ""; public string CompanyCode { get; set; } = ""; }
public sealed class TanksIndustrialClaimViewModel { public long ClaimId { get; set; } public string CompanyName { get; set; } = ""; public string Year { get; set; } = ""; public string LineOfBusiness { get; set; } = ""; public decimal PremiumBeforeGst { get; set; } public decimal ClaimPaid { get; set; } public decimal ClaimOutstanding { get; set; } public decimal IncurredClaims { get; set; } public decimal ClaimsRatio { get; set; } public string Remarks { get; set; } = ""; }

public sealed class TanksIndustrialAddonViewModel
{
    public int AddonId { get; set; }
    public string AddonName { get; set; } = "";
    public string AddonType { get; set; } = "";
    public string Value { get; set; } = "";
    public decimal Rate { get; set; }
    public decimal Amount { get; set; }
    public bool Selected { get; set; }
}
public sealed class TanksIndustrialExtraDescriptionViewModel
{
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
}
public sealed class TanksIndustrialLookupItem
{
    public string Value { get; set; } = "";
    public string Text { get; set; } = "";
}

// ---- View_Tanks_Industrial_Detail.html : search filters (same shape as the Storage / Utilities list pages)
public sealed class TanksIndustrialListSearchModel
{
    public string SearchMode { get; set; } = "";
    public bool CombineFilters { get; set; }
    public int Month { get; set; }
    public int Year { get; set; } = DateTime.Today.Year;
    public string Name { get; set; } = "";
    public string GenerateDate { get; set; } = "";
    public int LocationId { get; set; }
}
