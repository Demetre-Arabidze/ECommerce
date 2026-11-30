using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.ProductReviews;
using System;
using System.Collections.Generic;
using System.Text;

namespace ECommerce.Application.Contracts.Services
{
    public interface IProductReviewService
    {
        // PUBLIC OPERATIONS
        Task<PagedResult<ProductReviewDto>> GetPublicReviewsAsync(int productId,int pageNumber,int pageSize);

        Task<ProductRatingSummaryDto> GetRatingSummaryAsync(int productId);

        // CUSTOMER OPERATIONS
        Task<bool> CanReviewAsync(int userId,int productId);

        Task<ManageProductReviewDto?> GetMyReviewAsync(int userId,int productId);

        Task<ManageProductReviewDto> CreateAsync(int userId,int productId,SaveProductReviewDto request);

        Task<ManageProductReviewDto> UpdateAsync(int userId,int productId,SaveProductReviewDto request);

        Task DeleteMyReviewAsync(int userId,int productId);

        // ADMINISTRATIVE OPERATIONS
        Task<PagedResult<ManageProductReviewDto>> GetAdminReviewsAsync(int productId,bool? isHidden,int pageNumber,int pageSize);

        Task<ManageProductReviewDto> UpdateVisibilityAsync(int reviewId,UpdateReviewVisibilityDto request);

        Task DeleteReviewAsync(int reviewId);
    }
}
