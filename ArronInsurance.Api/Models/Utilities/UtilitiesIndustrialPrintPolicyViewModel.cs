namespace IAR.MVC10.Models.Utilities;

public sealed class UtilitiesIndustrialPrintPolicyViewModel
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public int ProductId { get; set; }
    public string UniqueNumber { get; set; } = "";
    public string ProductName { get; set; } = "Utilities - Industrial";
    public string InsuredName { get; set; } = "";
    public string InsuredAddress { get; set; } = "";
    public string GstNumber { get; set; } = "";
    public string PolicyPeriod { get; set; } = "";
    public string Occupancy { get; set; } = "";
    public string PreviousPolicyNumber { get; set; } = "";
    public string PreviousPolicyDate { get; set; } = "";
    public string LocationAddress { get; set; } = "";
    public string OtherDetails { get; set; } = "";
    public string SubjectMatterInsured { get; set; } = "";
    public string Coverage { get; set; } = "";
    public string SpecialConditions { get; set; } = "";
    public string Notes { get; set; } = "";
    public decimal TotalSumInsured { get; set; }
    public decimal BuildingAmount { get; set; }
    public string BuildingDescription { get; set; } = "";
    // Fire Industrial-only sum-insured categories. Utilities leaves these at zero.
    public decimal PlantAndMachineryAmount { get; set; }
    public string PlantAndMachineryDescription { get; set; } = "";
    public decimal StockAndProcessAmount { get; set; }
    public string StockAndProcessDescription { get; set; } = "";
    public decimal FurnitureAmount { get; set; }
    public string FurnitureDescription { get; set; } = "";
    public decimal OtherContentsAmount { get; set; }
    public string OtherContentsDescription { get; set; } = "";
    public decimal BasicPremium { get; set; }
    public decimal EarthquakePremium { get; set; }
    public decimal StfiPremium { get; set; }
    public decimal FlopPremium { get; set; }
    public decimal NetPremium { get; set; }
    public decimal GrossPremium { get; set; }
    public decimal GstRate { get; set; } = 18m;
    public decimal GstAmount { get; set; }
    public decimal PayablePremium { get; set; }
    public string ErrorMessage { get; set; } = "";
    public List<Dictionary<string, object?>> ClientDetails { get; set; } = [];
    public List<Dictionary<string, object?>> Locations { get; set; } = [];
    public List<UtilitiesPrintPolicyAddonViewModel> Addons { get; set; } = [];
    public List<UtilitiesPrintPolicyClaimCompanyViewModel> ClaimCompanies { get; set; } = [];
    public bool HasClaims => ClaimCompanies.Count > 0;
    public List<string> ExtraDescriptions { get; set; } = new();
    public List<UtilitiesPrintPolicyLineViewModel> Clauses { get; set; } = [];
    // Fire Industrial deductibles (table Fire_Deductible_Data). Empty for Utilities.
    public List<UtilitiesPrintPolicyDeductibleViewModel> Deductibles { get; set; } = new();
    public bool HasDeductibles => Deductibles.Count > 0;
}

public sealed class UtilitiesPrintPolicyAddonViewModel
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class UtilitiesPrintPolicyLineViewModel
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class UtilitiesPrintPolicyDeductibleViewModel
{
    public string Deductible { get; set; } = "";
    public string DeductibleValue { get; set; } = "";
}

public sealed class UtilitiesPrintPolicyClaimCompanyViewModel
{
    public string CompanyName { get; set; } = "";
    public List<UtilitiesPrintPolicyClaimRowViewModel> Rows { get; set; } = new();
}

public sealed class UtilitiesPrintPolicyClaimRowViewModel
{
    public string Year { get; set; } = "";
    public decimal Premium { get; set; }
    public decimal ClaimPaid { get; set; }
    public decimal ClaimOutstanding { get; set; }
    public decimal Incurred { get; set; }
    public decimal Ratio { get; set; }
    public string Remarks { get; set; } = "";
    public bool IsTotal { get; set; }
}
