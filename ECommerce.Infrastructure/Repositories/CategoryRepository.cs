using ECommerce.Application.Contracts.Repositories;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Repositories
{
    public class CategoryRepository
        : GenericRepository<Category>, ICategoryRepository
    {
        public CategoryRepository(ApplicationDbContext context)
            : base(context)
        {
        }

        public async Task<bool> HasSubcategoriesAsync(int categoryId)
        {
            return await _context.Categories
                .AnyAsync(c => c.ParentId == categoryId);
        }

        public async Task<bool> HasProductsAsync(int categoryId)
        {
            return await _context.Products
                .AnyAsync(p => p.CategoryId == categoryId);
        }

        public Task<bool> HasDiscountsAsync(int categoryId) =>
            _context.Discounts.AnyAsync(discount => discount.CategoryId == categoryId);

        public async Task<int?> GetParentIdAsync(int categoryId)
        {
            return await _context.Categories
                .Where(c => c.Id == categoryId)
                .Select(c => c.ParentId)
                .FirstOrDefaultAsync();
        }
    }
}
