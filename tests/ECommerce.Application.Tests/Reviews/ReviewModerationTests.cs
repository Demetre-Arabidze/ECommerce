using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.ProductReviews;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using NSubstitute;
using static ECommerce.Application.Tests.Reviews.ReviewFixture;

namespace ECommerce.Application.Tests.Reviews;

public sealed class ReviewModerationTests
{
    private readonly ReviewFixture _fixture = new();

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetAdminReviewsAsync_ForInactiveProduct_PassesVisibilityAndPaging(bool? hidden)
    {
        _fixture.ArrangeProduct(active: false);
        _fixture.Reviews.GetAdminReviewsAsync(ProductId, hidden, 2, 5).Returns(new PagedResult<ProductReview>
        {
            Items = [Saved(hidden ?? true)], TotalCount = 7, PageNumber = 2, PageSize = 5
        });

        var result = await _fixture.Service.GetAdminReviewsAsync(ProductId, hidden, 2, 5);

        Assert.Equal((7, 2, 5, true, false),
            (result.TotalCount, result.PageNumber, result.PageSize, result.HasPreviousPage, result.HasNextPage));
        var item = Assert.Single(result.Items);
        Assert.Equal((ReviewId, Customer, ProductId, hidden ?? true, true, "Original comment"),
            (item.Id, item.UserId, item.ProductId, item.IsHidden, item.IsVerifiedPurchase, item.Comment));
        await _fixture.Reviews.Received(1).GetAdminReviewsAsync(ProductId, hidden, 2, 5);
    }

    [Fact]
    public async Task GetAdminReviewsAsync_ForMissingProduct_DoesNotReadReviews()
    {
        _fixture.Products.ExistsAsync(ProductId).Returns(false);

        await Assert.ThrowsAsync<NotFoundException>(() => _fixture.Service.GetAdminReviewsAsync(ProductId, null, 1, 10));
        Assert.Empty(_fixture.Reviews.ReceivedCalls());
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task UpdateVisibilityAsync_PreservesCustomerContentAndSavesOnlyChanges(bool before, bool after)
    {
        var review = Saved(before);
        review.UpdatedAt = new DateTime(2030, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        var previousEdit = review.UpdatedAt;
        _fixture.Reviews.GetForUpdateAsync(ReviewId).Returns(review);

        var result = await _fixture.Service.UpdateVisibilityAsync(ReviewId, new UpdateReviewVisibilityDto { IsHidden = after });

        Assert.Equal(after, review.IsHidden);
        Assert.Equal((after, 5, "Original title", "Original comment", previousEdit),
            (result.IsHidden, result.Rating, result.Title, result.Comment, result.UpdatedAt));
        Assert.Equal((5, "Original title", "Original comment"), (review.Rating, review.Title, review.Comment));
        await _fixture.Work.Received(before == after ? 0 : 1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateVisibilityAsync_RequiresExplicitChoiceBeforeRepositoryCall()
    {
        await Assert.ThrowsAsync<BadRequestException>(() =>
            _fixture.Service.UpdateVisibilityAsync(ReviewId, new UpdateReviewVisibilityDto()));
        Assert.Empty(_fixture.Reviews.ReceivedCalls());
        await _fixture.AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateVisibilityOrDeleteReviewAsync_WhenMissing_ThrowsWithoutSaving(bool delete)
    {
        _fixture.Reviews.GetForUpdateAsync(ReviewId).Returns((ProductReview?)null);
        Func<Task> write = delete ? () => _fixture.Service.DeleteReviewAsync(ReviewId)
            : () => _fixture.Service.UpdateVisibilityAsync(ReviewId, new UpdateReviewVisibilityDto { IsHidden = true });

        await Assert.ThrowsAsync<NotFoundException>(write);

        await _fixture.AssertNoWritesAsync();
    }

    [Fact]
    public async Task DeleteReviewAsync_RemovesReviewAndRechecksPurchaseEligibilityOnNextRead()
    {
        _fixture.ArrangeProduct();
        var review = Saved(hidden: true);
        ProductReview? stored = review;
        _fixture.Reviews.GetForUpdateAsync(ReviewId).Returns(review);
        _fixture.Reviews.GetByUserAndProductAsync(Customer, ProductId).Returns(_ => stored);
        _fixture.Reviews.When(repository => repository.Delete(review)).Do(_ => stored = null);
        _fixture.Orders.HasDeliveredProductAsync(Customer, ProductId).Returns(true);
        Assert.False(await _fixture.Service.CanReviewAsync(Customer, ProductId));

        await _fixture.Service.DeleteReviewAsync(ReviewId);

        Assert.True(await _fixture.Service.CanReviewAsync(Customer, ProductId));
        await _fixture.Orders.Received(1).HasDeliveredProductAsync(Customer, ProductId);
        Received.InOrder(() =>
        {
            _fixture.Reviews.Delete(review);
            _ = _fixture.Work.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
    }
}
