using ECommerce.Domain.Entities;

namespace ECommerce.Application.Contracts.Repositories
{
    public interface ICategoryRepository : IGenericRepository<Category> 
    {
        Task<bool> HasSubcategoriesAsync(int categoryId);

        Task<bool> HasProductsAsync(int categoryId);

        Task<bool> HasDiscountsAsync(int categoryId);

        Task<int?> GetParentIdAsync(int categoryId);
    }
}
