using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ECommerce.Application.DTOs.Orders;

namespace ECommerce.Application.Services;

public static class CheckoutFingerprint
{
    public static string Purchase(PurchaseSnapshot purchase) => Hash(writer =>
    {
        writer.Write("purchase-v1");
        writer.Write(purchase.AddressId);
        var address = purchase.ShippingAddress;
        writer.Write(address.RecipientName);
        writer.Write(address.PhoneNumber);
        writer.Write(address.AddressLine);
        writer.Write(address.City);
        writer.Write(address.PostalCode);
        writer.Write(address.Country);
        writer.Write((int)purchase.PaymentMethod);
        writer.Write(purchase.Currency);
        writer.Write(purchase.Items.Count);
        foreach (var line in purchase.Items.OrderBy(item => item.ProductId))
        {
            writer.Write(line.ProductId);
            writer.Write(line.ProductName);
            writer.Write(line.Quantity);
            WriteMoney(writer, line.UnitPrice);
            WriteMoney(writer, line.FinalUnitPrice);
            WriteMoney(writer, line.UnitDiscountAmount);
            writer.Write(line.DiscountId.HasValue);
            if (line.DiscountId is int discountId) writer.Write(discountId);
            writer.Write(line.DiscountName ?? string.Empty);
        }

        WriteMoney(writer, purchase.Subtotal);
        WriteMoney(writer, purchase.DiscountAmount);
        WriteMoney(writer, purchase.ShippingCost);
        WriteMoney(writer, purchase.TaxAmount);
        WriteMoney(writer, purchase.TotalAmount);
    });

    public static string Submission(CreateOrderDto request) => Hash(writer =>
    {
        writer.Write("submission-v1");
        writer.Write(request.AddressId);
        writer.Write((int)request.PaymentMethod);
        WriteMoney(writer, request.ExpectedTotalAmount!.Value);
        writer.Write(request.ConfirmationToken);
    });

    private static void WriteMoney(BinaryWriter writer, decimal value) =>
        writer.Write(value.ToString("G29", CultureInfo.InvariantCulture));

    private static string Hash(Action<BinaryWriter> write)
    {
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true))
        {
            write(writer);
        }
        return Convert.ToHexString(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
    }
}
