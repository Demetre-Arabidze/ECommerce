using System.Globalization;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;

namespace ECommerce.Application.Services;

public sealed class OrderNotificationService(IOrderEmailRecipientLookup recipients, IEmailTemplateRenderer templates,
    IEmailOutbox outbox, IStaffOrderNotificationService staffNotifications)
    : IOrderNotificationService
{
    public async Task StagePlacedAsync(Order order)
    {
        await StageAsync(order, "placed", "Pending confirmation",
            "We received your order. Here is a summary of your purchase.", includePurchase: true);
        staffNotifications.StagePlaced(order);
    }

    public Task StageStatusChangeAsync(Order order) => order.Status switch
    {
        OrderStatus.Confirmed => StageAsync(order, "confirmed", "Confirmed", "Your order has been confirmed."),
        OrderStatus.Shipped => StageAsync(order, "shipped", "Shipped", "Your order has been shipped."),
        OrderStatus.Delivered => StageAsync(order, "delivered", "Delivered", "Your order has been delivered."),
        OrderStatus.Cancelled => StageAsync(order, "cancelled", "Cancelled", "Your order has been cancelled."),
        _ => Task.CompletedTask
    };

    private async Task StageAsync(Order order, string eventName, string status, string message, bool includePurchase = false)
    {
        var address = await recipients.FindEligibleAddressAsync(order.UserId);
        if (address is null)
            return;

        var orderNumber = order.Id.ToString(CultureInfo.InvariantCulture);
        var details = new List<EmailTemplateDetail> { new("Order number", $"#{orderNumber}"), new("Status", status) };
        if (includePurchase)
            AddPurchaseDetails(order, details);

        var rendered = templates.RenderNotification(new NotificationEmailTemplateData(
            $"Order #{orderNumber} {eventName}", "Hello,", message, details,
            new EmailTemplateAction("View your order", $"/orders/{orderNumber}")));
        outbox.Enqueue($"order:{orderNumber}:{eventName}",
            new EmailMessageDto(address, rendered.Subject, rendered.HtmlBody, IsHtml: true)
            {
                PlainTextAlternative = rendered.PlainTextBody
            });
    }

    private static void AddPurchaseDetails(Order order, List<EmailTemplateDetail> details)
    {
        foreach (var item in order.Items)
        {
            var quantity = item.Quantity.ToString(CultureInfo.InvariantCulture);
            var line = $"{quantity} × {Money(item.UnitPrice)}";
            if (item.DiscountAmount > 0m)
            {
                var discountName = string.IsNullOrWhiteSpace(item.DiscountName) ? string.Empty : $" ({item.DiscountName})";
                line += $"\nDiscount: {Money(item.DiscountAmount)}{discountName}";
            }
            details.Add(new EmailTemplateDetail(item.ProductName, $"{line}\nLine total: {Money(item.TotalPrice - item.DiscountAmount)}"));
        }

        details.AddRange([
            new("Subtotal", Money(order.Subtotal)),
            new("Discounts", Money(order.DiscountAmount)),
            new("Shipping", Money(order.ShippingCost)),
            new("Tax", Money(order.TaxAmount)),
            new("Total", Money(order.TotalAmount)),
            new("Payment method", order.PaymentMethod == PaymentMethod.CashOnDelivery ? "Cash on delivery" : order.PaymentMethod.ToString())
        ]);
    }

    private static string Money(decimal amount) => $"{amount.ToString("0.00", CultureInfo.InvariantCulture)} GEL";
}
