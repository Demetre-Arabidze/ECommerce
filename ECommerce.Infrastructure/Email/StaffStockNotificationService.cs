using System.Globalization;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Email.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email;

internal sealed class StaffStockNotificationService(ApplicationDbContext db, IOptions<StaffNotificationSettings> settings,
    IOptions<EmailSettings> smtp, IOptions<EmailOutboxSettings> outboxSettings, StaffEmailOutbox outbox) : IStaffStockNotificationService
{
    public async Task<bool> TryStageAsync(StockMovement movement)
    {
        if (movement.NewStock >= movement.PreviousStock)
            return false;

        var configuration = settings.Value;
        var depleted = movement.NewStock == 0;
        var enabled = depleted ? configuration.OutOfStockEnabled : configuration.LowStockEnabled;
        if (!enabled || !configuration.CanDeliver(smtp, outboxSettings))
            return false;

        // Read the current threshold and status while the stock update still holds its write lock.
        var product = await db.Products.AsNoTracking()
            .Where(row => row.Id == movement.ProductId && row.Status == ProductStatus.Active)
            .Select(row => new { row.Name, row.MinimumStock })
            .SingleOrDefaultAsync();
        if (product is null || (!depleted &&
            (movement.PreviousStock <= product.MinimumStock || movement.NewStock > product.MinimumStock)))
            return false;

        var eventType = depleted ? "out-of-stock" : "low-stock";
        var title = depleted ? "Out of stock" : "Low stock";
        var productId = Format(movement.ProductId);
        outbox.Stage($"staff-stock:{Format(movement.Id)}:{eventType}", new NotificationEmailTemplateData(
            $"{title} for product #{productId}", "Hello,",
            depleted ? "This product has reached zero stock." : "This product has reached its low-stock threshold.",
            [new("Product ID", productId), new("Product name", product.Name), new("Previous stock", Format(movement.PreviousStock)),
                new("Current stock", Format(movement.NewStock)), new("Minimum stock", Format(product.MinimumStock))],
            new EmailTemplateAction("Manage inventory", $"/staff/inventory/{productId}")));
        return true;
    }

    private static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);
}
