using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.ProductReviews;
using ECommerce.Application.Services;
using ECommerce.Application.Tests.TestHelpers;
using ECommerce.Domain.Entities;
using NSubstitute;

namespace ECommerce.Application.Tests.Products;

internal sealed class ProductFixture
{
    internal const int ProductId = 7;
    internal IProductRepository Products { get; } = Substitute.For<IProductRepository>();
    internal IGenericRepository<Category> Categories { get; } = Substitute.For<IGenericRepository<Category>>();
    internal IGenericRepository<ProductImage> Images { get; } = Substitute.For<IGenericRepository<ProductImage>>();
    internal IGenericRepository<ProductSpecification> Specifications { get; } = Substitute.For<IGenericRepository<ProductSpecification>>();
    internal IUnitOfWork Work { get; } = Substitute.For<IUnitOfWork>();
    internal IPricingService Pricing { get; } = Substitute.For<IPricingService>();
    internal IProductReviewRepository Reviews { get; } = Substitute.For<IProductReviewRepository>();
    internal ProductService Service { get; }

    internal ProductFixture()
    {
        Work.ExecuteProductImageMutationAsync(Arg.Any<int>(), Arg.Any<Func<Task>>()).Returns(call => call.Arg<Func<Task>>()());
        Service = new(Products, Categories, Images, Specifications, Work, CommerceFixtures.CreateMapper(), Pricing, Reviews);
    }

    internal void ArrangeDetailEnrichment(int id = ProductId)
    {
        Pricing.GetPriceAsync(Arg.Is<Product>(product => product.Id == id))
            .Returns(CommerceFixtures.Price(19.99m, 14.99m, 5m, "Launch"));
        Reviews.GetRatingSummaryAsync(id).Returns(new ProductRatingSummaryDto { AverageRating = 4.25m, TotalReviews = 8 });
    }

    internal async Task AssertNoWritesAsync()
    {
        await Products.DidNotReceive().AddAsync(Arg.Any<Product>());
        Products.DidNotReceive().Update(Arg.Any<Product>());
        Products.DidNotReceive().Delete(Arg.Any<Product>());
        await Images.DidNotReceive().AddAsync(Arg.Any<ProductImage>());
        Images.DidNotReceive().Delete(Arg.Any<ProductImage>());
        await Specifications.DidNotReceive().AddAsync(Arg.Any<ProductSpecification>());
        Specifications.DidNotReceive().Delete(Arg.Any<ProductSpecification>());
        await Work.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
