using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.Exceptions;
using ECommerce.Application.Services;
using ECommerce.Application.Tests.TestHelpers;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;
using static ECommerce.Application.Tests.TestHelpers.CommerceFixtures;
using CustomerWishlist = ECommerce.Domain.Entities.Wishlist;

namespace ECommerce.Application.Tests.Wishlist;

public sealed class WishlistServiceTests
{
    private const int Customer = 11;
    private const int OtherCustomer = 22;
    private const int WishlistId = 31;
    private const int ProductId = 7;
    private readonly IWishlistRepository _wishlists = Substitute.For<IWishlistRepository>();
    private readonly IProductRepository _products = Substitute.For<IProductRepository>();
    private readonly IGenericRepository<WishlistItem> _items = Substitute.For<IGenericRepository<WishlistItem>>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IPricingService _pricing = Substitute.For<IPricingService>();
    private readonly WishlistService _service;

    public WishlistServiceTests()
    {
        _unitOfWork.ExecuteWishlistMutationAsync(Arg.Any<int>(), Arg.Any<Func<Task>>())
            .Returns(call => call.Arg<Func<Task>>()());
        _service = new WishlistService(_wishlists, _products, _items, _unitOfWork, CreateMapper(), _pricing);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetWishlistAsync_WhenMissingOrEmpty_ReturnsEmptyWishlist(bool exists)
    {
        _wishlists.GetByUserIdAsync(Customer).Returns(exists ? NewWishlist() : null);
        _pricing.ReturnPrices();

        var result = await _service.GetWishlistAsync(Customer);

        Assert.Equal(exists ? WishlistId : (int?)null, result.Id);
        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalItems);
    }

    [Fact]
    public async Task GetWishlistAsync_WithSavedProducts_MapsAvailabilityAndCurrentPricing()
    {
        var first = Product(ProductId, stock: 0, price: 20m);
        first.Brand = "Audio brand";
        first.Images = [new ProductImage { Id = 1, ImageUrl = "https://example.test/alternative" },
            new ProductImage { Id = 2, IsPrimary = true, ImageUrl = "https://example.test/primary" }];
        var second = Product(8, stock: 3, price: 10m);
        second.Status = ProductStatus.Inactive;
        _wishlists.GetByUserIdAsync(Customer).Returns(NewWishlist(Line(first), Line(second)));
        _pricing.ReturnPrices((ProductId, Price(20m, 14m, 6m, "Sale")), (8, Price(10m, 10m)));

        var result = await _service.GetWishlistAsync(Customer);

        Assert.Equal(2, result.TotalItems);
        var active = Assert.Single(result.Items, item => item.ProductId == ProductId);
        Assert.Equal(("Product 7", "Audio brand", "https://example.test/primary", 20m, true, false),
            (active.ProductName, active.Brand, active.ImageUrl, active.Price, active.IsActive, active.IsInStock));
        Assert.Equal((20m, 14m, 6m, "Sale", true),
            (active.Pricing.OriginalPrice, active.Pricing.FinalPrice, active.Pricing.DiscountAmount, active.Pricing.DiscountName, active.Pricing.HasDiscount));
        var inactive = Assert.Single(result.Items, item => item.ProductId == 8);
        Assert.False(inactive.IsActive);
        Assert.True(inactive.IsInStock);
        Assert.False(inactive.Pricing.HasDiscount);
        await _pricing.Received(1).GetPricesAsync(Arg.Is<IEnumerable<Product>>(products =>
            products.Select(product => product.Id).Order().SequenceEqual(new[] { ProductId, 8 })));
    }

    [Theory]
    [InlineData(false, 5)]
    [InlineData(true, 0)]
    public async Task AddItemAsync_ForActiveProduct_SavesEvenWhenProductIsOutOfStock(bool hasWishlist, int stock)
    {
        var product = Product(ProductId, stock);
        _products.GetReadOnlyByIdAsync(ProductId).Returns(product);
        CustomerWishlist? stored = hasWishlist ? NewWishlist(Line(Product(8))) : null;
        _wishlists.GetByUserIdAsync(Customer).Returns(_ => stored);
        _wishlists.When(repo => repo.AddAsync(Arg.Any<CustomerWishlist>())).Do(call => stored = call.Arg<CustomerWishlist>());
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            // A persisted wishlist read includes the Product navigation for its new line.
            Assert.Single(stored!.Items, item => item.ProductId == ProductId).Product = product;
            return 1;
        });
        _pricing.ReturnPrices((ProductId, Price(20m, 15m, 5m, "Sale")), (8, Price(20m, 20m)));

        var result = await _service.AddItemAsync(Customer, ProductId);

        Assert.NotNull(stored);
        Assert.Equal(Customer, stored.UserId);
        Assert.Equal(hasWishlist ? 2 : 1, result.TotalItems);
        var item = Assert.Single(result.Items, line => line.ProductId == ProductId);
        Assert.Equal(stock > 0, item.IsInStock);
        Assert.True(item.IsActive);
        Assert.Equal(15m, item.Pricing.FinalPrice);
        await _wishlists.Received(hasWishlist ? 0 : 1).AddAsync(Arg.Any<CustomerWishlist>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddItemAsync_WithMissingOrInactiveProduct_ThrowsWithoutWriting(bool exists)
    {
        var product = Product(ProductId);
        product.Status = ProductStatus.Inactive;
        _products.GetReadOnlyByIdAsync(ProductId).Returns(exists ? product : null);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.AddItemAsync(Customer, ProductId));
        await AssertNoWritesAsync();
    }

    [Fact]
    public async Task AddItemAsync_WhenProductAlreadySaved_ConflictsWithoutAddingAnotherLine()
    {
        var product = Product(ProductId);
        var existing = Line(product);
        var wishlist = NewWishlist(existing);
        _products.GetReadOnlyByIdAsync(ProductId).Returns(product);
        _wishlists.GetByUserIdAsync(Customer).Returns(wishlist);

        await Assert.ThrowsAsync<ConflictException>(() => _service.AddItemAsync(Customer, ProductId));

        Assert.Same(existing, Assert.Single(wishlist.Items));
        await AssertNoWritesAsync();
    }

    [Fact]
    public async Task ItemExistsAsync_PassesBothCustomerAndProductToRepository()
    {
        _wishlists.ItemExistsAsync(Customer, ProductId).Returns(true);
        _wishlists.ItemExistsAsync(OtherCustomer, ProductId).Returns(false);

        Assert.True(await _service.ItemExistsAsync(Customer, ProductId));
        Assert.False(await _service.ItemExistsAsync(OtherCustomer, ProductId));
        await _wishlists.Received(1).ItemExistsAsync(Customer, ProductId);
        await _wishlists.Received(1).ItemExistsAsync(OtherCustomer, ProductId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RemoveItemAsync_WhenProductIsAbsentFromCustomerWishlist_ThrowsWithoutWriting(bool hasWishlist)
    {
        var other = NewWishlist(Line(Product(ProductId)));
        other.UserId = OtherCustomer;
        _wishlists.GetByUserIdAsync(OtherCustomer).Returns(other);
        _wishlists.GetByUserIdAsync(Customer).Returns(hasWishlist ? NewWishlist(Line(Product(8))) : null);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.RemoveItemAsync(Customer, ProductId));

        Assert.Equal(ProductId, Assert.Single(other.Items).ProductId);
        await _wishlists.Received(1).GetByUserIdAsync(Customer);
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RemoveOrClear_WhenLinesExist_DeletesOnlyRequestedProducts(bool clear)
    {
        var first = Line(Product(ProductId));
        var second = Line(Product(8));
        var wishlist = NewWishlist(first, second);
        _wishlists.GetByUserIdAsync(Customer).Returns(wishlist);

        if (clear)
        {
            await _service.ClearWishlistAsync(Customer);
            Assert.Empty(wishlist.Items);
        }
        else
        {
            await _service.RemoveItemAsync(Customer, ProductId);
            Assert.Same(second, Assert.Single(wishlist.Items));
        }

        _items.Received(1).Delete(first);
        _items.Received(clear ? 1 : 0).Delete(second);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClearWishlistAsync_WhenMissingOrEmpty_CompletesWithoutWrites(bool exists)
    {
        _wishlists.GetByUserIdAsync(Customer).Returns(exists ? NewWishlist() : null);

        await _service.ClearWishlistAsync(Customer);

        await AssertNoWritesAsync();
    }

    private async Task AssertNoWritesAsync()
    {
        await _wishlists.DidNotReceive().AddAsync(Arg.Any<CustomerWishlist>());
        _items.DidNotReceive().Delete(Arg.Any<WishlistItem>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private static CustomerWishlist NewWishlist(params WishlistItem[] items) => new()
    {
        Id = WishlistId, UserId = Customer, Items = items.ToList()
    };

    private static WishlistItem Line(Product product) => new()
    {
        Id = product.Id + 50, ProductId = product.Id, Product = product,
        AddedAt = new DateTime(2030, 1, 2, 0, 0, 0, DateTimeKind.Utc)
    };
}
