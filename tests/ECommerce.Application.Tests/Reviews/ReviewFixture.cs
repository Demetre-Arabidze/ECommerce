using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.DTOs.ProductReviews;
using ECommerce.Application.Services;
using ECommerce.Application.Tests.TestHelpers;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;

namespace ECommerce.Application.Tests.Reviews;

internal sealed class ReviewFixture
{
    internal const int Customer = 11;
    internal const int OtherCustomer = 22;
    internal const int ProductId = 7;
    internal const int ReviewId = 51;
    internal IProductReviewRepository Reviews { get; } = Substitute.For<IProductReviewRepository>();
    internal IProductRepository Products { get; } = Substitute.For<IProductRepository>();
    internal IOrderRepository Orders { get; } = Substitute.For<IOrderRepository>();
    internal IUnitOfWork Work { get; } = Substitute.For<IUnitOfWork>();
    internal ProductReviewService Service { get; }

    internal ReviewFixture()
    {
        Work.RunTransactionCallbacks();
        Service = new(Reviews, Products, Orders, Work, CommerceFixtures.CreateMapper());
    }

    internal void ArrangeProduct(bool? active = true)
    {
        var product = CommerceFixtures.Product(ProductId);
        product.Status = active == false ? ProductStatus.Inactive : ProductStatus.Active;
        Products.GetReadOnlyByIdAsync(ProductId).Returns(active.HasValue ? product : null);
        Products.ExistsAsync(ProductId).Returns(active.HasValue);
    }

    internal static ProductReview Saved(bool hidden = false) => new()
    {
        Id = ReviewId, ProductId = ProductId, UserId = Customer, Rating = 5, Title = "Original title",
        Comment = "Original comment", IsHidden = hidden, CreatedAt = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc)
    };

    internal static SaveProductReviewDto Request() => new() { Rating = 4, Title = " Title ", Comment = " Useful review " };

    internal async Task AssertNoWritesAsync()
    {
        await Reviews.DidNotReceive().AddAsync(Arg.Any<ProductReview>());
        Reviews.DidNotReceive().Delete(Arg.Any<ProductReview>());
        await Work.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
