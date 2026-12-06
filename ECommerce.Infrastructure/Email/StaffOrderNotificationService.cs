using System.Globalization;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Email.Outbox;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email;

internal sealed class StaffOrderNotificationService(IOptions<StaffNotificationSettings> settings, IOptions<EmailSettings> smtp,
    IOptions<EmailOutboxSettings> outboxSettings, StaffEmailOutbox outbox) : IStaffOrderNotificationService
{
    public void StagePlaced(Order order)
    {
        var configuration = settings.Value;
        if (!configuration.NewOrderEnabled || !configuration.CanDeliver(smtp, outboxSettings))
            return;

        var orderNumber = order.Id.ToString(CultureInfo.InvariantCulture);
        var itemCount = order.Items.Sum(item => (long)item.Quantity).ToString(CultureInfo.InvariantCulture);
        var total = order.TotalAmount.ToString("0.00", CultureInfo.InvariantCulture);
        var paymentMethod = order.PaymentMethod == PaymentMethod.CashOnDelivery ? "Cash on delivery" : order.PaymentMethod.ToString();
        outbox.Stage($"staff-order:{orderNumber}:placed", new NotificationEmailTemplateData(
            $"New order #{orderNumber}", "Hello,", "A new order is ready for staff review.",
            [new("Order number", $"#{orderNumber}"), new("Item count", itemCount), new("Total", $"{total} GEL"),
                new("Order status", order.Status.ToString()), new("Payment method", paymentMethod), new("Payment status", order.PaymentStatus.ToString())],
            new EmailTemplateAction("View order in staff dashboard", $"/staff/orders/{orderNumber}")));
    }
}
