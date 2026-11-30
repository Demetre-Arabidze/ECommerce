using ECommerce.Application.DTOs.Discounts;
using ECommerce.Domain.Entities;

namespace ECommerce.Application.Contracts.Services
{
    public interface IPricingService
    {
        Task<ProductPricingDto> GetPriceAsync(Product product);

        Task<IReadOnlyDictionary<int, ProductPricingDto>> GetPricesAsync(IEnumerable<Product> products);
    }
}
