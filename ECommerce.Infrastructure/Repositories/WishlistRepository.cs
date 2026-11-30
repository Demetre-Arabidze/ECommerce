using ECommerce.Application.Contracts.Repositories;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Repositories
{
    public class WishlistRepository : GenericRepository<Wishlist>, IWishlistRepository
    {
        private readonly ApplicationDbContext _context;

        public WishlistRepository(ApplicationDbContext context)
            : base(context)
        {
            _context = context;
        }

        // GET CUSTOMER WISHLIST
        public async Task<Wishlist?> GetByUserIdAsync(int userId)
        {
            return await _context.Wishlists
                .Include(w => w.Items)
                    .ThenInclude(i => i.Product)
                        .ThenInclude(p => p.Images)
                .AsSplitQuery()
                .FirstOrDefaultAsync(w => w.UserId == userId);
        }

        // CHECK IF PRODUCT IS SAVED
        public async Task<bool> ItemExistsAsync(int userId,int productId)
        {
            return await _context.WishlistItems
                .AnyAsync(i =>
                    i.Wishlist.UserId == userId &&
                    i.ProductId == productId);
        }
    }
}
