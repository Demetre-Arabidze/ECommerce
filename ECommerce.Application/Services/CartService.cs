using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Cart;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using MapsterMapper;

namespace ECommerce.Application.Services
{
    public class CartService : ICartService
    {
        private readonly ICartRepository _cartRepository;
        private readonly IProductRepository _productRepository;
        private readonly IPricingService _pricingService;
        private readonly IGenericRepository<CartItem> _cartItemRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public CartService(
            ICartRepository cartRepository,
            IProductRepository productRepository,
            IGenericRepository<CartItem> cartItemRepository,
            IUnitOfWork unitOfWork,
            IMapper mapper,
            IPricingService pricingService)
        {
            _cartRepository = cartRepository;
            _productRepository = productRepository;
            _cartItemRepository = cartItemRepository;
            _unitOfWork = unitOfWork;
            _mapper = mapper;
            _pricingService = pricingService;
        }


        public async Task<CartDto> GetCartAsync(int userId)
        {
            var cart = await _cartRepository
                .GetByUserIdAsync(userId);

            if (cart == null)
            {
                return new CartDto();
            }

            var prices = await _pricingService.GetPricesAsync(
                cart.Items.Select(i => i.Product));

            var cartDto = _mapper.Map<CartDto>(cart);

            foreach (var item in cartDto.Items)
            {
                var pricing = prices[item.ProductId];

                item.UnitPrice = pricing.OriginalPrice;

                item.UnitDiscountAmount =
                    pricing.DiscountAmount;

                item.DiscountName =
                    pricing.DiscountName;
            }

            return cartDto;
        }



        public async Task<CartDto> AddItemAsync(
            int userId,
            AddCartItemDto request)
        {
            ValidateQuantity(request.Quantity);

            await _unitOfWork.ExecuteCartMutationAsync(userId, async () =>
            {
                var product = await _productRepository
                    .GetReadOnlyByIdAsync(request.ProductId);

                if (product == null ||
                    product.Status != ProductStatus.Active)
                {
                    throw new NotFoundException(
                        "Product not found.");
                }

                var cart = await _cartRepository
                    .GetByUserIdAsync(userId);

                bool isNewCart = cart == null;

                if (cart == null)
                {
                    cart = new Cart
                    {
                        UserId = userId,
                        CreatedAt = DateTime.UtcNow
                    };
                }

                var existingItem = cart.Items
                    .FirstOrDefault(i =>
                        i.ProductId == request.ProductId);

                long newQuantity =
                    (long)(existingItem?.Quantity ?? 0)
                    + request.Quantity;

                if (newQuantity > product.Stock)
                {
                    throw new ConflictException(
                        "Requested quantity exceeds available stock.");
                }

                ValidateCartChange(cart, product.Id, newQuantity, product.Price);

                if (existingItem != null)
                {
                    existingItem.Quantity = (int)newQuantity;
                }
                else
                {
                    cart.Items.Add(new CartItem
                    {
                        ProductId = product.Id,
                        Quantity = request.Quantity
                    });
                }

                cart.UpdatedAt = DateTime.UtcNow;

                if (isNewCart)
                {
                    await _cartRepository.AddAsync(cart);
                }

                await _unitOfWork.SaveChangesAsync();
            });

            return await GetCartAsync(userId);
        }


        public async Task<CartDto> UpdateItemAsync(
            int userId,
            int itemId,
            UpdateCartItemDto request)
        {
            ValidateQuantity(request.Quantity);

            await _unitOfWork.ExecuteCartMutationAsync(userId, async () =>
            {
                var cart = await GetExistingCartAsync(userId);

                var item = cart.Items
                    .FirstOrDefault(i => i.Id == itemId);

                if (item == null)
                {
                    throw new NotFoundException(
                        "Cart item not found.");
                }

                if (item.Product.Status != ProductStatus.Active)
                {
                    throw new ConflictException(
                        "This product is no longer available.");
                }

                if (request.Quantity > item.Product.Stock)
                {
                    throw new ConflictException(
                        "Requested quantity exceeds available stock.");
                }

                // Allow a valid line reduction even when another part of a legacy cart still exceeds a limit.
                if (request.Quantity >= item.Quantity)
                    ValidateCartChange(cart, item.ProductId, request.Quantity, item.Product.Price);

                item.Quantity = request.Quantity;

                cart.UpdatedAt = DateTime.UtcNow;

                await _unitOfWork.SaveChangesAsync();
            });

            return await GetCartAsync(userId);
        }

        public async Task RemoveItemAsync(
            int userId,
            int itemId)
        {
            await _unitOfWork.ExecuteCartMutationAsync(userId, async () =>
            {
                var cart = await GetExistingCartAsync(userId);

                var item = cart.Items
                    .FirstOrDefault(i => i.Id == itemId);

                if (item == null)
                {
                    throw new NotFoundException(
                        "Cart item not found.");
                }

                _cartItemRepository.Delete(item);

                cart.Items.Remove(item);

                cart.UpdatedAt = DateTime.UtcNow;

                await _unitOfWork.SaveChangesAsync();
            });
        }

        public async Task ClearCartAsync(int userId)
        {
            await _unitOfWork.ExecuteCartMutationAsync(userId, async () =>
            {
                var cart = await _cartRepository
                    .GetByUserIdAsync(userId);

                if (cart == null || cart.Items.Count == 0)
                {
                    return;
                }

                foreach (var item in cart.Items.ToList())
                {
                    _cartItemRepository.Delete(item);
                    cart.Items.Remove(item);
                }

                cart.UpdatedAt = DateTime.UtcNow;

                await _unitOfWork.SaveChangesAsync();
            });
        }

        private async Task<Cart> GetExistingCartAsync(int userId)
        {
            var cart = await _cartRepository
                .GetByUserIdAsync(userId);

            if (cart == null)
            {
                throw new NotFoundException(
                    "Cart not found.");
            }

            return cart;
        }

        private static void ValidateQuantity(int quantity)
        {
            if (quantity is < 1 or > CommerceLimits.MaxUnitsPerProduct)
                throw new BadRequestException(CommerceLimits.CartItemQuantityMessage);
        }

        private static void ValidateCartChange(Cart cart, int productId, long quantity, decimal unitPrice)
        {
            var lines = cart.Items.Where(item => item.ProductId != productId)
                .Select(item => ((long)item.Quantity, item.Product.Price))
                .Prepend((quantity, unitPrice));
            if (CommerceLimits.GetCartLimitMessage(lines) is { } message)
                throw new BadRequestException(message);
        }
    }
}
