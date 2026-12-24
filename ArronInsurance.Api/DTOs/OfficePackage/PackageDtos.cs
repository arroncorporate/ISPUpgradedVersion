namespace ArronInsurance.Api.DTOs.OfficePackage;

// DTOs shared by the Office Package and Household policies.
// JSON names match the objects built by officepackage-premium-calc.js.
// Strings are nullable so that an empty box is not rejected by model binding.

public sealed class PackageRiskDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal Rate { get; set; }
    public string Item { get; set; } = "";
    public bool Eq { get; set; }
    public bool Stfi { get; set; }
    public string? EqSource { get; set; }
}

public sealed record PackageAddonMasterDto(int Id, string Name, string Limit);

public sealed record PackageClauseDto(int Id, string Name);

public sealed class PackageMastersDto
{
    public List<PackageRiskDto> Risks { get; set; } = [];
    public List<PackageAddonMasterDto> Addons { get; set; } = [];
    public List<PackageClauseDto> Clauses { get; set; } = [];
    public decimal GstRate { get; set; }
}

public sealed class PackageNewRiskRequest
{
    public string? Name { get; set; }
    public decimal Rate { get; set; }
    public string? Item { get; set; }
    public bool Eq { get; set; }
    public bool Stfi { get; set; }
    public string? EqSource { get; set; }
    public decimal StfiRate { get; set; }
}

public sealed record PackageLocationRateDto(string Zone, decimal EqRate, decimal StfiRate);

public sealed class PackageItemDto
{
    public string? Detail { get; set; }
    public decimal Si { get; set; }
    public decimal Rate { get; set; }
    public decimal Disc { get; set; }
    public decimal Premium { get; set; }
    public decimal FinalPremium { get; set; }
    public string? FileName { get; set; }
    public string? FilePath { get; set; }
}

public sealed class PackageSectionDto
{
    public int SectionNo { get; set; }
    public int RiskId { get; set; }
    public string? RiskName { get; set; }
    public string? Location { get; set; }
    public int? StateId { get; set; }
    public string? StateName { get; set; }
    public int? DistrictId { get; set; }
    public string? DistrictName { get; set; }
    public string? Zone { get; set; }
    public bool EqOn { get; set; }
    public decimal EqRate { get; set; }
    public decimal EqPremium { get; set; }
    public bool StfiOn { get; set; }
    public decimal StfiRate { get; set; }
    public decimal StfiPremium { get; set; }
    public List<PackageItemDto> Items { get; set; } = [];
}

public sealed class PackageAddonDto
{
    public int Id { get; set; }
    public string? Name { get; set; }
    public string? Limit { get; set; }
    public string? Remarks { get; set; }
}

public class PackageSaveRequest
{
    public int ProductId { get; set; }
    public string? QuotePrefix { get; set; }
    public long? QuoteId { get; set; }
    public long? QuotationId { get; set; }

    public long EntityId { get; set; }
    public string? EntityName { get; set; }
    public List<long> CompanyIds { get; set; } = [];
    public string? InsuredName { get; set; }
    public string? Address { get; set; }
    public string? Mobile { get; set; }
    public string? Email { get; set; }
    public List<string> AdditionalInsured { get; set; } = [];
    public List<string> Hypothication { get; set; } = [];

    public DateTime? InceptionDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public int InsurerId { get; set; }
    public string? InsurerName { get; set; }
    public string? Excess { get; set; }

    public List<PackageSectionDto> Sections { get; set; } = [];
    public List<PackageAddonDto> Addons { get; set; } = [];
    public List<int> ClauseIds { get; set; } = [];
}

public sealed class PackageQuotationDto : PackageSaveRequest
{
    public string QuoteNumber { get; set; } = "";
    public DateTime CreatedOn { get; set; }
    public List<string> Clauses { get; set; } = [];
    public decimal TotalSumInsured { get; set; }
    public decimal BasePremium { get; set; }
    public decimal EqPremium { get; set; }
    public decimal StfiPremium { get; set; }
    public decimal TotalPremium { get; set; }
    public decimal GstRate { get; set; }
    public decimal GstAmount { get; set; }
    public decimal PremiumPayable { get; set; }
}

public sealed record PackageSaveResult(long QuoteId, long QuotationId, string QuoteNumber);

public sealed class PackageListFilter
{
    public int ProductId { get; set; }
    public int? Month { get; set; }
    public int? Year { get; set; }
    public string? InsuredName { get; set; }
    public DateTime? GenerateDate { get; set; }
    public bool MatchAll { get; set; }
}

public sealed class PackageListDetailDto
{
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public string InsurerName { get; set; } = "";
    public DateTime ModifiedOn { get; set; }
    public decimal TotalSumInsured { get; set; }
    public decimal TotalPremium { get; set; }
    public decimal GstAmount { get; set; }
    public decimal PremiumPayable { get; set; }
}

public sealed class PackageListDto
{
    public long QuoteId { get; set; }
    public string QuoteNumber { get; set; } = "";
    public DateTime CreatedOn { get; set; }
    public string InsuredName { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public long LatestQuotationId { get; set; }
    public decimal PremiumPayable { get; set; }
    public bool SlipGenerated { get; set; }
    public bool PlacementGenerated { get; set; }
    public List<PackageListDetailDto> Details { get; set; } = [];
}

public sealed record PackageFileDto(string FileName, string FilePath);
