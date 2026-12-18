using System.Collections.Generic;

namespace IAR.MVC10.Models.FireNonIndustrial;

/// <summary>
/// Read-only model used by the Fire Non-Industrial "Generate Slip" page and by the
/// Excel / Word / PDF / Send Mail exports. Built from the existing
/// FireNonIndustrialQuotationViewModel, so the save / update / edit flow is not touched.
/// </summary>
public sealed class FireNonIndustrialSlipViewModel
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public int ProductId { get; set; }
    public string UniqueNumber { get; set; } = "";

    // RFQ
    public string InsuredName { get; set; } = "";
    public string Address { get; set; } = "";
    public string Occupancy { get; set; } = "";
    public string PolicyPeriod { get; set; } = "";
    public string PreviousPolicyNumber { get; set; } = "";
    public string PreviousPolicyDate { get; set; } = "";
    public string SubjectMatter { get; set; } = "";
    public string Coverage { get; set; } = "";
    public string SpecialConditions { get; set; } = "";
    public string Notes { get; set; } = "";

    public List<FireNonIndustrialSlipLocationRow> Locations { get; set; } = new();
    public List<FireNonIndustrialSlipClaimCompany> ClaimCompanies { get; set; } = new();
    public List<FireNonIndustrialSlipAddon> Addons { get; set; } = new();
    public List<string> Clauses { get; set; } = new();
    public List<FireNonIndustrialSlipDeductible> Deductibles { get; set; } = new();
    public List<string> ExtraDescriptions { get; set; } = new();

    public decimal TotalBuilding { get; set; }
    public decimal TotalPlantAndMachinery { get; set; }
    public decimal TotalStock { get; set; }
    public decimal TotalFurniture { get; set; }
    public decimal TotalOtherContents { get; set; }
    public decimal TotalSumInsured { get; set; }
    public decimal TotalPremiumPayable { get; set; }

    public bool HasClaims => ClaimCompanies.Count > 0;
    public bool HasAddons => Addons.Count > 0;
    public bool HasClauses => Clauses.Count > 0;
    public bool HasDeductibles => Deductibles.Count > 0;
    public bool HasSpecialConditions => !string.IsNullOrWhiteSpace(SpecialConditions);
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);
}

public sealed class FireNonIndustrialSlipLocationRow
{
    public int SrNo { get; set; }
    public string CompanyName { get; set; } = "";
    public string Address { get; set; } = "";
    public decimal Building { get; set; }
    public decimal PlantAndMachinery { get; set; }
    public decimal Stock { get; set; }
    public decimal Furniture { get; set; }
    public decimal OtherContents { get; set; }
    public decimal TotalSumInsured { get; set; }
    public decimal PremiumPayable { get; set; }
}

public sealed class FireNonIndustrialSlipClaimCompany
{
    public string CompanyName { get; set; } = "";
    public List<FireNonIndustrialSlipClaimRow> Rows { get; set; } = new();
}

public sealed class FireNonIndustrialSlipClaimRow
{
    public string Year { get; set; } = "";
    public decimal Premium { get; set; }
    public decimal Incurred { get; set; }
    public decimal Ratio { get; set; }
    public bool IsTotal { get; set; }
}

public sealed class FireNonIndustrialSlipDeductible
{
    public string Deductible { get; set; } = "";
    public string DeductibleValue { get; set; } = "";
}

public sealed class FireNonIndustrialSlipAddon
{
    public string AddonName { get; set; } = "";
    public string AddonValue { get; set; } = "";
}

/// <summary>Name lookups used to turn saved ids into display names.</summary>
public sealed class FireNonIndustrialSlipLookups
{
    public Dictionary<string, string> AddonNames { get; set; } = new(System.StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> ClauseNames { get; set; } = new(System.StringComparer.OrdinalIgnoreCase);
}

/// <summary>JSON body posted by GenerateSlip.js to /api/fire-non-industrial/slip/SendMail.</summary>
public sealed class FireNonIndustrialSlipMailRequest
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public int ProductId { get; set; }
    public string To { get; set; } = "";
    public string Cc { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public bool AttachExcel { get; set; } = true;
    public bool AttachPdf { get; set; } = true;
}
