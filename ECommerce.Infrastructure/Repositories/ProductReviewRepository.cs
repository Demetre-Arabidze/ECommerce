using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.ProductReviews;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Repositories
{
    public class ProductReviewRepository : GenericRepository<ProductReview>,IProductReviewRepository
    {
        private readonly ApplicationDbContext _context;

        public ProductReviewRepository(ApplicationDbContext context) : base(context)
        {
            _context = context;
        }

        // GET CUSTOMER'S REVIEW FOR A PRODUCT
        public async Task<ProductReview?> GetByUserAndProductAsync(
            int userId,
            int productId)
        {
            return await _context.ProductReviews
                .FirstOrDefaultAsync(r =>
                    r.UserId == userId &&
                    r.ProductId == productId);
        }

        // GET REVIEW FOR MODERATION
        public async Task<ProductReview?> GetForUpdateAsync(
            int reviewId)
        {
            return await _context.ProductReviews
                .FirstOrDefaultAsync(r =>
                    r.Id == reviewId);
        }

        // GET PUBLIC REVIEWS
        public async Task<PagedResult<ProductReview>>
            GetPublicReviewsAsync(
                int productId,
                int pageNumber,
                int pageSize)
        {
            var query = _context.ProductReviews
                .AsNoTracking()
                .Where(r =>
                    r.ProductId == productId &&
                    !r.IsHidden);

            return await GetPagedReviewsAsync(
                query,
                pageNumber,
                pageSize);
        }

        // GET ADMINISTRATIVE REVIEWS
        public async Task<PagedResult<ProductReview>>
            GetAdminReviewsAsync(
                int productId,
                bool? isHidden,
                int pageNumber,
                int pageSize)
        {
            var query = _context.ProductReviews
                .AsNoTracking()
                .Where(r => r.ProductId == productId);

            if (isHidden.HasValue)
            {
                query = query.Where(r =>
                    r.IsHidden == isHidden.Value);
            }

            return await GetPagedReviewsAsync(
                query,
                pageNumber,
                pageSize);
        }

        // GET PRODUCT RATING SUMMARY
        public async Task<ProductRatingSummaryDto> GetRatingSummaryAsync(int productId)
        {
            var summary = await _context.ProductReviews
                .AsNoTracking()
                .Where(r =>
                    r.ProductId == productId &&
                    !r.IsHidden)
                .GroupBy(r => r.ProductId)
                .Select(g => new ProductRatingSummaryDto
                {
                    AverageRating =
                        g.Average(r => (decimal)r.Rating),

                    TotalReviews = g.Count(),

                    FiveStarCount =
                        g.Count(r => r.Rating == 5),

                    FourStarCount =
                        g.Count(r => r.Rating == 4),

                    ThreeStarCount =
                        g.Count(r => r.Rating == 3),

                    TwoStarCount =
                        g.Count(r => r.Rating == 2),

                    OneStarCount =
                        g.Count(r => r.Rating == 1)
                })
                .FirstOrDefaultAsync();

            if (summary == null)
            {
                return new ProductRatingSummaryDto();
            }

            summary.AverageRating =
                Math.Round(summary.AverageRating, 2);

            return summary;
        }


        public async Task<IReadOnlyDictionary<int, ProductRatingSummaryDto>> GetRatingSummariesAsync(IEnumerable<int> productIds)
        {
            var ids = productIds.Distinct().ToArray();

            if (ids.Length == 0)
            {
                return new Dictionary<int, ProductRatingSummaryDto>();
            }

            var results = await _context.ProductReviews
                .AsNoTracking()
                .Where(r =>
                    ids.Contains(r.ProductId) &&
                    !r.IsHidden)
                .GroupBy(r => r.ProductId)
                .Select(g => new
                {
                    ProductId = g.Key,

                    AverageRating =
                        g.Average(r => (decimal)r.Rating),

                    TotalReviews = g.Count(),

                    FiveStarCount = g.Count(r => r.Rating == 5),
                    FourStarCount = g.Count(r => r.Rating == 4),
                    ThreeStarCount = g.Count(r => r.Rating == 3),
                    TwoStarCount = g.Count(r => r.Rating == 2),
                    OneStarCount = g.Count(r => r.Rating == 1)
                })
                .ToListAsync();

            return results.ToDictionary(
                r => r.ProductId,
                r => new ProductRatingSummaryDto
                {
                    AverageRating = Math.Round(r.AverageRating, 2),
                    TotalReviews = r.TotalReviews,
                    FiveStarCount = r.FiveStarCount,
                    FourStarCount = r.FourStarCount,
                    ThreeStarCount = r.ThreeStarCount,
                    TwoStarCount = r.TwoStarCount,
                    OneStarCount = r.OneStarCount
                });
        }


        // REUSABLE PAGINATION
        private static async Task<PagedResult<ProductReview>>
            GetPagedReviewsAsync(
                IQueryable<ProductReview> query,
                int pageNumber,
                int pageSize)
        {
            var totalCount = await query.CountAsync();

            long offset =
                (long)(pageNumber - 1) * pageSize;

            var reviews = new List<ProductReview>();

            if (offset < totalCount)
            {
                reviews = await query
                    .OrderByDescending(r => r.CreatedAt)
                    .ThenByDescending(r => r.Id)
                    .Skip((int)offset)
                    .Take(pageSize)
                    .ToListAsync();
            }

            return new PagedResult<ProductReview>
            {
                Items = reviews,
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize
            };
        }
    }
}
