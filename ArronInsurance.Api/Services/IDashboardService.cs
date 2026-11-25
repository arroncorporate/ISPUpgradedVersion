using ArronInsurance.Api.DTOs;

namespace ArronInsurance.Api.Services;

public interface IDashboardService
{
    Task<DashboardResponse> GetDashboardAsync(long userId, int loginType, int locationId);
    Task<CreateQuoteResponse> CreateQuoteAsync(CreateQuoteRequest request);

    Task<DashboardVisibilityDto> GetVisiblePanelUserWiseAsync(int userType,int userId,int locationId);

    // Dashboard

    // AGEL - all products (usp_GetAgelRfqPage) - rights wise, optional entity (insured name) filter
    Task<AgelProductsResponse> GetAgelProductsAsync(long userId, string? search, string? product, string? entity, int pageNumber, int pageSize);

    // AGEL - counts per product + per entity + total (usp_GetAgelProductCounts) - rights wise
    Task<AgelProductsResponse> GetAgelSummaryAsync(long userId);
}
