using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Adresses;
using ECommerce.Application.DTOs.Cart;
using ECommerce.Application.DTOs.Inventory;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Application.DTOs.Products;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class CheckoutTests(ApiFixture fixture)
{
    private const int InitialStock = 7;
    private const int Quantity = 2;
    private const decimal UnitPrice = 19.99m;
    private static CancellationToken TestCancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CashOnDeliveryPersistsSnapshotsDeductsStockAndEmptiesCart()
    {
        using var staff = await fixture.SignInAsync("StoreManager");
        using var customer = fixture.CreateClient();
        var checkout = await PrepareCheckoutAsync(staff, customer);

        using var response = await customer.PostAsJsonAsync("/api/orders", checkout.Request(checkout.Cart.TotalPrice), TestCancellation);

        var order = await response.ReadAsync<OrderDto>(HttpStatusCode.Created);
        Assert.Equal(checkout.UserId, order.UserId);
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal(PaymentStatus.Pending, order.PaymentStatus);
        Assert.Equal(PaymentMethod.CashOnDelivery, order.PaymentMethod);
        Assert.Equal(checkout.Cart.TotalPrice, order.TotalAmount);
        Assert.Equal(39.98m, order.Subtotal);
        Assert.Equal(0m, order.DiscountAmount);
        Assert.Equal(0m, order.TaxAmount);
        Assert.Equal(0m, order.ShippingCost);
        Assert.Equal(checkout.Address.AddressLine, order.ShippingAddress.AddressLine);
        var responseItem = Assert.Single(order.Items);
        Assert.Equal(checkout.Product.Id, responseItem.ProductId);
        Assert.Equal(checkout.Product.Name, responseItem.ProductName);
        Assert.Equal(UnitPrice, responseItem.UnitPrice);
        Assert.Equal(Quantity, responseItem.Quantity);
        Assert.Equal(39.98m, responseItem.FinalTotalPrice);

        await using var db = fixture.OpenVerificationContext();
        var saved = await db.Orders.AsNoTracking().Include(entry => entry.Items).SingleAsync(entry => entry.Id == order.Id, TestCancellation);
        Assert.Equal(checkout.UserId, saved.UserId);
        Assert.Equal(PaymentMethod.CashOnDelivery, saved.PaymentMethod);
        Assert.Equal(39.98m, saved.TotalAmount);
        Assert.Equal(checkout.Address.RecipientName, saved.RecipientName);
        Assert.Equal(checkout.Address.PhoneNumber, saved.PhoneNumber);
        Assert.Equal(checkout.Address.AddressLine, saved.AddressLine);
        Assert.Equal(checkout.Address.City, saved.City);
        Assert.Equal(checkout.Address.PostalCode, saved.PostalCode);
        Assert.Equal(checkout.Address.Country, saved.Country);
        var savedItem = Assert.Single(saved.Items);
        Assert.Equal(checkout.Product.Id, savedItem.ProductId);
        Assert.Equal(checkout.Product.Name, savedItem.ProductName);
        Assert.Equal(UnitPrice, savedItem.UnitPrice);
        Assert.Equal(Quantity, savedItem.Quantity);
        Assert.Equal(39.98m, savedItem.TotalPrice);
        Assert.Equal(0m, savedItem.DiscountAmount);

        Assert.Equal(InitialStock - Quantity, await db.Products.Where(product => product.Id == checkout.Product.Id).Select(product => product.Stock).SingleAsync(TestCancellation));
        var movement = await db.StockMovements.AsNoTracking().SingleAsync(entry =>
            entry.ProductId == checkout.Product.Id && entry.Type == StockMovementType.OrderPlaced, TestCancellation);
        Assert.Equal(checkout.UserId, movement.PerformedByUserId);
        Assert.Equal(-Quantity, movement.QuantityChange);
        Assert.Equal(InitialStock, movement.PreviousStock);
        Assert.Equal(InitialStock - Quantity, movement.NewStock);
        Assert.False(await db.CartItems.AnyAsync(line => line.CartId == checkout.Cart.Id, TestCancellation));
        Assert.Empty((await customer.GetAsync<CartDto>("/api/cart")).Items);

        var path = $"/api/orders/my/{order.Id}";
        Assert.NotNull(response.Headers.Location);
        var location = new Uri(customer.BaseAddress!, response.Headers.Location);
        Assert.Equal(path, location.AbsolutePath, ignoreCase: true);
        var detail = await customer.GetAsync<OrderDto>(location.PathAndQuery);
        Assert.Equal(order.Id, detail.Id);
        Assert.Equal(checkout.UserId, detail.UserId);
        Assert.Equal(order.TotalAmount, detail.TotalAmount);
        Assert.Equal(responseItem.Id, Assert.Single(detail.Items).Id);
    }

    [Fact]
    public async Task MismatchedTotalConflictsWithoutCreatingOrderOrChangingStockOrCart()
    {
        using var staff = await fixture.SignInAsync("StoreManager");
        using var customer = fixture.CreateClient();
        var checkout = await PrepareCheckoutAsync(staff, customer);

        using var response = await customer.PostAsJsonAsync("/api/orders", checkout.Request(checkout.Cart.TotalPrice + 0.01m), TestCancellation);

        await response.ExpectCheckoutConflictAsync("checkout_confirmation_required",
            "Your order total has changed. Review the updated cart total before placing your order.");

        await using var db = fixture.OpenVerificationContext();
        Assert.False(await db.Orders.AnyAsync(order => order.UserId == checkout.UserId, TestCancellation));
        Assert.Equal(InitialStock, await db.Products.Where(product => product.Id == checkout.Product.Id).Select(product => product.Stock).SingleAsync(TestCancellation));
        var movement = await db.StockMovements.AsNoTracking().SingleAsync(entry => entry.ProductId == checkout.Product.Id, TestCancellation);
        Assert.Equal(StockMovementType.StockIn, movement.Type);
        var savedLine = await db.CartItems.AsNoTracking().SingleAsync(line => line.CartId == checkout.Cart.Id, TestCancellation);
        Assert.Equal(Assert.Single(checkout.Cart.Items).Id, savedLine.Id);
        Assert.Equal(checkout.Product.Id, savedLine.ProductId);
        Assert.Equal(Quantity, savedLine.Quantity);
        var cart = await customer.GetAsync<CartDto>("/api/cart");
        Assert.Equal(checkout.Cart.TotalPrice, cart.TotalPrice);
        Assert.Equal(savedLine.Id, Assert.Single(cart.Items).Id);
    }

    private static async Task<Checkout> PrepareCheckoutAsync(HttpClient staff, HttpClient customer)
    {
        var product = await staff.CreateProductAsync("Checkout product", UnitPrice);
        var stock = await staff.PostAsync<StockMovementDto>($"/api/inventory/{product.Id}/stock-in",
            new StockChangeDto { Quantity = InitialStock, Reason = "Integration opening stock" }, HttpStatusCode.OK);
        Assert.Equal(InitialStock, stock.NewStock);

        var session = await customer.RegisterAsync(ApiRequests.NewRegistration());
        customer.UseBearer(session.Token);
        var address = await customer.CreateAddressAsync();
        await customer.PostAsync<CartDto>("/api/cart/items", new AddCartItemDto
        {
            ProductId = product.Id,
            Quantity = Quantity
        }, HttpStatusCode.OK);

        var cart = await customer.GetAsync<CartDto>("/api/cart");
        Assert.NotNull(cart.Id);
        Assert.True(cart.CanCheckout);
        Assert.Equal(Quantity, cart.TotalItems);
        Assert.Equal(39.98m, cart.TotalPrice);
        var preview = await customer.PreviewAsync(address.Id);
        Assert.Equal(cart.TotalPrice, preview.Purchase.TotalAmount);
        Assert.Equal(address.AddressLine, preview.Purchase.ShippingAddress.AddressLine);
        Assert.Equal("GEL", preview.Purchase.Currency);
        return new Checkout(session.UserId, product, address, cart, preview);
    }

    private sealed record Checkout(int UserId, ProductDto Product, AddressDto Address, CartDto Cart, CheckoutPreviewDto Preview)
    {
        internal CreateOrderDto Request(decimal expectedTotal) => TestData.OrderRequest(Preview, expectedTotal);
    }
}
