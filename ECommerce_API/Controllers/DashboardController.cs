using ECommerce.Application.Contracts.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin,StoreManager")]
    public class DashboardController : ControllerBase
    {
        private readonly IAdminDashboardQuery _dashboardQuery;

        public DashboardController(
            IAdminDashboardQuery dashboardQuery)
        {
            _dashboardQuery = dashboardQuery;
        }

        [HttpGet("summary")]
        public async Task<IActionResult> GetSummary()
        {
            var dashboard = await _dashboardQuery
                .GetSummaryAsync();

            return Ok(dashboard);
        }
    }
}
