namespace ArronInsurance.Api.DTOs;

public class DashboardResponse
{
    public bool Success { get; set; } = true;
    public string Message { get; set; } = "";
    public long UserId { get; set; }
    public int LoginType { get; set; }
    public int LocationId { get; set; }
    public string UserName { get; set; } = "";
    public DashboardVisibility Visibility { get; set; } = new();
    public DashboardCounts Counts { get; set; } = new();
    public List<ClientDto> Clients { get; set; } = new();
    public List<RenewalPolicyDto> RenewalPolicies { get; set; } = new();
    public List<ProspectiveClientDto> ProspectiveClients { get; set; } = new();
    public List<LostPolicyDto> LostPolicies { get; set; } = new();
    public List<MarketingRenewalDto> MarketingRenewals { get; set; } = new();
    public List<RenewedPolicyDto> RenewedPolicies { get; set; } = new();
    public List<MarketingReminderDto> MarketingReminders { get; set; } = new();
    public List<NewMarketingRequestDto> NewMarketingRequests { get; set; } = new();
}


public class DashboardVisibilityDto
{
    public bool RenewalVisible { get; set; }
    public bool FollowUpVisible { get; set; }
    public bool RenewedVisible { get; set; }
    public bool MarketingVisible { get; set; }
    public bool OtherVisible { get; set; }
}

public class DashboardVisibility
{
    public bool Renewal { get; set; }
    public bool FollowUp { get; set; }
    public bool Renewed { get; set; }
    public bool Marketing { get; set; }
    public bool Other { get; set; }
}

public class DashboardCounts
{
    public int Renewal { get; set; }
    public int Prospective { get; set; }
    public int Lost { get; set; }
    public int MarketingRenewal { get; set; }
    public int Renewed { get; set; }
    public int FollowUp { get; set; }
    public int NewMarketingRequest { get; set; }
    public int TotalRenewalNotification { get; set; }
}

public class ClientDto
{
    public long UserId { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public int UserType { get; set; }
    public string DisplayName => $"{FirstName} {LastName}".Trim();
}

public class RenewalPolicyDto
{
    public string InsuredName { get; set; } = "";
    public string Product { get; set; } = "";
    public decimal Premium { get; set; }
    public string PolicyEndDate { get; set; } = "";
}

public class ProspectiveClientDto
{
    public string Product { get; set; } = "";
    public string CreatedDate { get; set; } = "";
    public string InsuredName { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public string IntermediaryName { get; set; } = "";
    public string Url { get; set; } = "";
    public long QuotationId { get; set; }
    public long QuoteId { get; set; }
    public string Created { get; set; } = "";
}

public class LostPolicyDto
{
    public string InsurerName { get; set; } = "";
    public string Product { get; set; } = "";
    public decimal Premium { get; set; }
    public string PolicyEndDate { get; set; } = "";
    public string Created { get; set; } = "";
}

public class MarketingRenewalDto
{
    public string InsuredName { get; set; } = "";
    public string Product { get; set; } = "";
    public decimal Premium { get; set; }
    public string EndDate { get; set; } = "";
    public string UserName { get; set; } = "";
    public int LeftDays { get; set; }
}

public class RenewedPolicyDto
{
    public string Product { get; set; } = "";
    public string InsurerName { get; set; } = "";
    public string RenewDate { get; set; } = "";
    public string PolicyStartDate { get; set; } = "";
    public string PolicyEndDate { get; set; } = "";
    public decimal Premium { get; set; }
    public string Created { get; set; } = "";
    public string Url { get; set; } = "";
}

public class MarketingReminderDto
{
    public string ClientName { get; set; } = "";
    public string TentativeDate { get; set; } = "";
    public decimal TentativePremium { get; set; }
    public string NextFollowDate { get; set; } = "";
    public string UserName { get; set; } = "";
}

public class NewMarketingRequestDto
{
    public long CallId { get; set; }
    public string CallDate { get; set; } = "";
    public string ClientName { get; set; } = "";
    public string ClientGroupName { get; set; } = "";
    public string ClientType { get; set; } = "";
    public string PolicyType { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public string AssignedTo { get; set; } = "";
    public string AssignedDate { get; set; } = "";
    public int PolicyTypeId { get; set; }
    public long ClientId { get; set; }
    public string RawLogDetail { get; set; } = "";
    public string Status { get; set; } = "";
    public string RequestUrl { get; set; } = "";
    public List<string> PolicyCopies { get; set; } = new();
    public long QuotationId { get; set; }
    public long QuoteId { get; set; }
    public string PsId { get; set; } = "0";
}

public class CreateQuoteRequest
{
    public long MarketingClientId { get; set; }
    public string ClientType { get; set; } = "";
    public long UserId { get; set; }
    public long CallId { get; set; }
    public int PolicyTypeId { get; set; }
}

public class CreateQuoteResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public long ClientId { get; set; }
    public string RequestUrl { get; set; } = "";
}


//Dashboard



// =====================================================================
// LISTED ENTITY  (ListedEntityMaster + EntityMigrationMaster)
// =====================================================================
public class ListedEntityGroupDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Count { get; set; }
    public List<EntityMigrationDto> Entities { get; set; } = new();
}

public class EntityMigrationDto
{
    public long Id { get; set; }
    public string CoCode { get; set; } = "";
    public int ListedEntityId { get; set; }
    public string EntityName { get; set; } = "";
    public string AbexMigrationStatus { get; set; } = "";
    public string MigrationDate { get; set; } = "";
    public string Vertical { get; set; } = "";
    public string Servers { get; set; } = "";
    public string ListedStatus { get; set; } = "";
    public string Relationship { get; set; } = "";
    public long UploadedBy { get; set; }
    public string UploadedOn { get; set; } = "";
}

// =====================================================================
// AGEL - ALL PRODUCTS  (usp_GetAgelRfqPage / usp_GetAgelProductCounts)
// =====================================================================
public class ProductCountDto
{
    public string Product { get; set; } = "";
    public int Count { get; set; }
}

public class RfqItemDto
{
    public long RfqId { get; set; }
    public string RfqNo { get; set; } = "";
    public string InsuredName { get; set; } = "";
    public string Product { get; set; } = "";
    public string CreatedDate { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public string Status { get; set; } = "New";
}

public class AgelProductsResponse
{
    public bool Success { get; set; } = true;
    public string Message { get; set; } = "";
    public int Total { get; set; }
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
    public List<ProductCountDto> ProductCounts { get; set; } = new();

    // count per insured name (AEL, APSEZ, ATGL, AESL, APPL, APL, ACC, Ambuja, NDTV, Others)
    public List<ProductCountDto> EntityCounts { get; set; } = new();

    public List<RfqItemDto> Items { get; set; } = new();
}

// Result of usp_GetAgelProductCounts (one row)
public class AgelCountsDto
{
    public int CGL { get; set; }
    public int PEEI { get; set; }
    public int IAR { get; set; }
    public int Marine { get; set; }
    public int EAR { get; set; }
    public int SAT { get; set; }
    public int Total { get; set; }

    // entity (insured name) wise
    public int AEL { get; set; }
    public int APSEZ { get; set; }
    public int ATGL { get; set; }
    public int AESL { get; set; }
    public int APPL { get; set; }
    public int APL { get; set; }
    public int ACC { get; set; }
    public int Ambuja { get; set; }
    public int NDTV { get; set; }
    public int Others { get; set; }
}