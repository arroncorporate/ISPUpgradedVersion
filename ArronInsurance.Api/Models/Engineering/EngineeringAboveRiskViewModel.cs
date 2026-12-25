using Microsoft.AspNetCore.Mvc.Rendering;

namespace IAR.MVC10.Models.Engineering;

public sealed class EngineeringAboveRiskViewModel
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public string UniqueNumber { get; set; } = "";
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "Engineering Risk Calculation Master";

    public string ClientType { get; set; } = "Individual";
    public int EntityId { get; set; }
    public string EntityName { get; set; } = "";
    public List<SelectListItem> Entities { get; set; } = new();
    public List<SelectListItem> CompanyCodes { get; set; } = new();
    public List<string> SelectedCompanyCodes { get; set; } = new();

    public string InsuredName { get; set; } = "";
    public string Address { get; set; } = "";
    public string MobileNo { get; set; } = "";
    public string EmailId { get; set; } = "";
    public string Intermediate { get; set; } = "";
    public List<SelectListItem> Intermediaries { get; set; } = new();
    public int InsuranceCompanyId { get; set; }
    public List<SelectListItem> InsuranceCompanies { get; set; } = new();
    public List<SelectListItem> Occupancies { get; set; } = new();
    public string OtherDetail { get; set; } = "";

    public int PolicyPeriod { get; set; } = 12;
    public DateTime? ProjectStartDate { get; set; }
    public DateTime? ProjectEndDate { get; set; }
    public DateTime? PolicyStartDate { get; set; }
    public DateTime? PolicyEndDate { get; set; }
    public string ProjectDescription { get; set; } = "";
    public string ProjectName { get; set; } = "";
    // Hypothecation entries joined with '|' (page sends/reads it in this form)
    public string Hypothecation { get; set; } = "";

    // Separate Coverage field (independent of Add-on Covers)
    public string Coverage { get; set; } = "";
    public List<EARLocationViewModel> Locations { get; set; } = new();
    public List<SelectListItem> States { get; set; } = new();

    public decimal TotalSumInsured => Locations.Sum(x => x.TotalSI);
    public decimal BasicPremium => Locations.Sum(x => x.BasicPremium);
    public decimal STFIPremium => Locations.Sum(x => x.StfiAmt);
    public decimal EQPremium => Locations.Sum(x => x.EqAmt);
    public decimal NatcatDiscountAmount => Locations.Sum(x => x.NatcatDiscountAmt);
    public decimal TerrorismPremium => Locations.Sum(x => x.TerrorismAmt);
    public decimal PremiumBeforeGST => Locations.Sum(x => x.TotalPremium);
    public decimal GstRate { get; set; } = 18m;
    public decimal GstAmount => Locations.Sum(x => x.GstAmt);
    public decimal FinalPremium => Locations.Sum(x => x.FinalPremium);

    public List<EarClauseViewModel> Clauses { get; set; } = new();
    public List<EarAddonViewModel> Addons { get; set; } = new();
    public List<EarZoneViewModel> Zones { get; set; } = new();
    public List<string> Deductibles { get; set; } = new();
    public List<string> SpecialConditions { get; set; } = new();
    public List<string> Exclusions { get; set; } = new();
    public string Notes { get; set; } = "";
}

public sealed class EarAddonViewModel
{
    public long AddonId { get; set; }

    public string AddonName { get; set; } = "";

    public bool Checked { get; set; }

    public string AddonValue { get; set; } = "";
}

public sealed class EarClauseViewModel
{
    public long ClauseId { get; set; }

    public string ClauseName { get; set; } = "";

    public bool Checked { get; set; }

    public string ClauseValue { get; set; } = "";
}
public sealed class EarZoneViewModel
{
    public int StateId { get; set; }
    public int DistrictId { get; set; }
    public string Zone { get; set; } = "";
    public decimal Rate { get; set; }
}

public sealed class EARLocationViewModel
{
    public int LocationNo { get; set; }
    public string CompanyName { get; set; } = "";
    public string Occupancy { get; set; } = "";
    public string RiskCode { get; set; } = "";
    public string StateName { get; set; } = "";
    public string DistrictName { get; set; } = "";
    public int StateId { get; set; }
    public int DistrictId { get; set; }
    public string EQZone { get; set; } = "";
    public decimal LocationRate { get; set; }
    public string ProjectName { get; set; } = "";
    public decimal TotalSI { get; set; }

    public decimal RateFMonth { get; set; }
    public decimal Pc10Months { get; set; }
    public decimal RateTenMonth { get; set; }
    public decimal Pc24Months { get; set; }
    public decimal Rate24Month { get; set; }
    public decimal Discount { get; set; }
    public bool StfiChecked { get; set; }
    public decimal StfiRate { get; set; }
    public bool EqChecked { get; set; }
    public decimal EqRate { get; set; }
    public decimal NatcatDiscount { get; set; }
    public decimal Escalation { get; set; }
    public bool Terrorism500 { get; set; }
    public decimal LongTermDiscount { get; set; }
    public string InstallOption { get; set; } = "no-installment";

    public decimal BasicRate { get; set; }
    public decimal RateAfterDiscount { get; set; }
    public decimal BasicPremium { get; set; }
    public decimal TotalEARPremium { get; set; }
    public decimal StfiAmt { get; set; }
    public decimal EqAmt { get; set; }
    public decimal NatcatTotal { get; set; }
    public decimal NatcatDiscountAmt { get; set; }
    public decimal AfterNatcat { get; set; }
    public decimal EscalationAmt { get; set; }
    public decimal EscalationTotal { get; set; }
    public decimal TerrorismAmt { get; set; }
    public decimal LongTermAmt { get; set; }
    public decimal TotalPremium { get; set; }
    public decimal GstAmt { get; set; }
    public decimal FinalPremium { get; set; }
    public int NoOfInstallment { get; set; }
    public decimal FirstInstallment { get; set; }
    public decimal OtherInstallment { get; set; }

    public List<EARDetailRowViewModel> DetailRows { get; set; } = new();
}

public sealed class EARDetailRowViewModel
{
    public int Sr { get; set; }
    public string Heading { get; set; } = "";
    public decimal Amount { get; set; }
    public string Remarks { get; set; } = "";
}

public sealed class EARLocationRequest
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public EARLocationViewModel Location { get; set; } = new();
}

public sealed class EARCalculationRequest
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public int ProductId { get; set; }
    public List<EARLocationViewModel> Locations { get; set; } = new();
}
