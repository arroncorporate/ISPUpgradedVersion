namespace ArronInsurance.Api.DTOs.AllRisk;

/// <summary>A department and product that can be associated with an All Risk transaction.</summary>
public sealed record AllRiskProductLookupDto(
    long DepartmentId,
    string DepartmentName,
    long ProductId,
    string ProductName);
