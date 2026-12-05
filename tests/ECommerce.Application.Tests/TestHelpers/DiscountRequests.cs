using ECommerce.Application.DTOs.Discounts;
using ECommerce.Domain.Enums;

namespace ECommerce.Application.Tests.TestHelpers;

internal static class DiscountRequests
{
    internal static SaveDiscountDto Valid() => new()
    {
        Name = "  Summer sale  ",
        Description = "  Selected electronics  ",
        Type = DiscountType.FixedAmount,
        Value = 12.34m,
        StartDate = new DateTimeOffset(2032, 5, 3, 10, 0, 0, TimeSpan.FromHours(4)),
        EndDate = new DateTimeOffset(2032, 5, 4, 13, 30, 0, TimeSpan.FromHours(2)),
        IsActive = true
    };
}
