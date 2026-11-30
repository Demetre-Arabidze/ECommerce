using ECommerce.Application.DTOs.Discounts;

namespace ECommerce.Application.Contracts.Services
{
    public interface IDiscountService
    {
        Task<IEnumerable<DiscountDto>> GetAllAsync();

        Task<DiscountDto> GetByIdAsync(int id);

        Task<DiscountDto> CreateAsync(SaveDiscountDto request);

        Task<DiscountDto> UpdateAsync(int id,SaveDiscountDto request);

        Task DeleteAsync(int id);
    }
}
