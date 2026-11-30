using ECommerce.Application.DTOs.Dashboard;

namespace ECommerce.Application.Contracts.Queries
{
    public interface IAdminDashboardQuery
    {
        Task<DashboardDto> GetSummaryAsync();
    }
}
