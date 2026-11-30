using ECommerce.Domain.Entities;

namespace ECommerce.Application.Contracts.Repositories
{
    public interface IAddressRepository : IGenericRepository<Address>
    {
        Task<IReadOnlyList<Address>> GetByUserIdAsync(int userId);

        Task<Address?> GetByUserAndIdAsync(int userId,int addressId);
    }
}
