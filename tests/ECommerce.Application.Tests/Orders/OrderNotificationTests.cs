using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Application.Services;
using ECommerce.Domain.Enums;
using NSubstitute;
using static ECommerce.Application.Tests.Orders.OrderFixture;

namespace ECommerce.Application.Tests.Orders;

public sealed class OrderNotificationTests
{
    private const string CustomerEmail = "owner@example.test";
    private readonly IOrderEmailRecipientLookup _recipients = Substitute.For<IOrderEmailRecipientLookup>();
    private readonly IEmailTemplateRenderer _templates = Substitute.For<IEmailTemplateRenderer>();
    private readonly IEmailOutbox _outbox = Substitute.For<IEmailOutbox>();
    private readonly IStaffOrderNotificationService _staff = Substitute.For<IStaffOrderNotificationService>();
    private readonly OrderNotificationService _service;

    public OrderNotificationTests()
    {
        _recipients.FindEligibleAddressAsync(Customer).Returns(CustomerEmail);
        _templates.RenderNotification(Arg.Any<NotificationEmailTemplateData>()).Returns(call =>
            new RenderedEmailTemplate(call.Arg<NotificationEmailTemplateData>().Title, "Rendered text", "<p>Rendered HTML</p>"));
        _service = new(_recipients, _templates, _outbox, _staff);
    }

    [Fact]
    public async Task PlacementUsesPurchaseSnapshotsAndTheAccountRecipient()
    {
        var order = HistoricalOrder();
        order.ShippingCost = 4m;
        order.TaxAmount = 2m;
        order.TotalAmount = 36m;

        await _service.StagePlacedAsync(order);

        var template = Assert.IsType<NotificationEmailTemplateData>(Assert.Single(_templates.ReceivedCalls()).GetArguments()[0]);
        Assert.Equal($"Order #{OrderId} placed", template.Title);
        Assert.Equal(new EmailTemplateAction("View your order", $"/orders/{OrderId}"), template.Action);
        var details = Assert.IsAssignableFrom<IReadOnlyList<EmailTemplateDetail>>(template.Details).ToDictionary(detail => detail.Label, detail => detail.Value);
        Assert.Equal($"#{OrderId}", details["Order number"]);
        Assert.Equal("Pending confirmation", details["Status"]);
        Assert.Equal("2 × 20.00 GEL\nDiscount: 10.00 GEL (Original promotion)\nLine total: 30.00 GEL", details["Original product"]);
        Assert.Equal("40.00 GEL", details["Subtotal"]);
        Assert.Equal("10.00 GEL", details["Discounts"]);
        Assert.Equal("4.00 GEL", details["Shipping"]);
        Assert.Equal("2.00 GEL", details["Tax"]);
        Assert.Equal("36.00 GEL", details["Total"]);
        Assert.Equal("Cash on delivery", details["Payment method"]);
        Assert.DoesNotContain(details.Values, value => value.Contains("99.00") || value.Contains("Original address"));
        await _recipients.Received(1).FindEligibleAddressAsync(Customer);
        _outbox.Received(1).Enqueue($"order:{OrderId}:placed", new EmailMessageDto(CustomerEmail, template.Title, "<p>Rendered HTML</p>", true)
        {
            PlainTextAlternative = "Rendered text"
        });
        _staff.Received(1).StagePlaced(order);
    }

    [Theory]
    [InlineData(OrderStatus.Confirmed, "confirmed", "Confirmed")]
    [InlineData(OrderStatus.Shipped, "shipped", "Shipped")]
    [InlineData(OrderStatus.Delivered, "delivered", "Delivered")]
    [InlineData(OrderStatus.Cancelled, "cancelled", "Cancelled")]
    public async Task NotifiableStatusUsesAnEventSpecificKeyAndOnlyOrderStatusDetails(OrderStatus status, string eventName, string label)
    {
        await _service.StageStatusChangeAsync(HistoricalOrder(status));

        var template = Assert.IsType<NotificationEmailTemplateData>(Assert.Single(_templates.ReceivedCalls()).GetArguments()[0]);
        Assert.Equal($"Order #{OrderId} {eventName}", template.Title);
        Assert.Equal(new EmailTemplateAction("View your order", $"/orders/{OrderId}"), template.Action);
        Assert.Equal(new[] { new EmailTemplateDetail("Order number", $"#{OrderId}"), new EmailTemplateDetail("Status", label) }, template.Details);
        _outbox.Received(1).Enqueue($"order:{OrderId}:{eventName}", Arg.Is<EmailMessageDto>(message => message.RecipientAddress == CustomerEmail));
        Assert.Empty(_staff.ReceivedCalls());
    }

    [Theory]
    [InlineData(OrderStatus.Pending)]
    [InlineData(OrderStatus.Processing)]
    public async Task OtherStatusesSkipRecipientLookupAndRendering(OrderStatus status)
    {
        await _service.StageStatusChangeAsync(HistoricalOrder(status));

        Assert.Empty(_recipients.ReceivedCalls());
        Assert.Empty(_templates.ReceivedCalls());
        Assert.Empty(_outbox.ReceivedCalls());
    }

    [Fact]
    public async Task IneligibleCustomerSkipsCustomerEmailAndStillStagesStaffNotification()
    {
        _recipients.FindEligibleAddressAsync(Customer).Returns((string?)null);

        var order = HistoricalOrder();
        await _service.StagePlacedAsync(order);

        Assert.Empty(_templates.ReceivedCalls());
        Assert.Empty(_outbox.ReceivedCalls());
        _staff.Received(1).StagePlaced(order);
    }
}
