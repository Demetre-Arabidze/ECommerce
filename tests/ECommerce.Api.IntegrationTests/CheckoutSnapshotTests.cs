using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class CheckoutSnapshotTests(ApiFixture fixture)
{
    [Theory]
    [InlineData("substitution")]
    [InlineData("quantities")]
    [InlineData("offsetting prices")]
    [InlineData("discount identity")]
    [InlineData("address text")]
    [InlineData("selected address")]
    [InlineData("payment method")]
    [InlineData("cart addition")]
    [InlineData("deactivation")]
    [InlineData("stock")]
    public async Task ReviewedSnapshotRejectsChangedPurchaseBeforeWrites(string change)
    {
        var ct = TestContext.Current.CancellationToken;
        using var staff = await fixture.SignInAsync("StoreManager");
        var first = await staff.StockedProductAsync("First reviewed", price: 10m);
        var second = await staff.StockedProductAsync("Second reviewed", price: 10m);
        var substitute = change == "substitution" ? await staff.StockedProductAsync("Substitute", price: 10m) : null;
        var session = await fixture.RegisterCustomerAsync();
        using var customer = session.OpenClient();
        var address = await customer.CreateAddressAsync();
        var alternate = await customer.CreateAddressAsync();
        await customer.AddCartItemAsync(first.Id);
        var cart = await customer.AddCartItemAsync(second.Id);

        if (change == "discount identity")
        {
            await using var setup = fixture.OpenVerificationContext();
            setup.Discounts.Add(DiscountFor(first.Id, "Reviewed discount"));
            await setup.SaveChangesAsync(ct);
        }

        var preview = await customer.PreviewAsync(address.Id);
        var request = TestData.OrderRequest(preview);
        await using (var edit = fixture.OpenVerificationContext())
        {
            var rows = await edit.CartItems.Where(item => item.CartId == cart.Id).OrderBy(item => item.ProductId).ToListAsync(ct);
            switch (change)
            {
                case "substitution":
                    rows[0].ProductId = substitute!.Id;
                    break;
                case "quantities":
                    rows[0].Quantity++;
                    edit.CartItems.Remove(rows[1]);
                    break;
                case "offsetting prices":
                    (await edit.Products.SingleAsync(row => row.Id == first.Id, ct)).Price = 8m;
                    (await edit.Products.SingleAsync(row => row.Id == second.Id, ct)).Price = 12m;
                    break;
                case "discount identity":
                    (await edit.Discounts.SingleAsync(row => row.ProductId == first.Id, ct)).IsActive = false;
                    edit.Discounts.Add(DiscountFor(first.Id, "Replacement discount"));
                    break;
                case "address text":
                    (await edit.Addresses.SingleAsync(row => row.Id == address.Id, ct)).AddressLine = "Edited on SQL";
                    break;
                case "selected address":
                    request.AddressId = alternate.Id;
                    break;
                case "payment method":
                    request.PaymentMethod = PaymentMethod.Card;
                    break;
                case "cart addition":
                    rows[1].Quantity++;
                    break;
                case "deactivation":
                    (await edit.Products.SingleAsync(row => row.Id == first.Id, ct)).Status = ProductStatus.Inactive;
                    break;
                case "stock":
                    (await edit.Products.SingleAsync(row => row.Id == first.Id, ct)).Stock = 0;
                    break;
            }
            await edit.SaveChangesAsync(ct);
        }

        if (change is "substitution" or "quantities" or "offsetting prices" or "discount identity" or "address text" or "selected address")
        {
            var replacement = await customer.PreviewAsync(request.AddressId);
            Assert.Equal(preview.Purchase.TotalAmount, replacement.Purchase.TotalAmount);
        }

        using var rejected = await customer.PostAsJsonAsync("/api/orders", request, ct);
        if (change == "payment method") Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        else if (change is "deactivation" or "stock") Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        else await rejected.ExpectCheckoutConflictAsync("checkout_confirmation_required");

        await using var db = fixture.OpenVerificationContext();
        var substituteId = substitute?.Id;
        Assert.False(await db.Orders.AnyAsync(row => row.UserId == session.Id, ct));
        Assert.False(await db.StockMovements.AnyAsync(row => row.Type == StockMovementType.OrderPlaced
            && (row.ProductId == first.Id || row.ProductId == second.Id || row.ProductId == substituteId), ct));
        Assert.True(await db.CartItems.AnyAsync(row => row.CartId == cart.Id, ct));
    }

    private static Discount DiscountFor(int productId, string name) => new()
    {
        ProductId = productId, Name = name, Type = DiscountType.FixedAmount, Value = 1m, IsActive = true,
        StartDate = DateTime.UtcNow.AddMinutes(-5), EndDate = DateTime.UtcNow.AddMinutes(20)
    };
}
