using System;
using System.Collections.Generic;
using System.Globalization;

namespace ArronInsurance.Api.Models.Engineering;

public sealed class EngineeringAboveGenerateSlipViewModel
{
    public long QuoteId { get; init; }
    public long QuotationId { get; init; }
    public string UniqueNumber { get; init; } = "";
    public int ProductId { get; init; }

    public string InsuredName { get; set; } = "";
    public string Address { get; set; } = "";
    public string PolicyType { get; set; } = "Engineering / Erection All Risk (EAR)";
    public string Occupancy { get; set; } = "";
    public string PolicyPeriod { get; set; } = "";
    public string ProjectPeriod { get; set; } = "";
    public string ProjectDescription { get; set; } = "";
    public decimal ProjectCost { get; set; }

    public string Coverage { get; set; } = "";

    public string Notes { get; set; } = "";
    public string ErrorMessage { get; set; } = "";
    public string MailError { get; set; } = "";
    public string MailTo { get; set; } = "";
    public string MailCC { get; set; } = "";
    public string MailSubject { get; set; } = "Engineering / Erection All Risk (EAR) - Quotation";
    public string MailBody { get; set; } = "Dear Sir/Madam,\r\n\r\nWe request you to kindly provide your quotation for the captioned insurance based on the enclosed information and documents.\r\n\r\nKindly review the attached information and share your most competitive terms and conditions, including:\r\n\r\n- Scope of coverage\r\n- Premium\r\n- Deductibles\r\n- Key terms, conditions, warranties, and exclusions\r\n\r\nShould you require any additional information or clarification, please let us know.\r\n\r\nWe appreciate receiving your quotation at your earliest.";

    public List<EngineeringAboveGenerateSlipLocation> Locations { get; set; } = new();
    public List<EngineeringAboveProjectGroup> Projects { get; set; } = new();
    public List<EngineeringAboveGenerateSlipAddon> Addons { get; set; } = new();
    public List<EngineeringAboveGenerateSlipClause> Clauses { get; set; } = new();
    public List<string> SpecialConditions { get; set; } = new();
    public List<string> Exclusions { get; set; } = new();
    public List<EngineeringAboveGenerateSlipDeductible> Deductibles { get; set; } = new();

    public decimal TotalSI => Sum(x => x.TotalSI);
    public decimal TotalFinalPremium => Sum(x => x.FinalPremium);
    public decimal TotalBasicPremium => Sum(x => x.BasicPremium);
    public decimal TotalSTFI => Sum(x => x.StfiAmt);
    public decimal TotalEQ => Sum(x => x.EqAmt);
    public decimal TotalNatCat => TotalBasicPremium + TotalSTFI + TotalEQ;
    public decimal TotalTerrorism => Sum(x => x.TerrorismAmt);
    public decimal TotalPremiumBeforeGST => Sum(x => x.TotalPremium);
    public decimal TotalGST => Sum(x => x.GstAmt);
    public decimal GrandTotal => TotalFinalPremium;

    public string TotalSIDisplay => TotalSI.ToString("N2", new CultureInfo("hi-IN"));
    public string TotalFinalPremiumDisplay => TotalFinalPremium.ToString("N2", new CultureInfo("hi-IN"));

    private decimal Sum(Func<EngineeringAboveGenerateSlipLocation, decimal> selector)
    {
        decimal total = 0m;
        foreach (var location in Locations) total += selector(location);
        return total;
    }
}

public sealed class EngineeringAboveGenerateSlipLocation
{
    public int LocationNo { get; set; }
    public string CompanyName { get; set; } = "";
    public string Occupancy { get; set; } = "";
    public int StateId { get; set; }
    public string StateName { get; set; } = "";
    public string EQZone { get; set; } = "";
    public decimal TotalSI { get; set; }
    public decimal FinalPremium { get; set; }
    public decimal BasicPremium { get; set; }
    public decimal StfiAmt { get; set; }
    public decimal EqAmt { get; set; }
    public decimal TerrorismAmt { get; set; }
    public decimal TotalPremium { get; set; }
    public decimal GstAmt { get; set; }

    public string TotalSIDisplay => TotalSI.ToString("N2", new CultureInfo("hi-IN"));
    public string FinalPremiumDisplay => FinalPremium.ToString("N2", new CultureInfo("hi-IN"));
}

public sealed class EngineeringAboveProjectGroup
{
    public string ProjectName { get; set; } = "Project";
    public List<EngineeringAboveProjectDetailRow> Rows { get; set; } = new();
    public decimal TotalAmount { get; set; }
}

public sealed class EngineeringAboveProjectDetailRow
{
    public string SrNo { get; set; } = "";
    public string Heading { get; set; } = "";
    public decimal Amount { get; set; }
    public string Remarks { get; set; } = "";
    public bool IsTotal { get; set; }
    public string AmountDisplay => Amount.ToString("N2", new CultureInfo("hi-IN"));
}

public sealed class EngineeringAboveGenerateSlipAddon
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class EngineeringAboveGenerateSlipClause
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class EngineeringAboveGenerateSlipDeductible
{
    public string Description { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class EngineeringAboveGenerateSlipMailRequest
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public int ProductId { get; set; }
    public string To { get; set; } = "";
    public string Cc { get; set; } = "";
    public string Subject { get; set; } = "Engineering / Erection All Risk (EAR) - Quotation";
    public string Body { get; set; } = "Dear Sir/Madam,\r\n\r\nWe request you to kindly provide your quotation for the captioned insurance based on the enclosed information and documents.\r\n\r\nKindly review the attached information and share your most competitive terms and conditions, including:\r\n\r\n- Scope of coverage\r\n- Premium\r\n- Deductibles\r\n- Key terms, conditions, warranties, and exclusions\r\n\r\nShould you require any additional information or clarification, please let us know.\r\n\r\nWe appreciate receiving your quotation at your earliest.";
    public string KeepExcel { get; set; } = "1";
    public string KeepPdf { get; set; } = "1";
}

// ---------------------------------------------------------------------------------------------
//  ADD TO COMPARE: what each insurance company answered to the EAR RFQ (same shape as PEEI / Marine)
// ---------------------------------------------------------------------------------------------
public sealed class EngineeringAboveRfqDetailDto
{
    public string SectionCode { get; set; } = "";      // e.g. EAR_ADDON / EAR_CLAUSE / EAR_SPECIAL_CONDITION
    public string ItemKey { get; set; } = "";          // ADDON_1, CLAUSE_2, SPECIAL_1 ...
    public string ItemDescription { get; set; } = "";
    public bool? Agreed { get; set; }                  // null = not answered
    public string Remark { get; set; } = "";
}

public sealed class EngineeringAboveRfqCompanyDto
{
    public int CompanyId { get; set; }                 // Ins_CompanyId (the page resolves the name from /api/insurance-company-rfq/companies)
    public string CompanyName { get; set; } = "";
    public long AssignmentId { get; set; }
    public long ResponseId { get; set; }               // 0 = no response yet
    public string ResponseStatus { get; set; } = "";
    public DateTime? SentDate { get; set; }
    public DateTime? ResponseDate { get; set; }
    public string RecipientEmails { get; set; } = "";
    public string PremiumInclGst { get; set; } = "";
    public string Capacity { get; set; } = "";
    public string OverallRemark { get; set; } = "";
    public Dictionary<string, string> Fields { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<EngineeringAboveRfqDetailDto> Details { get; set; } = new();
}