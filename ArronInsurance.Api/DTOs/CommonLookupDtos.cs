namespace ArronInsurance.Api.DTOs.Marine;

/// <summary>A company selectable under a listed entity.</summary>
public sealed record CompanyLookupDto(long Id, string EntityName, string CoCode);

/// <summary>An insurance company available for selection.</summary>
public sealed record InsuranceCompanyLookupDto(long Id, string CompanyName);
