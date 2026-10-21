using ArronInsurance.Api.DTOs;

namespace ArronInsurance.Api.Services;

public interface IDashboardService
{
    Task<DashboardResponse> GetDashboardAsync(long userId, int loginType, int locationId);
    Task<CreateQuoteResponse> CreateQuoteAsync(CreateQuoteRequest request);

    Task<DashboardVisibilityDto> GetVisiblePanelUserWiseAsync(int userType,int userId,int locationId);
}
