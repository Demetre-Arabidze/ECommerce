using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Cart;
using ECommerce.Application.DTOs.Discounts;
using ECommerce.Application.Exceptions;
using ECommerce.Application.Services;
using ECommerce.Application.Tests.TestHelpers;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;
using static ECommerce.Application.Tests.TestHelpers.CommerceFixtures;
using CustomerCart = ECommerce.Domain.Entities.Cart;

namespace ECommerce.Application.Tests.Cart;

public sealed class CartServiceTests
{
    private const int Customer = 11;
    private const int OtherCustomer = 22;
    private const int CartId = 31;
    private const int ItemId = 51;
    private const int ProductId = 7;
    private readonly ICartRepository _carts = Substitute.For<ICartRepository>();
    private readonly IProductRepository _products = Substitute.For<IProductRepository>();
    private readonly IGenericRepository<CartItem> _items = Substitute.For<IGenericRepository<CartItem>>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IPricingService _pricing = Substitute.For<IPricingService>();
    private readonly CartService _service;

    public CartServiceTests()
    {
        _unitOfWork.ExecuteCartMutationAsync(Arg.Any<int>(), Arg.Any<Func<Task>>())
            .Returns(call => call.Arg<Func<Task>>()());
        _service = new CartService(_carts, _products, _items, _unitOfWork, CreateMapper(), _pricing);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetCartAsync_WithMissingOrEmptyCart_ReturnsEmptyNonCheckoutCart(bool exists)
    {
        _carts.GetByUserIdAsync(Customer).Returns(exists ? NewCart() : null);
        _pricing.ReturnPrices();

        var result = await _service.GetCartAsync(Customer);

        Assert.Equal(exists ? CartId : (int?)null, result.Id);
        Assert.Empty(result.Items);
        Assert.Equal((0L, 0m, 0m, 0m, false), (result.TotalItems, result.Subtotal, result.DiscountAmount, result.TotalPrice, result.CanCheckout));
    }

    [Fact]
    public async Task GetCartAsync_WithMultipleLines_MapsAuthoritativePricesTotalsAndPrimaryImage()
    {
        var headphones = Product(ProductId, price: 99m);
        headphones.Images = [new ProductImage { Id = 1, ImageUrl = "https://example.test/alternate" },
            new ProductImage { Id = 2, IsPrimary = true, DisplayOrder = 9, ImageUrl = "https://example.test/primary" }];
        var cable = Product(8, price: 5m);
        _carts.GetByUserIdAsync(Customer).Returns(NewCart(Line(headphones, 2), Line(cable, 3, ItemId + 1)));
        _pricing.ReturnPrices((7, Price(19.99m, 9.99m, 10m, "Sale")), (8, Price(5m, 5m)));

        var result = await _service.GetCartAsync(Customer);

        Assert.Equal((5L, 54.98m, 20m, 34.98m, true),
            (result.TotalItems, result.Subtotal, result.DiscountAmount, result.TotalPrice, result.CanCheckout));
        var item = Assert.Single(result.Items, line => line.ProductId == ProductId);
        Assert.Equal(("Product 7", 19.99m, 10m, 9.99m, 39.98m, 19.98m, "Sale", true),
            (item.ProductName, item.UnitPrice, item.UnitDiscountAmount, item.FinalUnitPrice, item.TotalPrice,
                item.FinalTotalPrice, item.DiscountName, item.HasDiscount));
        Assert.Equal("https://example.test/primary", item.ImageUrl);
        await _pricing.Received(1).GetPricesAsync(Arg.Is<IEnumerable<Product>>(products =>
            products.Select(product => product.Id).Order().SequenceEqual(new[] { ProductId, 8 })));
    }

    [Theory]
    [InlineData(ProductStatus.Inactive, 5)]
    [InlineData(ProductStatus.Active, 0)]
    [InlineData(ProductStatus.Active, 1)]
    public async Task GetCartAsync_WithUnavailableSavedProduct_DisablesCheckout(ProductStatus status, int stock)
    {
        var product = Product(ProductId, stock);
        product.Status = status;
        var available = Product(8);
        _carts.GetByUserIdAsync(Customer).Returns(NewCart(Line(product, 2), Line(available, 1, ItemId + 1)));
        _pricing.ReturnPrices((ProductId, Price(20m, 20m)), (8, Price(20m, 20m)));

        var result = await _service.GetCartAsync(Customer);

        Assert.False(result.CanCheckout);
        var unavailable = Assert.Single(result.Items, item => item.ProductId == ProductId);
        Assert.False(unavailable.IsAvailable);
        Assert.Equal(stock, unavailable.AvailableStock);
        Assert.True(Assert.Single(result.Items, item => item.ProductId == 8).IsAvailable);
    }

    [Fact]
    public async Task GetCartAsync_WhenPricingChanges_RefreshesSavedLinePricesOnNextRead()
    {
        _carts.GetByUserIdAsync(Customer).Returns(NewCart(Line(Product(ProductId), 2)));
        _pricing.GetPricesAsync(Arg.Any<IEnumerable<Product>>()).Returns(
            new Dictionary<int, ProductPricingDto> { [ProductId] = Price(20m, 18m, 2m, "Old sale") },
            new Dictionary<int, ProductPricingDto> { [ProductId] = Price(22m, 22m) });

        var before = await _service.GetCartAsync(Customer);
        var after = await _service.GetCartAsync(Customer);

        Assert.Equal((36m, 4m), (before.TotalPrice, before.DiscountAmount));
        Assert.Equal((44m, 0m), (after.TotalPrice, after.DiscountAmount));
        Assert.Null(Assert.Single(after.Items).DiscountName);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddItemAsync_WithNewLine_PersistsAtExactAvailableStockAndReturnsRefreshedPrice(bool hasCart)
    {
        var product = Product(ProductId, stock: 4);
        _products.GetReadOnlyByIdAsync(ProductId).Returns(product);
        CustomerCart? stored = hasCart ? NewCart(Line(Product(8), 1)) : null;
        _carts.GetByUserIdAsync(Customer).Returns(_ => stored);
        _carts.When(repo => repo.AddAsync(Arg.Any<CustomerCart>())).Do(call => stored = call.Arg<CustomerCart>());
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            // Simulate a reload with the new line's Product navigation populated by the repository.
            Assert.Single(stored!.Items, item => item.ProductId == ProductId).Product = product;
            return 1;
        });
        _pricing.ReturnPrices((ProductId, Price(24m, 20m, 4m, "Bundle")), (8, Price(20m, 20m)));

        var result = await _service.AddItemAsync(Customer, Add(4));

        Assert.NotNull(stored);
        Assert.Equal(Customer, stored.UserId);
        Assert.NotNull(stored.UpdatedAt);
        var line = Assert.Single(result.Items, item => item.ProductId == ProductId);
        Assert.Equal((4, 24m, 16m, 80m, true), (line.Quantity, line.UnitPrice, line.DiscountAmount, line.FinalTotalPrice, line.IsAvailable));
        Assert.Equal(hasCart ? 2 : 1, result.Items.Count);
        await _carts.Received(hasCart ? 0 : 1).AddAsync(Arg.Any<CustomerCart>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddItemAsync_WithExistingLine_MergesQuantityWithoutCreatingAnotherLine()
    {
        var product = Product(ProductId, stock: 5);
        var existing = Line(product, 2);
        var cart = NewCart(existing);
        _carts.GetByUserIdAsync(Customer).Returns(cart);
        _products.GetReadOnlyByIdAsync(ProductId).Returns(product);
        _pricing.ReturnPrices((ProductId, Price(20m, 20m)));

        var result = await _service.AddItemAsync(Customer, Add(3));

        Assert.Same(existing, Assert.Single(cart.Items));
        Assert.Equal((ItemId, 5L), (Assert.Single(result.Items).Id, result.TotalItems));
        await _carts.DidNotReceive().AddAsync(Arg.Any<CustomerCart>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(4, 5, 0)]
    [InlineData(4, 2, 3)]
    [InlineData(int.MaxValue, 1, int.MaxValue)]
    public async Task AddItemAsync_WhenTotalExceedsStock_LeavesCartUnchanged(int stock, int added, int saved)
    {
        var product = Product(ProductId, stock);
        var cart = saved == 0 ? NewCart() : NewCart(Line(product, saved));
        _carts.GetByUserIdAsync(Customer).Returns(cart);
        _products.GetReadOnlyByIdAsync(ProductId).Returns(product);

        await Assert.ThrowsAsync<ConflictException>(() => _service.AddItemAsync(Customer, Add(added)));

        Assert.Equal(saved, cart.Items.SingleOrDefault()?.Quantity ?? 0);
        Assert.Null(cart.UpdatedAt);
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddItemAsync_WithMissingOrInactiveProduct_ThrowsNotFoundWithoutWriting(bool exists)
    {
        var product = Product(ProductId);
        product.Status = ProductStatus.Inactive;
        _products.GetReadOnlyByIdAsync(ProductId).Returns(exists ? product : null);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.AddItemAsync(Customer, Add(1)));
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, -1)]
    [InlineData(true, 0)]
    [InlineData(true, -1)]
    [InlineData(false, 101)]
    [InlineData(true, 101)]
    public async Task WriteCart_WithInvalidQuantity_RejectsBeforeLookingUpCart(bool update, int quantity)
    {
        Func<Task> change = update ? () => Update(quantity) : () => _service.AddItemAsync(Customer, Add(quantity));

        await Assert.ThrowsAsync<BadRequestException>(change);

        Assert.Empty(_carts.ReceivedCalls());
        Assert.Empty(_products.ReceivedCalls());
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task UpdateItemAsync_ReplacesQuantityUpToAvailableStock(int quantity)
    {
        var line = Line(Product(ProductId), 3);
        _carts.GetByUserIdAsync(Customer).Returns(NewCart(line));
        _pricing.ReturnPrices((ProductId, Price(20m, 20m)));

        var result = await Update(quantity);

        Assert.Equal(quantity, line.Quantity);
        Assert.Equal(quantity, Assert.Single(result.Items).Quantity);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(ProductStatus.Active, 6)]
    [InlineData(ProductStatus.Inactive, 1)]
    public async Task UpdateItemAsync_WithUnavailableQuantityOrProduct_PreservesSavedLine(ProductStatus status, int requested)
    {
        var line = Line(Product(ProductId), 3);
        line.Product.Status = status;
        var cart = NewCart(line);
        _carts.GetByUserIdAsync(Customer).Returns(cart);

        await Assert.ThrowsAsync<ConflictException>(() => Update(requested));

        Assert.Equal(3, line.Quantity);
        Assert.Null(cart.UpdatedAt);
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task UpdateOrRemoveItem_WhenItemIsAbsentFromCustomerCart_ThrowsNotFound(bool update, bool hasCart)
    {
        var other = NewCart(Line(Product(ProductId), 2));
        other.UserId = OtherCustomer;
        _carts.GetByUserIdAsync(OtherCustomer).Returns(other);
        _carts.GetByUserIdAsync(Customer).Returns(hasCart ? NewCart() : null);
        Func<Task> change = update ? () => Update(1) : () => _service.RemoveItemAsync(Customer, ItemId);

        await Assert.ThrowsAsync<NotFoundException>(change);

        await _carts.Received(1).GetByUserIdAsync(Customer);
        Assert.Equal(2, Assert.Single(other.Items).Quantity);
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RemoveOrClear_WithSavedLines_DeletesOnlyRequestedLines(bool clear)
    {
        var first = Line(Product(ProductId), 2);
        var second = Line(Product(8), 1, ItemId + 1);
        var cart = NewCart(first, second);
        _carts.GetByUserIdAsync(Customer).Returns(cart);

        if (clear)
        {
            await _service.ClearCartAsync(Customer);
            Assert.Empty(cart.Items);
        }
        else
        {
            await _service.RemoveItemAsync(Customer, ItemId);
            Assert.Same(second, Assert.Single(cart.Items));
        }

        _items.Received(1).Delete(first);
        _items.Received(clear ? 1 : 0).Delete(second);
        Assert.NotNull(cart.UpdatedAt);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClearCartAsync_WhenEmptyOrMissing_CompletesWithoutWrites(bool exists)
    {
        _carts.GetByUserIdAsync(Customer).Returns(exists ? NewCart() : null);

        await _service.ClearCartAsync(Customer);

        await AssertNoWritesAsync();
    }

    [Fact]
    public async Task GetCartAsync_Cor08_LegacyAggregateAboveInt32RemainsReadable()
    {
        var first = Product(ProductId, int.MaxValue, 0.01m);
        var second = Product(8, 1, 0.01m);
        _carts.GetByUserIdAsync(Customer).Returns(NewCart(Line(first, int.MaxValue), Line(second, 1, ItemId + 1)));
        _pricing.ReturnPrices((ProductId, Price(0.01m, 0.01m)), (8, Price(0.01m, 0.01m)));

        var result = await _service.GetCartAsync(Customer);

        Assert.False(result.CanCheckout);
        Assert.Equal(2_147_483_648L, result.TotalItems);
        Assert.Equal(21_474_836.48m, result.TotalPrice);
        Assert.Equal("Each cart product must have between 1 and 100 units.", result.CheckoutLimitMessage);
        Assert.Equal(new[] { int.MaxValue, 1 }, result.Items.Select(item => item.Quantity));
    }

    private async Task AssertNoWritesAsync()
    {
        await _carts.DidNotReceive().AddAsync(Arg.Any<CustomerCart>());
        _items.DidNotReceive().Delete(Arg.Any<CartItem>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private Task<CartDto> Update(int quantity) => _service.UpdateItemAsync(Customer, ItemId, new UpdateCartItemDto { Quantity = quantity });

    private static AddCartItemDto Add(int quantity) => new() { ProductId = ProductId, Quantity = quantity };

    private static CustomerCart NewCart(params CartItem[] items) => new() { Id = CartId, UserId = Customer, Items = items.ToList() };

    private static CartItem Line(Product product, int quantity, int id = ItemId) => new()
    {
        Id = id, ProductId = product.Id, Product = product, Quantity = quantity
    };
}
