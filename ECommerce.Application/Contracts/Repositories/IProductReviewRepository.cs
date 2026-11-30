using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.ProductReviews;
using ECommerce.Domain.Entities;

namespace ECommerce.Application.Contracts.Repositories
{
    public interface IProductReviewRepository : IGenericRepository<ProductReview>
    {
        Task<ProductReview?> GetByUserAndProductAsync(int userId,int productId);

        Task<ProductReview?> GetForUpdateAsync(int reviewId);

        Task<PagedResult<ProductReview>> GetPublicReviewsAsync(int productId,int pageNumber,int pageSize);

        Task<PagedResult<ProductReview>> GetAdminReviewsAsync(int productId,bool? isHidden,int pageNumber,int pageSize);

        Task<ProductRatingSummaryDto> GetRatingSummaryAsync(int productId);

        Task<IReadOnlyDictionary<int, ProductRatingSummaryDto>> GetRatingSummariesAsync(IEnumerable<int> productIds);
    }
}
