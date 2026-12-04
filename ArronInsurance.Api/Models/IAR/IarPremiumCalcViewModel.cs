using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace IAR.MVC10.Models.IAR;

public sealed class IarPremiumCalcViewModel
{
    public long QuotationId { get; set; }
    public long QuoteId { get; set; }
    public string UniqueNumber { get; set; } = "";
    public int ProductId { get; set; }

    public string EntityId { get; set; } = "0";
    public string EntityName { get; set; } = "";
    public List<string> CompanyCodes { get; set; } = [];
    public string InsuredName { get; set; } = "";
    public string InsuredAddress { get; set; } = "";

    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required, RegularExpression(@"^[6-9][0-9]{9}$")]
    public string Mobile { get; set; } = "";

    public string GroupName { get; set; } = "";

    public string PolicyNumber { get; set; } = "";
    public string InsuranceCompanyId { get; set; } = "0";
    public string PolicyType { get; set; } = "IAR/ Mega policy";

    public string InceptionDate { get; set; } = "";
    public string ExpiryDate { get; set; } = "";
    public string ProposalInception { get; set; } = "";
    public string ProposalExpiry { get; set; } = "";

    [Required]
    public string SubjectMatter { get; set; } = "";

    [Required]
    public string Coverage { get; set; } = "";

    public bool Slab1 { get; set; }
    public bool Slab2 { get; set; }
    public bool Slab3 { get; set; }
    public bool Slab4 { get; set; }

    public string SumInsuredSlab { get; set; } = "";
    public string CoverageDetails { get; set; } = "";

    public decimal FireRate { get; set; }
    public decimal TotalSumInsured { get; set; }
    public decimal TotalFirePremium { get; set; }

    public decimal OdDiscount { get; set; }
    public decimal DiscountPremium { get; set; }
    public decimal RateAfterDiscount { get; set; }
    public decimal PremiumAfterDiscount { get; set; }

    public bool Earthquake { get; set; } = true;
    public decimal EqAmount { get; set; }
    public decimal EqDiscount { get; set; }
    public decimal EqRate { get; set; }
    public decimal EqPremium { get; set; }

    public bool Stfi { get; set; } = true;
    public decimal StfiAmount { get; set; }
    public decimal StfiDiscount { get; set; }
    public decimal StfiRate { get; set; }
    public decimal StfiPremium { get; set; }

    public bool Mbp { get; set; } = true;
    public decimal MbAmount { get; set; }
    public decimal MbRate { get; set; }
    public decimal MbPremium { get; set; }

    public bool Mbd { get; set; } = true;
    public decimal MbdAmount { get; set; }
    public decimal MbdDiscount { get; set; }
    public decimal MbdRate { get; set; }
    public decimal MbdPremium { get; set; }

    public bool Flop { get; set; } = true;
    public decimal FlopAmount { get; set; }
    public decimal FlopRate { get; set; }
    public decimal FlopPremium { get; set; }

    public bool Mlop { get; set; } = true;
    public decimal MlopAmount { get; set; }
    public decimal MlopDiscount { get; set; }
    public decimal MlopRate { get; set; }
    public decimal MlopPremium { get; set; }

    public List<IarAddonViewModel> Addons { get; set; } = [];
    public List<IarClauseViewModel> StandardClauses { get; set; } = [];
    public List<IarClauseViewModel> AdditionalClauses { get; set; } = [];
    public List<string> SelectedClauseIds { get; set; } = [];

    // Deductibles (table Fire_Deductible_Data). null = "not posted" so a save
    // that does not carry deductibles never wipes the saved rows.
    public List<IarDeductibleViewModel>? Deductibles { get; set; }

    public string SpecialConditions { get; set; } = "";
    public string Notes { get; set; } = "";

    public decimal TotalAddons { get; set; }
    public decimal NetPremium { get; set; }
    public bool KCLoadPremium { get; set; }
    public decimal KCLoadAmount { get; set; }
    public decimal ServiceTaxRate { get; set; }
    public decimal ServiceTax { get; set; }
    public decimal PremiumPayable { get; set; }

    public List<IarLocationViewModel> Locations { get; set; } = [];

    // Lookups
    public List<SelectListItem> Entities { get; set; } = [];
    public List<SelectListItem> CompanyCodesOptions { get; set; } = [];
    public List<SelectListItem> InsuranceCompanies { get; set; } = [];
    public List<SelectListItem> Occupancies { get; set; } = [];
    public List<SelectListItem> Countries { get; set; } = [];
    public List<SelectListItem> States { get; set; } = [];
    public List<SelectListItem> Districts { get; set; } = [];

    // Claim experience
    public List<IarClaimExperienceViewModel> Claims { get; set; } = [];
    public List<string> ClaimYears { get; set; } = [];
}

public sealed class IarAddonViewModel
{
    public long AddonId { get; set; }
    public string AddonName { get; set; } = "";
    public long AddonType { get; set; }
    public decimal Rate { get; set; }
    public string Sign { get; set; } = "%";
    public decimal Premium { get; set; }
    public string? Amount { get; set; }
    public bool Selected { get; set; }
}

public sealed class IarDeductibleViewModel
{
    public long DeductibleId { get; set; }
    public string Deductible { get; set; } = "";
    public string DeductibleValue { get; set; } = "";
}

public sealed class IarClauseViewModel
{
    public long ClauseId { get; set; }
    public string ClauseName { get; set; } = "";
    public long AddonId { get; set; }
    public bool Selected { get; set; }
}

public sealed class IarClaimExperienceViewModel
{
    public long IAR_Claim_Exp_Id { get; set; }

    public string CompanyName { get; set; } = "";
    public string Year { get; set; } = "";
    public string LineOfBusiness { get; set; } = "";

    public decimal Premium_bef_GST { get; set; }
    public decimal ClaimPaid { get; set; }
    public decimal ClaimOutstanding { get; set; }
    public decimal Incurred_Claims { get; set; }
    public decimal Claims_Ratio { get; set; }

    public string Remarks { get; set; } = "";
}

// EF/database entity. Keep this separate from the MVC claim DTO above.
public class IARClaimExp
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long IAR_Claim_Exp_Id { get; set; }

    public long? QuotationId { get; set; }
    public long? QuoteId { get; set; }

    [StringLength(500)]
    public string? Company_Name { get; set; }

    [StringLength(200)]
    public string? Year { get; set; }

    public string? Line_of_Business { get; set; }

    [Column(TypeName = "decimal(18,6)")]
    public decimal? Premium_bef_GST { get; set; }

    [Column(TypeName = "decimal(18,6)")]
    public decimal? Claim_Paid { get; set; }

    [Column(TypeName = "decimal(18,6)")]
    public decimal? Claim_Outstanding { get; set; }

    [Column(TypeName = "decimal(18,6)")]
    public decimal? Incurred_Claims { get; set; }

    [Column(TypeName = "decimal(18,6)")]
    public decimal? Claims_Ratio { get; set; }

    public string? Remarks { get; set; }
}

public sealed class IarLocationViewModel
{
    public int LocationNo { get; set; }
    public string LocationName { get; set; } = "";
    public string InsuredName { get; set; } = "";
    public string Address { get; set; } = "";

    public string OccupancyId { get; set; } = "";
    public string Occupancy { get; set; } = "";
    public string Country { get; set; } = "1";
    public string State { get; set; } = "";
    public string District { get; set; } = "";
    public string EQZone { get; set; } = "";

    public string BuildingDescription { get; set; } = "";
    public decimal BuildingAmount { get; set; }

    public string PnMDescription { get; set; } = "";
    public decimal PnMAmount { get; set; }

    public string FFFDescription { get; set; } = "";
    public decimal FFFAmount { get; set; }

    public string StockDescription { get; set; } = "";
    public decimal StockAmount { get; set; }

    public string OtherDescription { get; set; } = "";
    public decimal OtherAmount { get; set; }

    public string MBDDescription { get; set; } = "";
    public decimal MBDAmount { get; set; }

    public string FLOPDescription { get; set; } = "";
    public decimal FLOPAmount { get; set; }

    public string MLOPDescription { get; set; } = "";
    public decimal MLOPAmount { get; set; }

    public decimal FireRate { get; set; }
    public decimal FirePremium { get; set; }

    public decimal EqRate { get; set; }
    public decimal EqPremium { get; set; }

    public decimal StfiRate { get; set; }
    public decimal StfiPremium { get; set; }

    public decimal MbdRate { get; set; }
    public decimal MbdPremium { get; set; }

    public decimal FlopRate { get; set; }
    public decimal FlopPremium { get; set; }

    public decimal MlopRate { get; set; }
    public decimal MlopPremium { get; set; }

    public decimal NetPremium { get; set; }

    public decimal OdDiscount { get; set; }
    public decimal EqDiscount { get; set; }
    public decimal StfiDiscount { get; set; }
    public decimal MbdDiscount { get; set; }
    public decimal MlopDiscount { get; set; }

    public bool EqChecked { get; set; } = true;
    public bool StfiChecked { get; set; } = true;
    public bool MbdChecked { get; set; } = true;
    public bool FlopChecked { get; set; } = true;
    public bool MlopChecked { get; set; } = true;

    public decimal TotalSumInsured =>
        BuildingAmount + PnMAmount + FFFAmount + StockAmount +
        OtherAmount + MBDAmount + FLOPAmount + MLOPAmount;
}
