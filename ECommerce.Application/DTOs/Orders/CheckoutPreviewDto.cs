using System.ComponentModel.DataAnnotations;
using ECommerce.Domain.Enums;

namespace ECommerce.Application.DTOs.Orders;

public sealed class CheckoutPreviewRequest
{
    [Range(1, int.MaxValue)]
    public int AddressId { get; init; }

    [EnumDataType(typeof(PaymentMethod))]
    public PaymentMethod PaymentMethod { get; init; } = PaymentMethod.CashOnDelivery;
}

public sealed record CheckoutLine(
    int ProductId, string ProductName, int Quantity, decimal UnitPrice, decimal FinalUnitPrice,
    int? DiscountId, string? DiscountName, decimal UnitDiscountAmount)
{
    public decimal TotalPrice => UnitPrice * Quantity;
    public decimal DiscountAmount => UnitDiscountAmount * Quantity;
    public decimal FinalTotalPrice => FinalUnitPrice * Quantity;
}

public sealed record PurchaseSnapshot(
    int AddressId, OrderShippingAddressDto ShippingAddress, PaymentMethod PaymentMethod, string Currency,
    IReadOnlyList<CheckoutLine> Items, decimal Subtotal, decimal DiscountAmount,
    decimal ShippingCost, decimal TaxAmount, decimal TotalAmount);

public sealed record CheckoutPreviewDto(PurchaseSnapshot Purchase, string ConfirmationToken, DateTimeOffset ExpiresAt);
