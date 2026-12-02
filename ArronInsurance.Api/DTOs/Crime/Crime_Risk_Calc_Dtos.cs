namespace ArronInsurance.Api.Crime.DTOs;

// =====================================================================
//  Crime Insurance - DTOs (same conventions as PEEI_Risk_Calc_Dtos.cs)
//  Contains ONLY what the Crime RFQ needs + the Client Information section (Entity / Company code): Insured Name, Policy Type, Business Description,
//  Address, Policy Period, Territory, Limit of Indemnity, Coverage, Annexure, Notes (location-wise).
//  No premium / rate / discount / GST / claims / add-on classes.
//  JSON is camelCase (ASP.NET Core default) - the property names below match the JS pages.
// =====================================================================

// ---------- Who is calling (read from request headers by the controller) ----------
public class CrimeCaller
{
    public long LoginId { get; set; }        // X-Login-Id
    public int LocationId { get; set; }      // X-Location-Id
    public int LoginType { get; set; }       // X-Login-Type
    public int ProductId { get; set; }       // X-Product-Id (Info=50)
}

// ---------- Generic response ----------
public class CrimeResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public long? Id { get; set; }                // Crime_QuotationId
    public long? QuoteId { get; set; }           // Crime_QuoteId
    public string? QuoteNumber { get; set; }     // e.g. CRIME-2026-000001 (created on first save, never changed)
    public string? Url { get; set; }             // Generate Slip page url
}

// =====================================================================
//  CLIENT INFORMATION  (Entity + Company code / Company Name - same lookups as PEEI)
// =====================================================================

/// <summary>Entity dropdown item (ListedEntityMaster) - GET listed-entities.</summary>
public class CrimeListedEntityDto { public int Id { get; set; } public string ListedEntity { get; set; } = ""; }

/// <summary>Company of an entity (EntityMigrationMaster) - GET company-codes. Id = CoCode.</summary>
public class CrimeCompanyCodeDto { public string Id { get; set; } = ""; public string CompanyName { get; set; } = ""; }

/// <summary>Registered client found for the entity name (same procedure PEEI uses). 0 / 0 when the entity is not a registered client.</summary>
public class CrimeClientDto { public long ClientId { get; set; } public long GroupId { get; set; } public string ClientName { get; set; } = ""; }

// =====================================================================
//  MASTER PAGE
// =====================================================================

/// <summary>Coverage bullet from Crime_Coverage_Master (GET coverage-master).</summary>
public class CrimeCoverageMasterDto
{
    public int Id { get; set; }                  // Crime_CoverageId
    public int? ParentId { get; set; }           // null = main bullet, else sub-point of that bullet
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsDefault { get; set; } = true;  // pre-ticked on a new quotation
}

/// <summary>One coverage line selected / typed on the Master page (Crime_Quotation_Coverage).</summary>
public class CrimeCoverageLineDto
{
    public int? CoverageId { get; set; }         // null = custom (typed-in) line
    public int? ParentId { get; set; }
    public string Text { get; set; } = "";
    public int SortOrder { get; set; }
}

/// <summary>One annexure row of a location (Crime_Annexure_Detail).</summary>
public class CrimeAnnexureRowDto
{
    public string Description { get; set; } = "";
    public string? Remarks { get; set; }
}

/// <summary>A location as sent by / returned to the Master page (Crime_Location_Wise + its annexure rows + note).</summary>
public class CrimeLocationDto
{
    public long Id { get; set; }                         // DB id; negative / 0 = new (temporary id from the page)
    public string LocationNo { get; set; } = "";         // Crime_Location
    public string CompanyName { get; set; } = "";        // company chosen from the Client Information list
    public string InsuredName { get; set; } = "";
    public string BusinessDescription { get; set; } = "";
    public string Address { get; set; } = "";
    public string Territory { get; set; } = "";
    public decimal LimitOfIndemnity { get; set; }        // INR amount
    public string? LimitBasis { get; set; }              // "per claims & in aggregate"
    public string? LimitText { get; set; }               // "LOI :INR 25 Cr per claims & in aggregate"
    public string? Note { get; set; }                    // location note
    public List<CrimeAnnexureRowDto> Annexure { get; set; } = new();
}

/// <summary>POST quotation/save : header + policy + coverage + notes + ALL locations in one call.</summary>
public class CrimeQuotationRequest
{
    public long Id { get; set; }                         // Crime_QuotationId (0 = new)
    public long QuoteId { get; set; }                    // Crime_QuoteId     (0 = new)
    // ---- Client Information ----
    public int ListedEntityId { get; set; }              // Entity dropdown (ListedEntityMaster.ID)
    public List<string> CompanyCodes { get; set; } = new();   // ticked Company codes (CoCode)
    // ---- Policy details ----
    public string InsuredName { get; set; } = "";
    public string PolicyType { get; set; } = "Crime Insurance";
    public DateTime? PolicyFrom { get; set; }
    public DateTime? PolicyTo { get; set; }
    public List<CrimeCoverageLineDto> Coverage { get; set; } = new();
    public List<string> Notes { get; set; } = new();     // quotation level notes
    public List<CrimeLocationDto> Locations { get; set; } = new();
}

/// <summary>GET quotation : saved quotation for edit mode (locations come from GET locations).</summary>
public class CrimeQuotationLoadDto
{
    public long Id { get; set; }
    public long QuoteId { get; set; }
    public string QuoteNumber { get; set; } = "";
    public int ListedEntityId { get; set; }                       // Client Information : Entity
    public string CompanyCodeNames { get; set; } = "";            // stored text "CODE - Name, CODE - Name"
    public List<string> CompanyCodes { get; set; } = new();       // ticked codes (worked out by the service)
    public string InsuredName { get; set; } = "";
    public string PolicyType { get; set; } = "Crime Insurance";
    public DateTime? PolicyFrom { get; set; }
    public DateTime? PolicyTo { get; set; }
    public List<CrimeCoverageLineDto> Coverage { get; set; } = new();
    public List<string> Notes { get; set; } = new();
}

/// <summary>What the repository saves in ONE transaction (built by the service from CrimeQuotationRequest).</summary>
public class CrimeSavePackage
{
    public long QuotationId { get; set; }
    public long QuoteId { get; set; }
    // ---- Client Information ----
    public int EntityId { get; set; }
    public string EntityName { get; set; } = "";
    public string CompanyCodeNames { get; set; } = "";   // "CODE - Name, CODE - Name"  -> Crime_Cocode_CoName
    public string CompanyNames { get; set; } = "";       // "Name, Name"                -> Crime_CompanyName
    public string FirstCompanyCode { get; set; } = "";   // first ticked company code - used in the quote number (like PEEI)
    public CrimeClientDto Client { get; set; } = new();  // ClientId / GroupId (0 when the entity is not a registered client)
    public string InsuredName { get; set; } = "";
    public string Address { get; set; } = "";            // first location address (header copy)
    public string PolicyType { get; set; } = "Crime Insurance";
    public DateTime PolicyFrom { get; set; }
    public DateTime PolicyTo { get; set; }
    public List<CrimeCoverageLineDto> Coverage { get; set; } = new();
    public List<string> Notes { get; set; } = new();
    public List<CrimeLocationDto> Locations { get; set; } = new();
}

// =====================================================================
//  VIEW PAGE (quotation list)
// =====================================================================
public class CrimeQuoteListDto
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public string QuoteNumber { get; set; } = "";
    public DateTime? CreatedDate { get; set; }       // Generate Date + Time
    public DateTime? PolicyFrom { get; set; }
    public DateTime? PolicyTo { get; set; }
    public string InsuredName { get; set; } = "";    // comma separated (one per location)
    public string CreatedByName { get; set; } = "";
    public bool SlipGenerated { get; set; }          // Generate_Slip_Status
}

// =====================================================================
//  GENERATE SLIP PAGE
// =====================================================================

/// <summary>Raw header row for the slip (sp_get_Crime_Slip_Header) - the service turns it into CrimeSlipDto.</summary>
public class CrimeSlipHeaderRaw
{
    public string QuoteNumber { get; set; } = "";
    public string InsuredName { get; set; } = "";
    public string Address { get; set; } = "";
    public string PolicyType { get; set; } = "Crime Insurance";
    public DateTime? PolicyFrom { get; set; }
    public DateTime? PolicyTo { get; set; }
    public bool SlipGenerated { get; set; }
}

public class CrimeSlipCoverageDto
{
    public string Text { get; set; } = "";
    public bool IsSub { get; set; }                  // sub-point (indented)
}

public class CrimeSlipAnnexRowDto
{
    public int SrNo { get; set; }
    public string Description { get; set; } = "";
    public string Remarks { get; set; } = "";
}

public class CrimeSlipLocationDto
{
    public int SrNo { get; set; }
    public string InsuredName { get; set; } = "";
    public string BusinessDescription { get; set; } = "";
    public string Address { get; set; } = "";
    public string Territory { get; set; } = "";
    public string LimitOfIndemnity { get; set; } = "";   // already formatted text, e.g. "LOI :INR 25 Cr per claims & in aggregate"
    public List<CrimeSlipAnnexRowDto> Annexure { get; set; } = new();
    public string Note { get; set; } = "";
}

/// <summary>Everything the Generate Slip page / Excel / Word / PDF need (GET slip).</summary>
public class CrimeSlipDto
{
    public long QuoteId { get; set; }
    public string QuoteNumber { get; set; } = "";
    public long QuotationId { get; set; }
    public string InsuredName { get; set; } = "";
    public string PolicyType { get; set; } = "Crime Insurance";
    public string PolicyPeriod { get; set; } = "";       // "04/12/2025 - 03/12/2026"
    public List<CrimeSlipCoverageDto> Coverage { get; set; } = new();
    public List<CrimeSlipLocationDto> Locations { get; set; } = new();
    public List<string> Notes { get; set; } = new();     // quotation level notes
}

public class CrimeSlipActionRequest { public long QuoteId { get; set; } public long QuotationId { get; set; } }

public class CrimeSlipMailRequest : CrimeSlipActionRequest
{
    public string To { get; set; } = "";
    public string Cc { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public bool AttachExcel { get; set; } = true;
    public bool AttachPdf { get; set; } = true;
}

/// <summary>Active email recipient returned by the Send Mail popup group / address search.</summary>
public class CrimeEmailRecipientDto { public string EmailAddress { get; set; } = ""; public string GroupName { get; set; } = ""; public string DisplayName { get; set; } = ""; }