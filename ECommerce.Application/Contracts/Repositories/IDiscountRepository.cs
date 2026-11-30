using ECommerce.Domain.Entities;

namespace ECommerce.Application.Contracts.Repositories
{
    public interface IDiscountRepository
        : IGenericRepository<Discount>
    {
        Task<IReadOnlyList<Discount>> GetAllWithTargetsAsync();

        Task<Discount?> GetDetailsAsync(int id);

        Task<IReadOnlyList<Discount>> GetApplicableDiscountsAsync(int[] productIds,int[] categoryIds,DateTime utcNow);
    }
}
