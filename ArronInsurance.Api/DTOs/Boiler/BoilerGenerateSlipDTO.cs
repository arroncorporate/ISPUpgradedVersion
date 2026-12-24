using System.Globalization;

namespace ArronInsurance.Api.DTOs.Boiler;

/// <summary>
/// Boiler Generate Slip data — replaces Boiler/Print_Boiler_Risk_Calc_Master.aspx (Quote Slip),
/// laid out like MbdGenerateSlipDTO / CPMGenerateSlipDTO. Sources (same SPs as the old print page):
///   SP_Get_Boiler_Risk_Desc_Detail_ByQouteID_QuotationID (header + calc + Ins_companyName),
///   SP_Get_Premium_Registration_Master_ClientDetail_ByLocation (registered client name / address / GST No),
///   SP_Get_Boiler_Risk_Desc_Category_Detail_ByQouteID_QuotationID (category rows),
///   SP_Get_Boiler_Risk_Addon_Detail_ByQouteID_QuotationID (add-on covers).
/// </summary>
public sealed class BoilerGenerateSlipDTO
{
    internal static readonly CultureInfo InCulture = new("hi-IN");

    // ── Identity ───────────────────────────────────────────────────────────
    public long QuoteId { get; init; }
    public long QuotationId { get; init; }
    public int ProductId { get; set; }
    /// <summary>Slip heading: "Request for Quote for Renewal of {ProductName} Policy".</summary>
    public string ProductName { get; set; } = "Boiler & Pressure Plant";
    public string QuoteNumber { get; set; } = "";
    public string EntityName { get; set; } = "";

    // ── Quote slip particulars (same rows as the old print page) ───────────
    /// <summary>Registered client name when found, otherwise the insured name.</summary>
    public string InsuredName { get; set; } = "";
    /// <summary>Registered client GST No. (old LblGSTNo), blank when the client is not registered.</summary>
    public string GstNo { get; set; } = "";
    public string Address { get; set; } = "";
    public string OtherDetail { get; set; } = "";
    public DateTime? InceptionDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    /// <summary>Old setDateOrBlank(): dd/MM/yyyy, or "N/A" for the 1800-01-01 sentinel.</summary>
    public string PolicyPeriod => $"{DateOrNa(InceptionDate)} To {DateOrNa(ExpiryDate)}";
    public string PreviousPolicyNo { get; set; } = "";
    public DateTime? PreviousPolicyExpiryDate { get; set; }
    /// <summary>"Property Cover At" (Boiler_CoverAt).</summary>
    public string CoverAt { get; set; } = "";
    /// <summary>"Description of Boiler" (Boiler_Description).</summary>
    public string BoilerDescription { get; set; } = "";
    public string InsuranceCompanyName { get; set; } = "";
    public string IntermediaryName { get; set; } = "";

    // ── Category rows and add-ons ──────────────────────────────────────────
    public List<BoilerGenerateSlipCategoryDTO> Categories { get; set; } = new();
    public List<BoilerGenerateSlipAddonDTO> Addons { get; set; } = new();

    /// <summary>Old LblTotalSumInsured: Math.Round(Σ Boiler sum insured, 0).</summary>
    public decimal TotalSumInsured => Math.Round(Categories.Sum(c => c.BoilerSumInsured), 0);
    public decimal TotalSurrSumInsured => Math.Round(Categories.Sum(c => c.SurrSumInsured), 0);
    public decimal AddonTotalPremium => Math.Round(Addons.Sum(a => a.Premium), 2);

    // ── Premium (stored on Boiler_Risk_Desc_Calc_Master) ───────────────────
    public BoilerGenerateSlipPremiumDTO Premium { get; set; } = new();

    // ── Claims Details (same as MBD / CPM) ─────────────────────────────────
    public List<BoilerGenerateSlipClaimDTO> Claims { get; set; } = new();

    public List<BoilerGenerateSlipClaimGroupDTO> ClaimGroups =>
        Claims.GroupBy(c => c.CompanyName.Trim(), StringComparer.OrdinalIgnoreCase)
              .Select(g => new BoilerGenerateSlipClaimGroupDTO
              {
                  CompanyName = g.First().CompanyName.Trim(),
                  LineOfBusiness = g.First().LineOfBusiness.Trim(),
                  Rows = g.OrderBy(r => r.Year).ToList()
              })
              .ToList();

    /// <summary>"TOTAL (CONSOLIDATED)" when more than one company (same as MBD / CPM).</summary>
    public BoilerGenerateSlipClaimGroupDTO? ClaimConsolidated =>
        ClaimGroups.Count < 2 ? null : new BoilerGenerateSlipClaimGroupDTO
        {
            CompanyName = "TOTAL (CONSOLIDATED)",
            Rows = Claims.GroupBy(c => c.Year.Trim()).OrderBy(g => g.Key).Select(g =>
            {
                var prem = g.Sum(x => x.Premium);
                var inc = g.Sum(x => x.IncurredClaims);
                return new BoilerGenerateSlipClaimDTO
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
    public string MailSubject { get; set; } = BoilerGenerateSlipMailRequestDTO.DefaultSubject;
    public string MailBody { get; set; } = BoilerGenerateSlipMailRequestDTO.DefaultBody;

    internal static string DateOrNa(DateTime? d) =>
        d is { } v && v.Year > 1900 ? v.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "N/A";
}

/// <summary>One boiler of the old "Category Detail" table (Boiler_Risk_Desc_Category_Master).</summary>
public sealed class BoilerGenerateSlipCategoryDTO
{
    public int SrNo { get; set; }
    public string Description { get; set; } = "";
    public string RegNo { get; set; } = "";
    public int MfgYear { get; set; }
    public decimal BoilerSumInsured { get; set; }
    public decimal BoilerRate { get; set; }
    public decimal BoilerPremium { get; set; }
    public decimal SurrSumInsured { get; set; }
    public decimal SurrRate { get; set; }
    public decimal SurrPremium { get; set; }
}

/// <summary>Selected add-on: name, sum insured, rate (old "Pecentage", n6), premium (n2).</summary>
public sealed class BoilerGenerateSlipAddonDTO
{
    public long AddonId { get; set; }
    public string Name { get; set; } = "";
    public decimal SumInsured { get; set; }
    public decimal Rate { get; set; }
    public decimal Premium { get; set; }
}

/// <summary>
/// Old slip "PREMIUM CALCULATION" block: Boiler → Surrounding → TPL → Total → Discount →
/// After Discount → GST → Premium Payable.
/// </summary>
public sealed class BoilerGenerateSlipPremiumDTO
{
    public decimal BoilerPremium { get; set; }         // Boiler_Boiler_Premium
    public decimal SurrPremium { get; set; }           // Boiler_Surr_Premium
    public decimal TplPremium { get; set; }            // Boiler_TPL_Premium
    public decimal TotalPremium { get; set; }          // Boiler_Total
    public decimal DiscountPercent { get; set; }       // Boiler_Discount
    public decimal DiscountAmount { get; set; }        // Boiler_Dis_Premium
    public decimal AfterDiscountPremium { get; set; }  // Boiler_AftrDis_Premium
    public decimal GstRate { get; set; }               // Boiler_STax
    public decimal GstAmount { get; set; }             // Boiler_STax_Premium
    public decimal PayablePremium { get; set; }        // Boiler_Payable_Premium
}

public sealed class BoilerGenerateSlipClaimDTO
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

public sealed class BoilerGenerateSlipClaimGroupDTO
{
    public string CompanyName { get; set; } = "";
    public string LineOfBusiness { get; set; } = "";
    public List<BoilerGenerateSlipClaimDTO> Rows { get; set; } = new();
    public decimal TotalPremium => Rows.Sum(r => r.Premium);
    public decimal TotalPaid => Rows.Sum(r => r.ClaimPaid);
    public decimal TotalOutstanding => Rows.Sum(r => r.ClaimOutstanding);
    public decimal TotalIncurred => Rows.Sum(r => r.IncurredClaims);
    public decimal TotalRatio => TotalPremium == 0 ? 0 : Math.Round(TotalIncurred / TotalPremium * 100, 2);
}

/// <summary>POST body for /BoilerGenerateSlip/SendMail.</summary>
public sealed class BoilerGenerateSlipMailRequestDTO
{
    internal const string DefaultSubject = "Boiler & Pressure Plant Insurance - Request for Quote";
    internal const string DefaultBody =
        "Dear Sir/Madam,\r\n\r\nWe request you to kindly provide your quotation for the renewal of the Boiler & Pressure Plant Insurance policy based on the enclosed information.\r\n\r\nKindly review the attached information and share your most competitive terms and conditions, including:\r\n\r\n- Scope of coverage\r\n- Premium (detailed calculation)\r\n- Deductibles\r\n- Key terms, conditions, warranties, and exclusions\r\n\r\nShould you require any additional information or clarification, please let us know.\r\n\r\nWe appreciate receiving your quotation at your earliest.";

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
