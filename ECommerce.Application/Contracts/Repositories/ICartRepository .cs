using ECommerce.Domain.Entities;

namespace ECommerce.Application.Contracts.Repositories
{
    public interface ICartRepository : IGenericRepository<Cart>
    {
        Task<Cart?> GetByUserIdAsync(int userId);
    }
}