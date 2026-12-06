using ECommerce.Application.DTOs.Adresses;
using ECommerce.Application.DTOs.Cart;
using ECommerce.Application.DTOs.Categories;
using ECommerce.Application.DTOs.Discounts;
using ECommerce.Application.DTOs.Inventory;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Application.DTOs.ProductReviews;
using ECommerce.Application.DTOs.Products;
using ECommerce.Application.DTOs.Wishlist;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Mapster;

namespace ECommerce.Application.Mappings
{
    public class MappingConfig : IRegister
    {
        public void Register(TypeAdapterConfig config)
        {
            // Category
            config.NewConfig<Category, CategoryDto>();

            // Product
            config.NewConfig<Product, ProductDto>()
                .Map(
                    dest => dest.CategoryName,
                    src => src.Category != null
                        ? src.Category.Name
                        : string.Empty)
                .Map(
                    dest => dest.PrimaryImageUrl,
                    src => src.Images
                        .OrderByDescending(image => image.IsPrimary)
                        .ThenBy(image => image.DisplayOrder)
                        .ThenBy(image => image.Id)
                        .Select(image => image.ImageUrl)
                        .FirstOrDefault());

            // Product Images
            config.NewConfig<ProductImage, ProductImageDto>();

            // Product Specifications
            config.NewConfig<ProductSpecification, ProductSpecificationDto>();

            //Inventory
            config.NewConfig<StockMovement, StockMovementDto>();

            // CART ITEM
            config.NewConfig<CartItem, CartItemDto>()
                .Map(dest => dest.ProductName,
                     src => src.Product.Name)
                .Map(dest => dest.UnitPrice,
                     src => src.Product.Price)
                .Map(dest => dest.AvailableStock,
                     src => src.Product.Stock)
                .Map(dest => dest.IsAvailable,
                     src => src.Product.Status == ProductStatus.Active
                         && src.Product.Stock >= src.Quantity)
                .Map(dest => dest.ImageUrl,
                     src => src.Product.Images
                         .OrderByDescending(i => i.IsPrimary)
                         .ThenBy(i => i.DisplayOrder)
                         .ThenBy(i => i.Id)
                         .Select(i => i.ImageUrl)
                         .FirstOrDefault());

            // CART
            config.NewConfig<Cart, CartDto>()
                .Map(dest => dest.Items,
                     src => src.Items.OrderBy(i => i.Id));

            // WISHLIST ITEM
            config.NewConfig<WishlistItem, WishlistItemDto>()
                .Map(dest => dest.ProductName,
                     src => src.Product.Name)
                .Map(dest => dest.Brand,
                     src => src.Product.Brand)
                .Map(dest => dest.Price,
                     src => src.Product.Price)
                .Map(dest => dest.IsInStock,
                     src => src.Product.Stock > 0)
                .Map(dest => dest.IsActive,
                     src => src.Product.Status == ProductStatus.Active)
                .Map(dest => dest.ImageUrl,
                     src => src.Product.Images
                         .OrderByDescending(i => i.IsPrimary)
                         .ThenBy(i => i.DisplayOrder)
                         .ThenBy(i => i.Id)
                         .Select(i => i.ImageUrl)
                         .FirstOrDefault());

            // WISHLIST
            config.NewConfig<Wishlist, WishlistDto>()
                .Map(dest => dest.Items,
                     src => src.Items
                         .OrderByDescending(i => i.AddedAt)
                         .ThenByDescending(i => i.Id));

            // ADDRESSES
            config.NewConfig<Address, AddressDto>();

            // ORDER ITEMS
            config.NewConfig<OrderItem, OrderItemDto>();

            // ORDER SHIPPING ADDRESS
            config.NewConfig<Order, OrderShippingAddressDto>();

            // ORDER DETAILS
            config.NewConfig<Order, OrderDto>()
                .Map(dest => dest.ShippingAddress,
                     src => src)
                .Map(dest => dest.Items,
                     src => src.Items.OrderBy(i => i.Id));

            // ORDER SUMMARY
            config.NewConfig<Order, OrderSummaryDto>()
                .Map(dest => dest.TotalItems,
                     src => src.Items.Sum(i => (long)i.Quantity));

            // PUBLIC PRODUCT REVIEWS
            config.NewConfig<ProductReview, ProductReviewDto>()
                .Map(dest => dest.IsVerifiedPurchase,
                     src => true);

            // MANAGEMENT PRODUCT REVIEWS
            config.NewConfig<ProductReview, ManageProductReviewDto>()
                .Map(dest => dest.IsVerifiedPurchase,
                     src => true);

            // DISCOUNTS
            config.NewConfig<Discount, DiscountDto>()
                .Map(dest => dest.ProductName,
                     src => src.Product != null
                         ? src.Product.Name
                         : null)

                .Map(dest => dest.CategoryName,
                     src => src.Category != null
                         ? src.Category.Name
                         : null)

                .Map(dest => dest.StartDate,
                     src => DateTime.SpecifyKind(
                         src.StartDate, DateTimeKind.Utc))

                .Map(dest => dest.EndDate,
                     src => DateTime.SpecifyKind(
                         src.EndDate, DateTimeKind.Utc))

                .Map(dest => dest.CreatedAt,
                     src => DateTime.SpecifyKind(
                         src.CreatedAt, DateTimeKind.Utc));
        }
    }
}
