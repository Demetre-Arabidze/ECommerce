using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.ProductReviews;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using MapsterMapper;
using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.Services
{
    public class ProductReviewService : IProductReviewService
    {
        private readonly IProductReviewRepository _reviewRepository;
        private readonly IProductRepository _productRepository;
        private readonly IOrderRepository _orderRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public ProductReviewService(
            IProductReviewRepository reviewRepository,
            IProductRepository productRepository,
            IOrderRepository orderRepository,
            IUnitOfWork unitOfWork,
            IMapper mapper)
        {
            _reviewRepository = reviewRepository;
            _productRepository = productRepository;
            _orderRepository = orderRepository;
            _unitOfWork = unitOfWork;
            _mapper = mapper;
        }

        public async Task<PagedResult<ProductReviewDto>> GetPublicReviewsAsync(int productId,int pageNumber,int pageSize)
        {
            ValidatePagination(pageNumber, pageSize);

            await EnsureActiveProductAsync(productId);

            var result = await _reviewRepository
                .GetPublicReviewsAsync(
                    productId,
                    pageNumber,
                    pageSize);

            return new PagedResult<ProductReviewDto>
            {
                Items = _mapper.Map<List<ProductReviewDto>>(
                    result.Items),

                TotalCount = result.TotalCount,
                PageNumber = result.PageNumber,
                PageSize = result.PageSize
            };
        }

        public async Task<ProductRatingSummaryDto> GetRatingSummaryAsync(int productId)
        {
            await EnsureActiveProductAsync(productId);

            return await _reviewRepository
                .GetRatingSummaryAsync(productId);
        }

        public async Task<bool> CanReviewAsync(int userId,int productId)
        {
            await EnsureActiveProductAsync(productId);

            var existingReview = await _reviewRepository
                .GetByUserAndProductAsync(
                    userId,
                    productId);

            if (existingReview != null)
            {
                return false;
            }

            return await _orderRepository
                .HasDeliveredProductAsync(
                    userId,
                    productId);
        }

        public async Task<ManageProductReviewDto?> GetMyReviewAsync(int userId,int productId)
        {
            var review = await _reviewRepository
                .GetByUserAndProductAsync(
                    userId,
                    productId);

            if (review == null)
            {
                return null;
            }

            return _mapper.Map<ManageProductReviewDto>(review);
        }


        public async Task<ManageProductReviewDto> CreateAsync(int userId,int productId,SaveProductReviewDto request)
        {
            ValidateReview(request);

            ProductReview review = null!;

            await _unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                // 1. VALIDATE PRODUCT
                await EnsureActiveProductAsync(productId);

                // 2. PREVENT DUPLICATE REVIEWS
                var existingReview = await _reviewRepository
                    .GetByUserAndProductAsync(
                        userId,
                        productId);

                if (existingReview != null)
                {
                    throw new ConflictException(
                        "You have already reviewed this product.");
                }

                // 3. VERIFY PURCHASE
                bool hasPurchased = await _orderRepository
                    .HasDeliveredProductAsync(
                        userId,
                        productId);

                if (!hasPurchased)
                {
                    throw new ConflictException(
                        "You can only review products you have received.");
                }

                // 4. CREATE REVIEW
                review = new ProductReview
                {
                    ProductId = productId,
                    UserId = userId,

                    Rating = request.Rating,

                    Title = string.IsNullOrWhiteSpace(request.Title)
                        ? null
                        : request.Title.Trim(),

                    Comment = request.Comment.Trim(),

                    IsHidden = false,

                    CreatedAt = DateTime.UtcNow
                };

                // 5. SAVE REVIEW
                await _reviewRepository.AddAsync(review);

                await _unitOfWork.SaveChangesAsync();
            });

            return _mapper.Map<ManageProductReviewDto>(review);
        }

        public async Task<ManageProductReviewDto> UpdateAsync(int userId,int productId,SaveProductReviewDto request)
        {
            ValidateReview(request);

            var review = await GetExistingReviewAsync(
                userId,
                productId);

            review.Rating = request.Rating;

            review.Title = string.IsNullOrWhiteSpace(request.Title)
                ? null
                : request.Title.Trim();

            review.Comment = request.Comment.Trim();

            review.UpdatedAt = DateTime.UtcNow;

            await _unitOfWork.SaveChangesAsync();

            return _mapper.Map<ManageProductReviewDto>(
                review);
        }

        public async Task DeleteMyReviewAsync(int userId,int productId)
        {
            var review = await GetExistingReviewAsync(
                userId,
                productId);

            _reviewRepository.Delete(review);

            await _unitOfWork.SaveChangesAsync();
        }

        public async Task<PagedResult<ManageProductReviewDto>> GetAdminReviewsAsync(int productId,bool? isHidden,int pageNumber,int pageSize)
        {
            ValidatePagination(pageNumber, pageSize);

            if (!await _productRepository.ExistsAsync(productId))
            {
                throw new NotFoundException("Product not found.");
            }

            var result = await _reviewRepository
                .GetAdminReviewsAsync(
                    productId,
                    isHidden,
                    pageNumber,
                    pageSize);

            return new PagedResult<ManageProductReviewDto>
            {
                Items = _mapper.Map<List<ManageProductReviewDto>>(result.Items),

                TotalCount = result.TotalCount,
                PageNumber = result.PageNumber,
                PageSize = result.PageSize
            };
        }

        public async Task<ManageProductReviewDto>UpdateVisibilityAsync(int reviewId,UpdateReviewVisibilityDto request)
        {
            if (!request.IsHidden.HasValue)
            {
                throw new BadRequestException("Review visibility must be specified.");
            }

            var review = await _reviewRepository.GetForUpdateAsync(reviewId);

            if (review == null)
            {
                throw new NotFoundException("Review not found.");
            }

            if (review.IsHidden == request.IsHidden.Value)
            {
                return _mapper.Map<ManageProductReviewDto>(review);
            }

            review.IsHidden = request.IsHidden.Value;

            await _unitOfWork.SaveChangesAsync();

            return _mapper.Map<ManageProductReviewDto>(review);
        }

        public async Task DeleteReviewAsync(int reviewId)
        {
            var review = await _reviewRepository.GetForUpdateAsync(reviewId);

            if (review == null)
            {
                throw new NotFoundException("Review not found.");
            }

            _reviewRepository.Delete(review);

            await _unitOfWork.SaveChangesAsync();
        }

        private async Task EnsureActiveProductAsync(int productId)
        {
            var product = await _productRepository.GetReadOnlyByIdAsync(productId);

            if (product == null || product.Status != ProductStatus.Active)
            {
                throw new NotFoundException("Product not found.");
            }
        }

        private async Task<ProductReview> GetExistingReviewAsync(int userId,int productId)
        {
            var review = await _reviewRepository
                .GetByUserAndProductAsync(
                    userId,
                    productId);

            if (review == null)
            {
                throw new NotFoundException("Review not found.");
            }

            return review;
        }

        private static void ValidatePagination(int pageNumber,int pageSize)
        {
            if (pageNumber < 1)
            {
                throw new BadRequestException("Page number must be greater than zero.");
            }

            if (pageSize < 1 || pageSize > 100)
            {
                throw new BadRequestException("Page size must be between 1 and 100.");
            }
        }

        private static void ValidateReview(SaveProductReviewDto request)
        {
            var context = new ValidationContext(request);

            var results = new List<ValidationResult>();

            bool isValid = Validator.TryValidateObject(
                request,
                context,
                results,
                validateAllProperties: true);

            if (!isValid)
            {
                var message = string.Join(
                    " ",
                    results.Select(r => r.ErrorMessage));

                throw new BadRequestException(message);
            }
        }
    }
}
