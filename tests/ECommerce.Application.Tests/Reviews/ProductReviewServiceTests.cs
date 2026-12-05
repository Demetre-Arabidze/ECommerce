using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.ProductReviews;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using NSubstitute;
using static ECommerce.Application.Tests.Reviews.ReviewFixture;

namespace ECommerce.Application.Tests.Reviews;

public sealed class ProductReviewServiceTests
{
    private readonly ReviewFixture _fixture = new();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetPublicReviewsAsync_UsesPublicQueryAndMapsPage(bool hasReviews)
    {
        _fixture.ArrangeProduct();
        var review = Saved();
        _fixture.Reviews.GetPublicReviewsAsync(ProductId, 2, 5).Returns(new PagedResult<ProductReview>
        {
            Items = hasReviews ? [review] : [], TotalCount = hasReviews ? 11 : 0, PageNumber = 2, PageSize = 5
        });

        var result = await _fixture.Service.GetPublicReviewsAsync(ProductId, 2, 5);

        Assert.Equal((hasReviews ? 11 : 0, 2, 5), (result.TotalCount, result.PageNumber, result.PageSize));
        await _fixture.Reviews.Received(1).GetPublicReviewsAsync(ProductId, 2, 5);
        if (hasReviews)
        {
            var dto = Assert.IsType<ProductReviewDto>(Assert.Single(result.Items));
            Assert.Equal((ReviewId, ProductId, 5, "Original title", "Original comment", true),
                (dto.Id, dto.ProductId, dto.Rating, dto.Title, dto.Comment, dto.IsVerifiedPurchase));
            Assert.Equal(review.CreatedAt, dto.CreatedAt);
            Assert.True(result.HasNextPage);
        }
        else
        {
            Assert.Empty(result.Items);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetRatingSummaryAsync_PassesThroughRepositoryDistribution(bool hasReviews)
    {
        _fixture.ArrangeProduct();
        var summary = hasReviews ? new ProductRatingSummaryDto
        {
            AverageRating = 3.67m, TotalReviews = 3, FiveStarCount = 1, FourStarCount = 1, TwoStarCount = 1
        } : new ProductRatingSummaryDto();
        _fixture.Reviews.GetRatingSummaryAsync(ProductId).Returns(summary);

        var result = await _fixture.Service.GetRatingSummaryAsync(ProductId);

        var expected = hasReviews ? (3.67m, 3, 1, 1, 0, 1, 0) : (0m, 0, 0, 0, 0, 0, 0);
        Assert.Equal(expected, (result.AverageRating, result.TotalReviews, result.FiveStarCount, result.FourStarCount,
            result.ThreeStarCount, result.TwoStarCount, result.OneStarCount));
        await _fixture.Reviews.Received(1).GetRatingSummaryAsync(ProductId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task PublicReadsEligibilityAndCreation_RejectInactiveOrMissingProduct(bool? active)
    {
        _fixture.ArrangeProduct(active);

        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.GetPublicReviewsAsync(ProductId, 1, 10));
        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.GetRatingSummaryAsync(ProductId));
        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.CanReviewAsync(Customer, ProductId));
        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.CreateAsync(Customer, ProductId, Request()));

        Assert.Empty(_fixture.Reviews.ReceivedCalls());
        Assert.Empty(_fixture.Orders.ReceivedCalls());
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task GetPublicReviewsAsync_RejectsInvalidPaginationBeforeRepository(int page, int size)
    {
        await Assert.ThrowsAsync<BadRequestException>(() => _fixture.Service.GetPublicReviewsAsync(ProductId, page, size));
        Assert.Empty(_fixture.Products.ReceivedCalls());
        Assert.Empty(_fixture.Reviews.ReceivedCalls());
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    public async Task CanReviewAsync_RequiresDeliveredPurchaseAndNoExistingReview(bool duplicate, bool delivered, bool allowed)
    {
        _fixture.ArrangeProduct();
        _fixture.Reviews.GetByUserAndProductAsync(Customer, ProductId).Returns(duplicate ? Saved(hidden: true) : null);
        _fixture.Orders.HasDeliveredProductAsync(Customer, ProductId).Returns(delivered);

        var result = await _fixture.Service.CanReviewAsync(Customer, ProductId);

        Assert.Equal(allowed, result);
        await _fixture.Reviews.Received(1).GetByUserAndProductAsync(Customer, ProductId);
        await _fixture.Orders.Received(duplicate ? 0 : 1).HasDeliveredProductAsync(Customer, ProductId);
    }

    [Theory]
    [InlineData(" Title ", "Title")]
    [InlineData(" ", null)]
    public async Task CreateAsync_EligibleCustomer_SavesVerifiedVisibleReview(string title, string? expectedTitle)
    {
        _fixture.ArrangeProduct();
        _fixture.Reviews.GetByUserAndProductAsync(Customer, ProductId).Returns((ProductReview?)null);
        _fixture.Orders.HasDeliveredProductAsync(Customer, ProductId).Returns(true);
        ProductReview? inserted = null;
        _fixture.Reviews.When(repository => repository.AddAsync(Arg.Any<ProductReview>())).Do(call =>
        {
            inserted = call.Arg<ProductReview>();
            inserted.Id = ReviewId;
        });
        var request = Request();
        request.Title = title;

        var result = await _fixture.Service.CreateAsync(Customer, ProductId, request);

        var entity = Assert.IsType<ProductReview>(inserted);
        Assert.Equal((Customer, ProductId, 4, expectedTitle, "Useful review", false),
            (entity.UserId, entity.ProductId, entity.Rating, entity.Title, entity.Comment, entity.IsHidden));
        Assert.Equal((ReviewId, Customer, ProductId, 4, expectedTitle, "Useful review", false, true),
            (result.Id, result.UserId, result.ProductId, result.Rating, result.Title, result.Comment, result.IsHidden, result.IsVerifiedPurchase));
        await _fixture.Work.Received(1).ExecuteInTransactionAsync(Arg.Any<Func<Task>>());
        Received.InOrder(() =>
        {
            _ = _fixture.Reviews.GetByUserAndProductAsync(Customer, ProductId);
            _ = _fixture.Orders.HasDeliveredProductAsync(Customer, ProductId);
            _ = _fixture.Reviews.AddAsync(entity);
            _ = _fixture.Work.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateAsync_WithoutDeliveredPurchaseOrWithDuplicate_ConflictsBeforeWriting(bool duplicate)
    {
        _fixture.ArrangeProduct();
        _fixture.Reviews.GetByUserAndProductAsync(Customer, ProductId).Returns(duplicate ? Saved() : null);
        _fixture.Orders.HasDeliveredProductAsync(Customer, ProductId).Returns(false);

        await Assert.ThrowsAsync<ConflictException>(() => _fixture.Service.CreateAsync(Customer, ProductId, Request()));

        await _fixture.Orders.Received(duplicate ? 0 : 1).HasDeliveredProductAsync(Customer, ProductId);
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateOrUpdateAsync_WithInvalidRequest_RejectsBeforeRepository(bool update)
    {
        var request = Request();
        request.Comment = " ";
        Func<Task> write = update ? () => _fixture.Service.UpdateAsync(Customer, ProductId, request)
            : () => _fixture.Service.CreateAsync(Customer, ProductId, request);

        await Assert.ThrowsAsync<BadRequestException>(write);

        Assert.Empty(_fixture.Reviews.ReceivedCalls());
        Assert.Empty(_fixture.Work.ReceivedCalls());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetMyReviewAsync_ReturnsOnlyRepositoryMatchIncludingHiddenReview(bool found)
    {
        _fixture.Reviews.GetByUserAndProductAsync(Customer, ProductId).Returns(found ? Saved(hidden: true) : null);

        var result = await _fixture.Service.GetMyReviewAsync(Customer, ProductId);

        if (found)
        {
            Assert.NotNull(result);
            Assert.Equal((ReviewId, Customer, ProductId, true), (result.Id, result.UserId, result.ProductId, result.IsHidden));
        }
        else
        {
            Assert.Null(result);
        }
        await _fixture.Reviews.Received(1).GetByUserAndProductAsync(Customer, ProductId);
    }

    [Theory]
    [InlineData(false, " New title ", "New title")]
    [InlineData(true, " ", null)]
    public async Task UpdateAsync_ForOwnReview_TrimsContentAndPreservesVisibility(bool hidden, string title, string? expected)
    {
        var review = Saved(hidden);
        _fixture.Reviews.GetByUserAndProductAsync(Customer, ProductId).Returns(review);
        var request = Request();
        request.Title = title;

        var result = await _fixture.Service.UpdateAsync(Customer, ProductId, request);

        Assert.Equal((4, expected, "Useful review", hidden), (review.Rating, review.Title, review.Comment, review.IsHidden));
        Assert.Equal((Customer, ProductId, 4, expected, "Useful review", hidden),
            (result.UserId, result.ProductId, result.Rating, result.Title, result.Comment, result.IsHidden));
        Assert.NotNull(result.UpdatedAt);
        Assert.Empty(_fixture.Products.ReceivedCalls());
        await _fixture.Work.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateOrDeleteAsync_WithoutOwnReview_RejectsWithoutWriting(bool delete)
    {
        var other = Saved();
        other.UserId = OtherCustomer;
        _fixture.Reviews.GetByUserAndProductAsync(OtherCustomer, ProductId).Returns(other);
        _fixture.Reviews.GetByUserAndProductAsync(Customer, ProductId).Returns((ProductReview?)null);
        Func<Task> write = delete ? () => _fixture.Service.DeleteMyReviewAsync(Customer, ProductId)
            : () => _fixture.Service.UpdateAsync(Customer, ProductId, Request());

        await Assert.ThrowsAsync<NotFoundException>(write);

        Assert.Equal("Original comment", other.Comment);
        await _fixture.Reviews.Received(1).GetByUserAndProductAsync(Customer, ProductId);
        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public async Task DeleteMyReviewAsync_DeletesGivenOwnerMatchAndSaves()
    {
        var review = Saved(hidden: true);
        _fixture.Reviews.GetByUserAndProductAsync(Customer, ProductId).Returns(review);

        await _fixture.Service.DeleteMyReviewAsync(Customer, ProductId);

        Received.InOrder(() =>
        {
            _ = _fixture.Reviews.GetByUserAndProductAsync(Customer, ProductId);
            _fixture.Reviews.Delete(review);
            _ = _fixture.Work.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
    }
}
