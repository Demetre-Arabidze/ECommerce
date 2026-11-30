using ECommerce.Application.Contracts.Repositories;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Repositories
{
    public class DiscountRepository
        : GenericRepository<Discount>, IDiscountRepository
    {
        private readonly ApplicationDbContext _context;

        public DiscountRepository(ApplicationDbContext context)
            : base(context)
        {
            _context = context;
        }

        // GET ALL DISCOUNTS
        public async Task<IReadOnlyList<Discount>>
            GetAllWithTargetsAsync()
        {
            return await _context.Discounts
                .AsNoTracking()
                .Include(d => d.Product)
                .Include(d => d.Category)
                .OrderByDescending(d => d.CreatedAt)
                .ThenByDescending(d => d.Id)
                .ToListAsync();
        }

        // GET DISCOUNT DETAILS
        public async Task<Discount?> GetDetailsAsync(int id)
        {
            return await _context.Discounts
                .AsNoTracking()
                .Include(d => d.Product)
                .Include(d => d.Category)
                .FirstOrDefaultAsync(d => d.Id == id);
        }

        // GET APPLICABLE DISCOUNTS
        public async Task<IReadOnlyList<Discount>>
            GetApplicableDiscountsAsync(int[] productIds,int[] categoryIds,DateTime utcNow)
        {
            return await _context.Discounts
                .AsNoTracking()
                .Where(d =>
                    d.IsActive &&
                    d.StartDate <= utcNow &&
                    d.EndDate > utcNow)
                .Where(d =>
                    // Storewide discount
                    (d.ProductId == null &&
                     d.CategoryId == null)

                    // Product-specific discount
                    || (d.ProductId.HasValue &&
                        productIds.Contains(d.ProductId.Value))

                    // Category-specific discount
                    || (d.CategoryId.HasValue &&
                        categoryIds.Contains(d.CategoryId.Value)))
                .ToListAsync();
        }
    }
}
