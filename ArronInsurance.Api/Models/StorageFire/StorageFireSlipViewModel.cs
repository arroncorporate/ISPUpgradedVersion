using System.Collections.Generic;

namespace IAR.MVC10.Models.StorageFire;

/// <summary>
/// Read-only model used by the Storage Fire "Generate Slip" page and by the
/// Excel / Word / PDF / Send Mail exports. Mirrors IAR's GenerateSlipViewModel.
/// It is built from the existing StorageFireQuotationViewModel, so the save /
/// update / edit flow is not touched.
/// </summary>
public sealed class StorageFireSlipViewModel
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public int ProductId { get; set; }
    public string UniqueNumber { get; set; } = "";

    // RFQ - same fields as IAR (Unique Number, Insured, Address, Occupancy, Period, Subject Matter, Coverage)
    public string InsuredName { get; set; } = "";
    public string Address { get; set; } = "";
    public string Occupancy { get; set; } = "";
    public string PolicyPeriod { get; set; } = "";
    public string SubjectMatter { get; set; } = "";
    public string Coverage { get; set; } = "";
    public string SpecialConditions { get; set; } = "";
    public string Notes { get; set; } = "";
    public List<StorageFireSlipDeductible> Deductibles { get; set; } = new();

    public List<StorageFireSlipLocationRow> Locations { get; set; } = new();
    public List<StorageFireSlipClaimCompany> ClaimCompanies { get; set; } = new();
    public List<StorageFireSlipAddon> Addons { get; set; } = new();
    public List<string> Clauses { get; set; } = new();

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
    public bool HasSpecialConditions => !string.IsNullOrWhiteSpace(SpecialConditions);
    public bool HasDeductibles => Deductibles.Count > 0;
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);
}

public sealed class StorageFireSlipDeductible
{
    public string Deductible { get; set; } = "";
    public string DeductibleValue { get; set; } = "";
}

public sealed class StorageFireSlipLocationRow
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

public sealed class StorageFireSlipClaimCompany
{
    public string CompanyName { get; set; } = "";
    public List<StorageFireSlipClaimRow> Rows { get; set; } = new();
}

public sealed class StorageFireSlipClaimRow
{
    public string Year { get; set; } = "";
    public decimal Premium { get; set; }
    public decimal Incurred { get; set; }
    public decimal Ratio { get; set; }
    public bool IsTotal { get; set; }
}

public sealed class StorageFireSlipAddon
{
    public string AddonName { get; set; } = "";
    public string AddonValue { get; set; } = "";
}

/// <summary>Name lookups used to turn saved ids into display names.</summary>
public sealed class StorageFireSlipLookups
{
    public Dictionary<string, string> AddonNames { get; set; } = new(System.StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> ClauseNames { get; set; } = new(System.StringComparer.OrdinalIgnoreCase);
}

/// <summary>JSON body posted by GenerateSlip.js to /api/storage-fire/slip/SendMail.</summary>
public sealed class StorageFireSlipMailRequest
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
