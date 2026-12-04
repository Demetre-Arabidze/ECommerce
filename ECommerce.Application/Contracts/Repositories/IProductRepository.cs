using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.Products;
using ECommerce.Domain.Entities;

namespace ECommerce.Application.Contracts.Repositories
{
    public interface IProductRepository : IGenericRepository<Product>
    {
        Task<PagedResult<Product>> GetActiveProductsAsync(ProductQueryParameters parameters);

        Task<PagedResult<Product>> GetStaffProductsAsync(StaffProductQueryParameters parameters);

        Task<Product?> GetWithCategoryByIdAsync(int id);

        Task<Product?> GetReadOnlyByIdAsync(int id);

        Task<IReadOnlyList<ProductImage>> GetImagesAsync(int productId);

        Task<ProductImage?> GetImageAsync(int productId, int imageId);

        Task<IReadOnlyList<ProductSpecification>> GetSpecificationsAsync(int productId);

        Task<ProductSpecification?> GetSpecificationAsync(int productId,int specificationId);

        Task<bool> SpecificationNameExistsAsync(int productId,string name,int? excludeId = null);
    }
}
