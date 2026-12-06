namespace ECommerce.Application;

public static class CommerceLimits
{
    public const int MaxUnitsPerProduct = 100;
    public const int MaxCartUnits = 1_000;
    public const int MaxCartProducts = 100;
    public const decimal MaxProductPrice = 999_999_999.99m;
    public const string MaxProductPriceText = "999999999.99";
    public const decimal MaxOrderSubtotal = MaxProductPrice;
    public const decimal MaxStoredMoney = 9_999_999_999_999_999.99m;
    public const string MaxStoredMoneyText = "9999999999999999.99";

    internal const string CartItemQuantityMessage = "Each cart product must have between 1 and 100 units.";
    internal const string SubtotalLimitMessage = "Order subtotal cannot exceed GEL 999,999,999.99.";

    internal static string? GetCartLimitMessage(IEnumerable<(long Quantity, decimal UnitPrice)> lines)
    {
        int products = 0;
        long units = 0;
        decimal subtotal = 0m;

        foreach (var (quantity, unitPrice) in lines)
        {
            if (quantity is < 1 or > MaxUnitsPerProduct)
                return CartItemQuantityMessage;
            if (++products > MaxCartProducts)
                return "A cart can contain up to 100 distinct products.";

            units += quantity;
            if (units > MaxCartUnits)
                return "A cart can contain up to 1,000 units.";

            if (unitPrice is < 0m or > MaxProductPrice)
                return "A cart item has an invalid price.";

            subtotal += unitPrice * quantity;
            if (subtotal > MaxOrderSubtotal)
                return SubtotalLimitMessage;
        }

        return null;
    }
}
