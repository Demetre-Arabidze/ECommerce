using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.Products;

namespace ECommerce.Application.Contracts.Services
{
    public interface IProductService
    {
        Task<PagedResult<ProductDto>> GetAllAsync(ProductQueryParameters parameters);

        Task<ProductDto> GetByIdAsync(int id);

        Task<PagedResult<ProductDto>> GetStaffProductsAsync(StaffProductQueryParameters parameters);

        Task<ProductDto> GetStaffProductByIdAsync(int id);

        Task<IEnumerable<ProductImageDto>> GetStaffImagesAsync(int productId);

        Task<IEnumerable<ProductSpecificationDto>> GetStaffSpecificationsAsync(int productId);

        Task<ProductDto> CreateAsync(CreateProductDto request);

        Task<ProductDto> UpdateAsync(int id,UpdateProductDto request);

        Task DeleteAsync(int id);

        Task<IEnumerable<ProductImageDto>> GetImagesAsync(int productId);

        Task<ProductImageDto> AddImageAsync(int productId,AddProductImageDto request);

        Task SetPrimaryImageAsync(int productId, int imageId);

        Task DeleteImageAsync(int productId, int imageId);

        Task<IEnumerable<ProductSpecificationDto>> GetSpecificationsAsync(int productId);

        Task<ProductSpecificationDto> AddSpecificationAsync(int productId,AddProductSpecificationDto request);

        Task<ProductSpecificationDto> UpdateSpecificationAsync(int productId,int specificationId,UpdateProductSpecificationDto request);

        Task DeleteSpecificationAsync(int productId,int specificationId);
    }
}
