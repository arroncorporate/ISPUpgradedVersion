using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ArronInsurance.Api.DTOs.CPM;

/// <summary>
/// CPM Generate Slip data, laid out like the "RFQ - CPM 25-26.xls" format
/// (sheets: RFQ, Annexure, Deductible, Clause bank, Claim Ratio).
/// Mirrors EngineeringAboveGenerateSlipViewModel, as a DTO.
/// Sources: sp_get_CPM_Quotation_forPrint (CPM_QuotationHeader_Master + CPM_Quotation_master),
/// CPM_Quotation_RiskRows, sp_get_CPM_Quotation_Addons_forPrint, CPM_Clauses_master,
/// Excess_Master (Page='CPM'), EAR_Special_Conditions_Data (ModuleName='CPM'), CPM_Claim_Experience.
/// </summary>
public sealed class CPMGenerateSlipDTO
{
    internal static readonly CultureInfo InCulture = new("hi-IN");

    // ── Identity ───────────────────────────────────────────────────────────
    public long QuoteId { get; init; }
    public long QuotationId { get; init; }
    public int ProductId { get; init; }
    public string QuoteNumber { get; set; } = "";
    public string EntityName { get; set; } = "";

    // ── RFQ sheet, rows 1–9 ────────────────────────────────────────────────
    /// <summary>1. Name of Insured — CPM_InsuredName.</summary>
    public string InsuredName { get; set; } = "";
    /// <summary>2. Address — CPM_Address; slip shows "Various, As per Annexures" when empty.</summary>
    public string Address { get; set; } = "";
    /// <summary>3. Additional Insured — AdditionInssured (pipe-separated); "TBA" when empty.</summary>
    public List<string> AdditionalInsured { get; set; } = new();
    /// <summary>4. Occupancy — fixed text.</summary>
    public string Occupancy { get; set; } = "As per Annexure";
    /// <summary>5. Type of Policy.</summary>
    public string PolicyType { get; set; } = "CPM policy";
    /// <summary>6. Policy Period — CPM_InceptionDate to CPM_ExpirtyDate.</summary>
    public DateTime? InceptionDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public string PolicyPeriod =>
        InceptionDate is null && ExpiryDate is null
            ? ""
            : string.Create(CultureInfo.InvariantCulture, $"{InceptionDate:dd/MM/yyyy} to {ExpiryDate:dd/MM/yyyy}");
    /// <summary>7. Subject Matter Insured — intentionally left blank on the slip.</summary>
    public string SubjectMatterInsured { get; set; } = "";
    /// <summary>8. Coverage.</summary>
    public string Coverage { get; set; } = "As per standard CPM policy with mechanical breakdown cover";
    /// <summary>9. Sum Insured particulars.</summary>
    public string SumInsuredParticulars { get; set; } = "Refer Annexures";

    // ── Other policy details (shown under Quotation Details) ───────────────
    public string InsuranceCompanyName { get; set; } = "";   // Ins_companyName from SP
    public string PreviousPolicy { get; set; } = "";         // CPM_previous_policy
    public DateTime? PreviousPolicyDate { get; set; }        // CPM_previous_policy_Date
    public List<string> Hypothecation { get; set; } = new(); // CPM_Hypotication (comma-separated)
    public string OtherDetail { get; set; } = "";
    public string Notes { get; set; } = "";
    public string AnnexurePath { get; set; } = "";
    public string AnnexureFileName { get; set; } = "";
    /// <summary>Full download URL of the expiry-policy file (set by the controller from the request host).</summary>
    public string AnnexureUrl { get; set; } = "";

    // ── 10. Add Ons — only the add-ons selected on this quotation ──────────
    public List<CPMGenerateSlipAddonDTO> Addons { get; set; } = new();

    // ── 11. Deductible (Excess), clauses, special conditions ───────────────
    // Excess and Special Conditions are rendered one item per row.
    public List<CPMGenerateSlipExcessDTO> Excess { get; set; } = new();
    public List<CPMGenerateSlipClauseDTO> Clauses { get; set; } = new();
    public List<string> SpecialConditions { get; set; } = new();

    // ── 12–13. Placement details / Intermediary (fixed RFQ text) ───────────
    public List<string> PlacementDetails { get; set; } = new()
    {
        "Quote Capacity",
        "Type of Placement - Treaty or Facultative or Both",
        "Treaty lead Reinsurer",
        "Facultative lead Reinsurer if any",
        "RI Slip in case of facultative to be submitted along with the quote"
    };
    public string IntermediaryName { get; set; } = "";       // CPM_IntermediatryName
    public string IntermediaryText { get; set; } =
        "The policy will be placed through an intermediary. Details will be provided subsequently";

    // ── 14. Premium break-up (discount → EQ → STFI → floater → GST → payable)
    public CPMGenerateSlipPremiumDTO Premium { get; set; } = new();

    // ── Annexure — all rows of CPM_Quotation_RiskRows for this quotation ───
    public List<CPMGenerateSlipRiskRowDTO> RiskRows { get; set; } = new();

    // ── Claim Ratio — CPM_Claim_Experience for this quotation ──────────────
    public List<CPMGenerateSlipClaimDTO> Claims { get; set; } = new();

    // ── Totals ─────────────────────────────────────────────────────────────
    public decimal AnnexureTotalSI => RiskRows.Sum(r => r.SumInsured);
    public decimal AnnexureTotalQuantity => RiskRows.Sum(r => r.Quantity);
    public decimal AnnexureTotalPremium => RiskRows.Sum(r => r.Premium);
    public decimal ClaimTotalPremium => Claims.Sum(c => c.Premium);
    public decimal ClaimTotalPaid => Claims.Sum(c => c.ClaimPaid);
    public decimal ClaimTotalOutstanding => Claims.Sum(c => c.ClaimOutstanding);
    public decimal ClaimTotalIncurred => Claims.Sum(c => c.IncurredClaims);
    public decimal ClaimTotalRatio => ClaimTotalPremium == 0 ? 0 : Math.Round(ClaimTotalIncurred / ClaimTotalPremium * 100, 2);

    /// <summary>Claim experience grouped per company (one card / Excel block each).</summary>
    public List<CPMGenerateSlipClaimGroupDTO> ClaimGroups =>
        Claims.GroupBy(c => c.CompanyName.Trim(), StringComparer.OrdinalIgnoreCase)
              .Select(g => new CPMGenerateSlipClaimGroupDTO { CompanyName = g.First().CompanyName.Trim(), Rows = g.OrderBy(r => r.Year).ToList() })
              .ToList();

    /// <summary>"TOTAL (CONSOLIDATED)" — all companies summed per year.</summary>
    public CPMGenerateSlipClaimGroupDTO? ClaimConsolidated =>
        ClaimGroups.Count < 2 ? null : new CPMGenerateSlipClaimGroupDTO
        {
            CompanyName = "TOTAL (CONSOLIDATED)",
            Rows = Claims.GroupBy(c => c.Year.Trim()).OrderBy(g => g.Key).Select(g =>
            {
                var prem = g.Sum(x => x.Premium); var inc = g.Sum(x => x.IncurredClaims);
                return new CPMGenerateSlipClaimDTO
                {
                    Year = g.Key, Premium = prem, IncurredClaims = inc,
                    ClaimRatio = prem == 0 ? 0 : Math.Round(inc / prem * 100, 2)
                };
            }).ToList()
        };
    public string AnnexureTotalSIDisplay => AnnexureTotalSI.ToString("N2", InCulture);

    // ── Mail popup defaults (same pattern as Engineering) ──────────────────
    public string MailTo { get; set; } = "";
    public string MailCC { get; set; } = "";
    public string MailSubject { get; set; } = "Contractor's Plant & Machinery (CPM) - Request for Quote";
    public string MailBody { get; set; } = CPMGenerateSlipMailRequestDTO.DefaultBody;
}

/// <summary>Annexure row — one CPM_Quotation_RiskRows record (all columns).</summary>
public sealed class CPMGenerateSlipRiskRowDTO
{
    public long RowId { get; set; }
    public long QuotationId { get; set; }     // FK_QuotationId
    public DateTime? CreatedDate { get; set; }
    public int SrNo { get; set; }
    public string Location { get; set; } = "";
    /// <summary>Description of Item Covered — RiskDescription.</summary>
    public string RiskDescription { get; set; } = "";
    public string RiskCode { get; set; } = "";
    public string RiskGroup { get; set; } = "";
    /// <summary>Make, Model, Sr. — MachineDescription.</summary>
    public string MachineDescription { get; set; } = "";
    public string Year { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal SumInsured { get; set; }
    public decimal Rate { get; set; }
    public decimal Premium { get; set; }
    public string SumInsuredDisplay => SumInsured.ToString("N2", CPMGenerateSlipDTO.InCulture);
}

/// <summary>Premium break-up from CPM_Quotation_master, down to the payable amount.</summary>
public sealed class CPMGenerateSlipPremiumDTO
{
    public decimal TotalSumInsured { get; set; }      // CPM_TotalSumInsured
    public decimal RiskRate { get; set; }             // CPM_Risk_rate
    public decimal RiskPremium { get; set; }          // CPM_Risk_premium
    public decimal AddonPremium { get; set; }         // sum of add-on premiums
    public decimal DiscountPercent { get; set; }      // CPM_Discount
    public decimal DiscountAmount { get; set; }       // CPM_Discount_premium
    public decimal AfterDiscountPremium { get; set; } // CPM_AfterDiscount_premium
    public bool EarthquakeIncluded { get; set; }      // CPM_Earthquake_isDisc
    public decimal EarthquakeRate { get; set; }
    public decimal EarthquakePremium { get; set; }
    public bool StfiIncluded { get; set; }            // CPM_Stfi_isDisc
    public decimal StfiRate { get; set; }
    public decimal StfiPremium { get; set; }
    public bool FloaterIncluded { get; set; }         // CPM_Floter_isDisc
    public decimal FloaterPercent { get; set; }       // FloaterPercentage
    public decimal FloaterPremium { get; set; }       // CPM_Floter_premium
    public decimal TotalPremium { get; set; }         // CPM_Total_premium
    public decimal NetPremium { get; set; }           // CPM_NetPremium (before GST)
    public decimal GstRate { get; set; }              // CPM_ServiceTax_rate
    public decimal GstAmount { get; set; }            // CPM_ServiceTax
    public decimal PayablePremium { get; set; }       // CPM_PayablePremium
    public bool ShortPeriod { get; set; }             // CPM_ShortPeriodInsurance
    public decimal ShortPeriodPremium { get; set; }   // CPM_sortPeriodPremium
    public decimal ShortRateGstPremium { get; set; }  // CPM_Short_Rate_GST_Premium
}

/// <summary>RFQ row 10 — a selected add-on and its value (CPM_Quotation_Addon_master + CPM_Addon_Master).</summary>
public sealed class CPMGenerateSlipAddonDTO
{
    public long AddonId { get; set; }
    public string Name { get; set; } = "";     // CPM_AddonName
    public decimal Value { get; set; }         // CPM_Addon_Amount
    public string ValueDisplay => Value.ToString("N2", CPMGenerateSlipDTO.InCulture);
}

/// <summary>Clause bank entry — CPM_Clauses_master.</summary>
public sealed class CPMGenerateSlipClauseDTO
{
    public int ClauseId { get; set; }
    public string Name { get; set; } = "";
}

/// <summary>Deductible sheet row — Excess_Master (Page='CPM').</summary>
public sealed class CPMGenerateSlipExcessDTO
{
    public int ExcessId { get; set; }
    public string ValueOfEquipments { get; set; } = "";
    public string AogPerils { get; set; } = "";
    public string OtherThanAog { get; set; } = "";
}

/// <summary>Claim Ratio sheet row — CPM_Claim_Experience.</summary>
public sealed class CPMGenerateSlipClaimDTO
{
    public string CompanyName { get; set; } = "";
    public string LineOfBusiness { get; set; } = "";
    public string Year { get; set; } = "";
    public decimal Premium { get; set; }         // Premium_bef_GST
    public decimal ClaimPaid { get; set; }
    public decimal ClaimOutstanding { get; set; }
    public decimal IncurredClaims { get; set; }
    public decimal ClaimRatio { get; set; }      // Claims_Ratio (%)
    public string Remarks { get; set; } = "";
}

/// <summary>One company's claim experience with totals.</summary>
public sealed class CPMGenerateSlipClaimGroupDTO
{
    public string CompanyName { get; set; } = "";
    public List<CPMGenerateSlipClaimDTO> Rows { get; set; } = new();
    public decimal TotalPremium => Rows.Sum(r => r.Premium);
    public decimal TotalIncurred => Rows.Sum(r => r.IncurredClaims);
    public decimal TotalRatio => TotalPremium == 0 ? 0 : Math.Round(TotalIncurred / TotalPremium * 100, 2);
}

/// <summary>POST body for /CPMGenerateSlip/SendMail.</summary>
public sealed class CPMGenerateSlipMailRequestDTO
{
    internal const string DefaultBody =
        "Dear Sir/Madam,\r\n\r\nWe request you to kindly provide your quotation for the renewal of the Contractor's Plant & Machinery (CPM) policy based on the enclosed information and annexures.\r\n\r\nKindly review the attached information and share your most competitive terms and conditions, including:\r\n\r\n- Scope of coverage\r\n- Premium (detailed calculation)\r\n- Deductibles\r\n- Key terms, conditions, warranties, and exclusions\r\n\r\nShould you require any additional information or clarification, please let us know.\r\n\r\nWe appreciate receiving your quotation at your earliest.";

    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public int ProductId { get; set; }
    public string To { get; set; } = "";
    public string Cc { get; set; } = "";
    public string Subject { get; set; } = "Contractor's Plant & Machinery (CPM) - Request for Quote";
    public string Body { get; set; } = DefaultBody;
    public string KeepExcel { get; set; } = "1";
    public string KeepPdf { get; set; } = "1";
}
