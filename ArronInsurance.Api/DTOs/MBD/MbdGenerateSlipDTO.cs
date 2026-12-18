using System.Globalization;

namespace ArronInsurance.Api.DTOs.MBD;

/// <summary>
/// MBD Generate Slip data — replaces MBD/MBD_print_policy.aspx (Quote Slip), laid out like
/// CPMGenerateSlipDTO. Sources:
///   sp_get_MBD_Quotation_forPrint (header + quotation + Ins_companyName),
///   SP_Get_Premium_Registration_Master_ClientDetail_ByLocation (registered client name / address),
///   MBD_Quotation_RiskRows (falls back to sp_get_MBD_Quotation_DescriptionDetail_BYQuotationID for old quotations),
///   sp_get_MBD_Quotation_AddonDetail_BYQuoteID_QuotationID, sp_Get_MBD_Claim_Experience.
/// </summary>
public sealed class MbdGenerateSlipDTO
{
    internal static readonly CultureInfo InCulture = new("hi-IN");

    // ── Identity ───────────────────────────────────────────────────────────
    public long QuoteId { get; init; }
    public long QuotationId { get; init; }
    public int ProductId { get; set; }
    /// <summary>Slip heading: "Request for Quote for Renewal of {ProductName} Policy".</summary>
    public string ProductName { get; set; } = "Machinery Breakdown";
    public string QuoteNumber { get; set; } = "";
    public string EntityName { get; set; } = "";

    // ── Quote slip particulars (same rows as the old print page) ───────────
    /// <summary>Registered client name when found, otherwise the insured name in upper case.</summary>
    public string InsuredName { get; set; } = "";
    public string Address { get; set; } = "";
    public string OtherDetail { get; set; } = "";
    public DateTime? InceptionDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    /// <summary>Old setDateOrBlank(): dd/MM/yyyy, or "N/A" for the 1800-01-01 sentinel.</summary>
    public string PolicyPeriod => $"{DateOrNa(InceptionDate)} To {DateOrNa(ExpiryDate)}";
    public string ExpiringYearPolicyNo { get; set; } = "";
    public DateTime? PreviousPolicyExpiryDate { get; set; }
    public string LocationCover { get; set; } = "";
    public string PolicyType { get; set; } = "";
    public string InsuranceCompanyName { get; set; } = "";
    public string IntermediaryName { get; set; } = "";
    public int ShortPeriodInsurance { get; set; }
    public List<string> Hypothecation { get; set; } = new();

    // ── New MBD sections (premium calculator) ──────────────────────────────
    public string Excess { get; set; } = "";
    public string Coverage { get; set; } = "";
    public string OtherTerms { get; set; } = "";
    public string AnnexurePath { get; set; } = "";
    public string AnnexureFileName { get; set; } = "";
    /// <summary>Absolute download URL of the expiry policy (set by the controller).</summary>
    public string AnnexureUrl { get; set; } = "";

    // ── Excel file uploaded on the premium calculator ──────────────────────
    public string DescriptionFilePath { get; set; } = "";
    public string DescriptionFileName { get; set; } = "";
    /// <summary>Absolute download URL of the uploaded file (set by the controller).</summary>
    public string DescriptionFileUrl { get; set; } = "";
    /// <summary>Why the file has no preview (missing or unreadable); empty otherwise.</summary>
    public string DescriptionFileNote { get; set; } = "";
    public List<MbdUploadedSheetDTO> DescriptionSheets { get; set; } = new();

    // ── Category (description) rows and add-ons ────────────────────────────
    public List<MbdGenerateSlipRiskRowDTO> RiskRows { get; set; } = new();
    public List<MbdGenerateSlipAddonDTO> Addons { get; set; } = new();

    public decimal RiskTotalValue => Math.Round(RiskRows.Sum(r => r.SumInsured), 0);
    public decimal RiskTotalPremium => Math.Round(RiskRows.Sum(r => r.Premium), 0);
    /// <summary>Old page summed Math.Round(each add-on premium, 0).</summary>
    public decimal AddonTotalPremium => AddonsRounded.Sum();
    private IEnumerable<decimal> AddonsRounded => Addons.Select(a => Math.Round(a.Premium, 0));

    // ── Premium (stored on MBD_Quotation_master) ───────────────────────────
    public MbdGenerateSlipPremiumDTO Premium { get; set; } = new();

    // ── Claim experience ───────────────────────────────────────────────────
    public List<MbdGenerateSlipClaimDTO> Claims { get; set; } = new();

    public List<MbdGenerateSlipClaimGroupDTO> ClaimGroups =>
        Claims.GroupBy(c => c.CompanyName.Trim(), StringComparer.OrdinalIgnoreCase)
              .Select(g => new MbdGenerateSlipClaimGroupDTO
              {
                  CompanyName = g.First().CompanyName.Trim(),
                  LineOfBusiness = g.First().LineOfBusiness.Trim(),
                  Rows = g.OrderBy(r => r.Year).ToList()
              })
              .ToList();

    /// <summary>"TOTAL (CONSOLIDATED)" when more than one company (same as CPM).</summary>
    public MbdGenerateSlipClaimGroupDTO? ClaimConsolidated =>
        ClaimGroups.Count < 2 ? null : new MbdGenerateSlipClaimGroupDTO
        {
            CompanyName = "TOTAL (CONSOLIDATED)",
            Rows = Claims.GroupBy(c => c.Year.Trim()).OrderBy(g => g.Key).Select(g =>
            {
                var prem = g.Sum(x => x.Premium);
                var inc = g.Sum(x => x.IncurredClaims);
                return new MbdGenerateSlipClaimDTO
                {
                    Year = g.Key,
                    Premium = prem,
                    ClaimPaid = g.Sum(x => x.ClaimPaid),
                    ClaimOutstanding = g.Sum(x => x.ClaimOutstanding),
                    IncurredClaims = inc,
                    ClaimRatio = prem == 0 ? 0 : Math.Round(inc / prem * 100, 2)
                };
            }).ToList()
        };

    // ── Mail defaults ──────────────────────────────────────────────────────
    public string MailSubject { get; set; } = MbdGenerateSlipMailRequestDTO.DefaultSubject;
    public string MailBody { get; set; } = MbdGenerateSlipMailRequestDTO.DefaultBody;

    internal static string DateOrNa(DateTime? d) =>
        d is { } v && v.Year > 1900 ? v.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "N/A";
}

/// <summary>"Category" row of the old slip: Description, Details, Sr.No, Value, Rate, Premium (+ Risk Code).</summary>
public sealed class MbdGenerateSlipRiskRowDTO
{
    public string SrNo { get; set; } = "";
    public string Description { get; set; } = "";
    public string Details { get; set; } = "";
    public decimal SumInsured { get; set; }
    public string RiskCode { get; set; } = "";
    public decimal Rate { get; set; }
    public decimal Premium { get; set; }
}

/// <summary>One worksheet of the uploaded Excel file, as displayed text.</summary>
public sealed class MbdUploadedSheetDTO
{
    public string Name { get; set; } = "";
    public List<List<string>> Rows { get; set; } = new();
    public bool Truncated { get; set; }
}

/// <summary>Selected add-on: name, sum insured, rate, premium (MBD_Quotation_Addon_Master).</summary>
public sealed class MbdGenerateSlipAddonDTO
{
    public long AddonId { get; set; }
    public string Name { get; set; } = "";
    public decimal SumInsured { get; set; }
    public decimal Rate { get; set; }
    public decimal Premium { get; set; }
}

/// <summary>Old slip premium block: Total → Discount @ → After Discount → GST @ → Net Payable.</summary>
public sealed class MbdGenerateSlipPremiumDTO
{
    public decimal TotalPremium { get; set; }          // mbd_TotalPremium
    public decimal DiscountPercent { get; set; }       // mbd_Discount
    public decimal DiscountAmount { get; set; }        // mbd_DiscountAmount
    public decimal AfterDiscountPremium { get; set; }  // mbd_AfterDiscount_premium
    public decimal GstRate { get; set; }               // mbd_ServiceTax_rate
    public decimal GstAmount { get; set; }             // mbd_ServiceTax_Amount
    public decimal PayablePremium { get; set; }        // mbd_PayablePremium
}

public sealed class MbdGenerateSlipClaimDTO
{
    public string CompanyName { get; set; } = "";
    public string LineOfBusiness { get; set; } = "";
    public string Year { get; set; } = "";
    public decimal Premium { get; set; }
    public decimal ClaimPaid { get; set; }
    public decimal ClaimOutstanding { get; set; }
    public decimal IncurredClaims { get; set; }
    public decimal ClaimRatio { get; set; }
    public string Remarks { get; set; } = "";
}

public sealed class MbdGenerateSlipClaimGroupDTO
{
    public string CompanyName { get; set; } = "";
    public string LineOfBusiness { get; set; } = "";
    public List<MbdGenerateSlipClaimDTO> Rows { get; set; } = new();
    public decimal TotalPremium => Rows.Sum(r => r.Premium);
    public decimal TotalPaid => Rows.Sum(r => r.ClaimPaid);
    public decimal TotalOutstanding => Rows.Sum(r => r.ClaimOutstanding);
    public decimal TotalIncurred => Rows.Sum(r => r.IncurredClaims);
    public decimal TotalRatio => TotalPremium == 0 ? 0 : Math.Round(TotalIncurred / TotalPremium * 100, 2);
}

/// <summary>POST body for /MbdGenerateSlip/SendMail.</summary>
public sealed class MbdGenerateSlipMailRequestDTO
{
    internal const string DefaultSubject = "Machinery Breakdown (MBD) - Request for Quote";
    internal const string DefaultBody =
        "Dear Sir/Madam,\r\n\r\nWe request you to kindly provide your quotation for the renewal of the Machinery Breakdown (MBD) policy based on the enclosed information.\r\n\r\nKindly review the attached information and share your most competitive terms and conditions, including:\r\n\r\n- Scope of coverage\r\n- Premium (detailed calculation)\r\n- Deductibles\r\n- Key terms, conditions, warranties, and exclusions\r\n\r\nShould you require any additional information or clarification, please let us know.\r\n\r\nWe appreciate receiving your quotation at your earliest.";

    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public int ProductId { get; set; }
    public string To { get; set; } = "";
    public string Cc { get; set; } = "";
    public string Subject { get; set; } = DefaultSubject;
    public string Body { get; set; } = DefaultBody;
    public string KeepExcel { get; set; } = "1";
    public string KeepPdf { get; set; } = "1";
}
