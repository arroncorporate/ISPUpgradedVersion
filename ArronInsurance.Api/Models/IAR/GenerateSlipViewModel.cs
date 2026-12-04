using System;
using System.Collections.Generic;

namespace IAR.MVC10.Models.IAR;

public sealed class GenerateSlipViewModel
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public string UniqueNumber { get; set; } = "";
    public int ProductId { get; set; }

    public string InsuredName { get; set; } = "";
    public string Address { get; set; } = "";
    public string Occupancy { get; set; } = "";
    public string PolicyType { get; set; } = "IAR / Mega policy";
    public string PolicyPeriod { get; set; } = "";
    public string SubjectMatter { get; set; } = "";
    public string Coverage { get; set; } = "";
    public string SumInsured { get; set; } = "";
    public string SpecialConditions { get; set; } = "";
    public string Notes { get; set; } = "";
    public string ErrorMessage { get; set; } = "";

    public List<LocationRowViewModel> Locations { get; set; } = new();
    public List<ClaimCompanyViewModel> ClaimCompanies { get; set; } = new();
    public List<AddonViewModel> Addons { get; set; } = new();
    public List<string> Clauses { get; set; } = new();
    public List<DeductibleViewModel> Deductibles { get; set; } = new();

    public decimal TotalBuilding { get; set; }
    public decimal TotalPlantAndMachinery { get; set; }
    public decimal TotalStock { get; set; }
    public decimal TotalFurniture { get; set; }
    public decimal TotalOther { get; set; }
    public decimal GrandTotal { get; set; }

    public bool HasClaims => ClaimCompanies.Count > 0;
    public bool HasAddons => Addons.Count > 0;
    public bool HasClauses => Clauses.Count > 0;
    public bool HasDeductibles => Deductibles.Count > 0;
    public bool HasSpecialConditions => !string.IsNullOrWhiteSpace(SpecialConditions);
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    public string MailTo { get; set; } = "";
    public string MailCC { get; set; } = "";
    public string MailSubject { get; set; } = "Industrial All Risk - Quotation";
    public string MailBody { get; set; } =
        "Dear Sir/Madam,\r\n\r\n" +
        "We request you to kindly provide your quotation for the captioned insurance based on the enclosed information and documents.\r\n\r\n" +
        "Kindly review the attached information and share your most competitive terms and conditions, including:\r\n\r\n" +
        "- Scope of coverage\r\n- Premium\r\n- Deductibles\r\n- Key terms, conditions, warranties, and exclusions\r\n\r\n" +
        "Should you require any additional information or clarification, please let us know.\r\n\r\n" +
        "We appreciate receiving your quotation at your earliest.";
}

public sealed class LocationRowViewModel
{
    public int SrNo { get; set; }
    public string CompanyName { get; set; } = "";
    public string Address { get; set; } = "";
    public decimal Building { get; set; }
    public decimal PlantAndMachinery { get; set; }
    public decimal Stock { get; set; }
    public decimal Furniture { get; set; }
    public decimal Other { get; set; }
    public decimal Total { get; set; }
}

public sealed class ClaimCompanyViewModel
{
    public string CompanyName { get; set; } = "";
    public List<ClaimRowViewModel> Rows { get; set; } = new();
}

public sealed class ClaimRowViewModel
{
    public string Year { get; set; } = "";
    public decimal Premium { get; set; }
    public decimal Incurred { get; set; }
    public decimal Ratio { get; set; }
    public bool IsTotal { get; set; }
}

public sealed class AddonViewModel
{
    public string AddonName { get; set; } = "";
    public string AddonValue { get; set; } = "";
}

public sealed class DeductibleViewModel
{
    public string Deductible { get; set; } = "";
    public string DeductibleValue { get; set; } = "";
}

public sealed class GenerateSlipMailRequest
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public int ProductId { get; set; }

    public string ProductCode { get; set; } = "IAR";

    public int Ins_CompanyId { get; set; }

    public string MailTo { get; set; } = "";
    public string MailCC { get; set; } = "";
    public string MailSubject { get; set; } = "";
    public string MailBody { get; set; } = "";

    public bool AttachExcel { get; set; } = true;
    public bool AttachPdf { get; set; } = true;
}
public sealed class GenerateSlipMailRequestOldhetal
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public int ProductId { get; set; }

    public string MailTo { get; set; } = "";
    public string MailCC { get; set; } = "";
    public string MailSubject { get; set; } = "";
    public string MailBody { get; set; } = "";
    public bool AttachExcel { get; set; } = true;
    public bool AttachPdf { get; set; } = true;
}
