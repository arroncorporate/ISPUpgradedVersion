namespace ArronInsurance.Api.Peei.DTOs;

// =====================================================================
//  Who is calling (read from request headers by the controller).
//  Same values the old .aspx got from Session / QueryString.
// =====================================================================
public class PeeiCaller
{
    public long LoginId { get; set; }        // Session["loginId"]
    public int LocationId { get; set; }      // Session["LocationID"]
    public int LoginType { get; set; }       // Session["loginType"]  (6 = Marketing user)
    public int ProductId { get; set; }       // QueryString["Info"]
}

// ---------- Lookups ----------
public class LookupDto { public int Id { get; set; } public string Name { get; set; } = ""; }
public class ListedEntityDto { public int Id { get; set; } public string ListedEntity { get; set; } = ""; }

/// <summary>Id carries the CoCode (string) - same value the aspx ListBox used as its Value.</summary>
public class CompanyCodeDto { public string Id { get; set; } = ""; public string CompanyName { get; set; } = ""; }

public class EqZoneDto { public string Zone { get; set; } = ""; public decimal Rate { get; set; } }

/// <summary>Per-mille rates + GST %, effective on a date.</summary>
public class PeeiRatesDto
{
    public decimal Eq { get; set; }
    public decimal Stfi { get; set; }
    public decimal Terror { get; set; }
    public decimal Gst { get; set; } = 18;
}

public class PeeiAddonDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public long Type { get; set; }
    public decimal Rate { get; set; }
}

public class PeeiClauseDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int AddonId { get; set; }          // 0 = standard clause
    public bool Selected { get; set; }
}

public class PeeiClientDto
{
    public long ClientId { get; set; }
    public long GroupId { get; set; }
    public string ClientName { get; set; } = "";
}

// ---------- Quotation (everything arrives in ONE request, like the old saveData()) ----------
public class AddonSelectionDto
{
    public int Id { get; set; }
    public decimal Amount { get; set; }
    public string Text { get; set; } = "";      // free text typed in the add-on box (aspx txtAddonText)
}

public class PeeiQuotationRequest
{
    public int Id { get; set; }                                // PEEI_QuotationId (0 = new)
    public string ListedEntityId { get; set; } = "";           // select value arrives as string
    public List<string> CompanyCodes { get; set; } = new();    // CoCode values
    public string ClientName { get; set; } = "";
    public string ClientAddress { get; set; } = "";
    public string Email { get; set; } = "";
    public string Mobile { get; set; } = "";
    public string PolicyType { get; set; } = "";
    public string InsuranceCompanyId { get; set; } = "";
    public string InceptionDate { get; set; } = "";            // yyyy-MM-dd
    public string ExpiryDate { get; set; } = "";
    public string SubjectMatter { get; set; } = "";
    public string Coverage { get; set; } = "";
    public string DeductibleTheft { get; set; } = "";
    public string DeductibleOther { get; set; } = "";
    public string SpecialConditions { get; set; } = "";
    public string SpecialNote { get; set; } = "";
    public decimal DiscFire { get; set; }
    public decimal DiscEq { get; set; }
    public decimal DiscStfi { get; set; }
    public decimal DiscTerror { get; set; }
    public bool Eq { get; set; }
    public bool Stfi { get; set; }
    public bool Terror { get; set; }

    public List<AddonSelectionDto> Addons { get; set; } = new();
    public List<int> ClauseIds { get; set; } = new();          // ticked STANDARD clauses
    public List<PeeiLocationRequest> Locations { get; set; } = new();
    public List<PeeiClaimDto> Claims { get; set; } = new();
    // The client's "totals" object is deliberately ignored - the server recalculates.
}

/// <summary>Server-calculated premium breakdown (what actually gets stored).</summary>
public class PeeiTotalsDto
{
    public decimal SumInsured { get; set; }
    public decimal FireRate { get; set; }
    public decimal FireGross { get; set; }       // SI x rate / 1000
    public decimal FireDiscount { get; set; }
    public decimal Fire { get; set; }            // after discount
    public decimal EqRate { get; set; }
    public decimal Eq { get; set; }
    public decimal StfiRate { get; set; }
    public decimal Stfi { get; set; }
    public decimal TerrorRate { get; set; }
    public decimal Terror { get; set; }
    public decimal Addons { get; set; }          // EQ + STFI + Terror
    public decimal Net { get; set; }
    public decimal GstPer { get; set; }
    public decimal Gst { get; set; }
    public decimal Payable { get; set; }
}

// ---------- A saved quotation, read back so the Premium Calculation page can be opened in EDIT mode ----------
public class PeeiQuotationLoadDto
{
    public int Id { get; set; }                                 // PEEI_QuotationId
    public long QuoteId { get; set; }                           // PEEI_QuoteId
    public int ListedEntityId { get; set; }                     // PEEI_Entity
    public string CompanyCodeNames { get; set; } = "";          // "AAFL - Adani Agri Fresh Ltd, ..."
    public List<string> CompanyCodes { get; set; } = new();     // CoCode values to tick (worked out by the service)
    public string ClientName { get; set; } = "";
    public string ClientAddress { get; set; } = "";
    public string Email { get; set; } = "";
    public string Mobile { get; set; } = "";
    public string PolicyType { get; set; } = "";
    public string InsuranceCompanyId { get; set; } = "";
    public string InceptionDate { get; set; } = "";             // yyyy-MM-dd
    public string ExpiryDate { get; set; } = "";
    public string SubjectMatter { get; set; } = "";
    public string Coverage { get; set; } = "";
    public string DeductibleTheft { get; set; } = "";
    public string DeductibleOther { get; set; } = "";
    public List<string> SpecialConditions { get; set; } = new();
    public string SpecialNote { get; set; } = "";
    public decimal DiscFire { get; set; }
    public decimal DiscEq { get; set; }
    public decimal DiscStfi { get; set; }
    public decimal DiscTerror { get; set; }
    public bool Eq { get; set; }
    public bool Stfi { get; set; }
    public bool Terror { get; set; }
    public List<int> ClauseIds { get; set; } = new();
    public List<AddonSelectionDto> Addons { get; set; } = new();
}

// ---------- Locations ----------
public class AnnexureRowDto
{
    public string AssetLocation { get; set; } = "";
    public decimal SumInsured { get; set; }
    public string UnitDetails { get; set; } = "";
    public string InstallDate { get; set; } = "";
    public string SerialNo { get; set; } = "";
    public string MfgYear { get; set; } = "";
}

public class PeeiLocationRequest
{
    public int Id { get; set; }                  // DB id, or a negative temp id for rows not saved yet
    public int QuotationId { get; set; }
    public string LocationNo { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string Address { get; set; } = "";
    public string Occupancy { get; set; } = "";
    public int CountryId { get; set; }
    public int StateId { get; set; }
    public int DistrictId { get; set; }
    public string EqZone { get; set; } = "";
    public List<AnnexureRowDto> Annexure { get; set; } = new();
    public decimal TotalSumInsured { get; set; } // recalculated on the server
}

public class PeeiLocationDto : PeeiLocationRequest
{
    public string StateName { get; set; } = "";
    public string DistrictName { get; set; } = "";
    public string InsuredName { get; set; } = "";   // all selected companies, comma separated
    public decimal EqRate { get; set; }              // base EQ rate of this location's zone
    public PeeiLocPremiumDto Premium { get; set; } = new();   // stored in PEEI_PremiumDetailsJson
}

/// <summary>Same shape as PremiumDetailsDto in the old code-behind.</summary>
public class PeeiLocPremiumDto
{
    public decimal FireRate { get; set; }
    public decimal FirePremium { get; set; }
    public decimal EqRate { get; set; }
    public decimal EqPremium { get; set; }
    public decimal StfiRate { get; set; }
    public decimal StfiPremium { get; set; }
    public decimal TerrorRate { get; set; }
    public decimal TerrorPremium { get; set; }
    public decimal NetPremium { get; set; }
}

// ---------- Claims ----------
public class PeeiClaimDto
{
    public int Id { get; set; }
    public string CompanyName { get; set; } = "";
    public string Year { get; set; } = "";
    public string LineOfBusiness { get; set; } = "";
    public decimal Premium { get; set; }
    public decimal Claim { get; set; }
    public decimal ClaimRatio { get; set; }
    public string Incident { get; set; } = "";
}

// ---------- Everything the repository needs to store one quotation in ONE transaction ----------
public class PeeiAddonSave
{
    public int AddonId { get; set; }
    public long AddonType { get; set; }
    public decimal Amount { get; set; }
    public decimal Rate { get; set; }
    public decimal Premium { get; set; }
    public string Text { get; set; } = "";
}

public class PeeiSavePackage
{
    public PeeiQuotationRequest Request { get; set; } = new();
    public PeeiTotalsDto Totals { get; set; } = new();
    public DateTime Inception { get; set; }
    public DateTime Expiry { get; set; }
    public string EntityName { get; set; } = "";
    public int EntityId { get; set; }
    public string InsuranceCompanyName { get; set; } = "";
    public string CompanyCodeNames { get; set; } = "";       // "AAFL - Adani Agri Fresh Ltd, ..."
    public string Clauses { get; set; } = "";                // "1,2,5,"
    public PeeiClientDto Client { get; set; } = new();
    public List<PeeiLocationDto> Locations { get; set; } = new();
    public List<PeeiClaimDto> Claims { get; set; } = new();
    public List<PeeiAddonSave> Addons { get; set; } = new();
}

// ---------- Common response ----------
public class PeeiResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public int? Id { get; set; }                 // PEEI_QuotationId
    public long? QuoteId { get; set; }
    public string? QuoteNumber { get; set; }     // e.g. 2026RE61A0PEEI4821 (created on first save, never changed)
    public string? Url { get; set; }
    public PeeiTotalsDto? Totals { get; set; }
}

// =====================================================================
//  VIEW PAGE (quotation list)
// =====================================================================
public class PeeiQuoteListDto
{
    public long QuoteId { get; set; }
    public string QuoteNumber { get; set; } = "";
    public DateTime? CreatedDate { get; set; }       // PEEI_Cdate (Generate Date + Placement Time)
    public DateTime? InceptionDate { get; set; }     // Placement Date
    public string InsuredName { get; set; } = "";
    public decimal PayablePremium { get; set; }
    public string CreatedByName { get; set; } = "";
    public bool SlipGenerated { get; set; }          // Generate_Slip_Status
}

// =====================================================================
//  GENERATE SLIP PAGE
// =====================================================================
public class PeeiSlipHeaderRaw
{
    public string InsuredName { get; set; } = "";
    public string Occupancy { get; set; } = "";
    public string PolicyType { get; set; } = "";
    public string SubjectMatter { get; set; } = "";
    public string Coverage { get; set; } = "";
    public DateTime Inception { get; set; }
    public DateTime Expiry { get; set; }
    public decimal TotalSumInsured { get; set; }
    public string Clauses { get; set; } = "";             // "1,2,5,"
    public string TheftDeductible { get; set; } = "";
    public string OtherDeductible { get; set; } = "";
    public string SpecialConditions { get; set; } = "";   // comma separated in DB
    public string Note { get; set; } = "";
}

public class PeeiSlipLocationRaw
{
    public string InsuredName { get; set; } = "";
    public string Address { get; set; } = "";
    public string Occupancy { get; set; } = "";
    public string AnnexureJson { get; set; } = "";
}

public class PeeiSlipAddonRaw { public int AddonId { get; set; } public string Text { get; set; } = ""; }

public class PeeiSlipAnnexRowDto
{
    public int SrNo { get; set; }
    public string CompanyName { get; set; } = "";
    public string Address { get; set; } = "";
    public string CurrentAssetLocation { get; set; } = "";
    public string SumInsured { get; set; } = "";
    public string UnitDetails { get; set; } = "";
    public string InstallationDate { get; set; } = "";
    public string SerialNumber { get; set; } = "";
    public string ManufacturingYear { get; set; } = "";
}

public class PeeiSlipClaimRowDto
{
    public string Year { get; set; } = "";
    public string Premium { get; set; } = "";
    public string Incurred { get; set; } = "";
    public string Ratio { get; set; } = "";
    public string Remark { get; set; } = "";
    public bool IsTotal { get; set; }
}

public class PeeiSlipClaimCardDto { public string CompanyName { get; set; } = ""; public List<PeeiSlipClaimRowDto> Rows { get; set; } = new(); }
public class PeeiSlipAddonDto { public string AddonName { get; set; } = ""; public string AddonValue { get; set; } = ""; }

/// <summary>Everything the Generate Slip page shows, already formatted (same as LoadSlipData() in the old aspx.cs).</summary>
public class PeeiSlipDto
{
    public long QuoteId { get; set; }
    public string QuoteNumber { get; set; } = "";
    public long QuotationId { get; set; }
    public string InsuredName { get; set; } = "";
    public string Address { get; set; } = "";
    public List<string> Occupancy { get; set; } = new();
    public string PolicyType { get; set; } = "PEEI";
    public string PolicyPeriod { get; set; } = "";
    public string SubjectMatter { get; set; } = "";
    public string Coverage { get; set; } = "";
    public string SumInsured { get; set; } = "0";
    public List<PeeiSlipAnnexRowDto> Annexure { get; set; } = new();
    public string AnnexureTotal { get; set; } = "0";
    public List<PeeiSlipClaimCardDto> ClaimCards { get; set; } = new();
    public List<PeeiSlipAddonDto> Addons { get; set; } = new();
    public List<string> Clauses { get; set; } = new();
    public string TheftDeductible { get; set; } = "";
    public string OtherClaimsDeductible { get; set; } = "";
    public List<string> SpecialConditions { get; set; } = new();
    public List<string> Notes { get; set; } = new();
}

public class PeeiSlipActionRequest { public long QuoteId { get; set; } public long QuotationId { get; set; } }

public class PeeiSlipMailRequest : PeeiSlipActionRequest
{
    public string To { get; set; } = "";
    public string Cc { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public bool AttachExcel { get; set; } = true;
    public bool AttachPdf { get; set; } = true;
}

/// <summary>Active email recipient returned by the Send Mail popup group / address search.</summary>
public class PeeiEmailRecipientDto { public string EmailAddress { get; set; } = ""; public string GroupName { get; set; } = ""; public string DisplayName { get; set; } = ""; }

// =====================================================================
//  ADD TO COMPARE  (insurer responses to the PEEI RFQ sent with "Send to Insurance Company")
//  Read from dbo.RFQ_InsuranceCompany_Assignment / _Response / _Response_Detail / _Response_Field.
// =====================================================================
/// <summary>One item-wise answer of an insurer (add-on / clause / special condition).</summary>
public class PeeiRfqComparisonDetailDto
{
    public string SectionCode { get; set; } = "";      // PEEI_ADDON / PEEI_CLAUSE / PEEI_SPECIAL_CONDITION
    public string ItemKey { get; set; } = "";          // ADDON_1, CLAUSE_2, SPECIAL_1 ...
    public string ItemDescription { get; set; } = "";
    public bool? Agreed { get; set; }                  // null = not answered
    public string Remark { get; set; } = "";
}

/// <summary>One insurance company column of the comparison page.</summary>
public class PeeiRfqComparisonCompanyDto
{
    public int CompanyId { get; set; }                 // Ins_CompanyId (name is resolved by the page from /api/insurance-company-rfq/companies)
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
    // every saved response field (OD_DISCOUNT, EQ_DISCOUNT, STFI_DISCOUNT, TERROR_DISCOUNT, NET_PREMIUM, GST_AMOUNT, PREMIUM_PAYABLE ...)
    public Dictionary<string, string> Fields { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<PeeiRfqComparisonDetailDto> Details { get; set; } = new();
}