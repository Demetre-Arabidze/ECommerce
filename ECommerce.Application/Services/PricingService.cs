using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Discounts;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;

namespace ECommerce.Application.Services
{
    public class PricingService : IPricingService
    {
        private readonly IDiscountRepository _discountRepository;

        public PricingService(
            IDiscountRepository discountRepository)
        {
            _discountRepository = discountRepository;
        }

        // CALCULATE PRICE FOR A SINGLE PRODUCT
        public async Task<ProductPricingDto> GetPriceAsync(
            Product product)
        {
            var prices = await GetPricesAsync(
                new[] { product });

            return prices[product.Id];
        }

        // CALCULATE PRICES FOR MULTIPLE PRODUCTS
        public async Task<
            IReadOnlyDictionary<int, ProductPricingDto>>
            GetPricesAsync(IEnumerable<Product> products)
        {
            var productList = products
                .DistinctBy(p => p.Id)
                .ToList();

            if (productList.Count == 0)
            {
                return new Dictionary<int, ProductPricingDto>();
            }

            var productIds = productList
                .Select(p => p.Id)
                .ToArray();

            var categoryIds = productList
                .Select(p => p.CategoryId)
                .Distinct()
                .ToArray();

            var discounts = await _discountRepository
                .GetApplicableDiscountsAsync(
                    productIds,
                    categoryIds,
                    DateTime.UtcNow);

            return productList.ToDictionary(
                product => product.Id,
                product => CalculatePrice(product, discounts));
        }

        // CALCULATE BEST PRICE
        private static ProductPricingDto CalculatePrice(
            Product product,
            IEnumerable<Discount> discounts)
        {
            var result = new ProductPricingDto
            {
                OriginalPrice = product.Price,
                FinalPrice = product.Price,
                DiscountAmount = 0
            };

            foreach (var discount in discounts.OrderBy(d => d.Id))
            {
                if (!AppliesToProduct(discount, product))
                {
                    continue;
                }

                decimal discountAmount = discount.Type switch
                {
                    DiscountType.Percentage =>
                        product.Price * discount.Value / 100m,

                    DiscountType.FixedAmount =>
                        discount.Value,

                    _ => 0m
                };

                // Never reduce the price below zero.
                discountAmount = Math.Clamp(
                    discountAmount,
                    0m,
                    product.Price);

                // Round to monetary precision.
                discountAmount = decimal.Round(
                    discountAmount,
                    2,
                    MidpointRounding.AwayFromZero);

                // Choose the promotion with the greatest savings.
                if (discountAmount <= result.DiscountAmount)
                {
                    continue;
                }

                result.DiscountAmount = discountAmount;

                result.FinalPrice =
                    product.Price - discountAmount;

                result.DiscountId = discount.Id;
                result.DiscountName = discount.Name;
            }

            return result;
        }

        // CHECK WHETHER DISCOUNT TARGETS THIS PRODUCT
        private static bool AppliesToProduct(
            Discount discount,
            Product product)
        {
            if (discount.ProductId.HasValue)
            {
                return discount.ProductId.Value == product.Id;
            }

            if (discount.CategoryId.HasValue)
            {
                return discount.CategoryId.Value ==
                    product.CategoryId;
            }

            // No product or category means storewide discount.
            return true;
        }
    }
}
