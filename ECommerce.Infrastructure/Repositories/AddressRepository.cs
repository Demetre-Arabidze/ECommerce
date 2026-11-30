using ECommerce.Application.Contracts.Repositories;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Repositories
{
    public class AddressRepository : GenericRepository<Address>, IAddressRepository
    {
        private readonly ApplicationDbContext _context;

        public AddressRepository(ApplicationDbContext context)
            : base(context)
        {
            _context = context;
        }

        // GET ALL CUSTOMER ADDRESSES
        public async Task<IReadOnlyList<Address>> GetByUserIdAsync(
            int userId)
        {
            return await _context.Addresses
                .Where(a => a.UserId == userId)
                .OrderByDescending(a => a.IsDefault)
                .ThenByDescending(a => a.CreatedAt)
                .ThenByDescending(a => a.Id)
                .ToListAsync();
        }

        // GET SPECIFIC CUSTOMER ADDRESS
        public async Task<Address?> GetByUserAndIdAsync(
            int userId,
            int addressId)
        {
            return await _context.Addresses
                .FirstOrDefaultAsync(a =>
                    a.UserId == userId &&
                    a.Id == addressId);
        }
    }
}
