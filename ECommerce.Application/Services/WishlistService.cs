using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Wishlist;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using MapsterMapper;

namespace ECommerce.Application.Services
{
    public class WishlistService : IWishlistService
    {
        private readonly IWishlistRepository _wishlistRepository;
        private readonly IProductRepository _productRepository;
        private readonly IPricingService _pricingService;
        private readonly IGenericRepository<WishlistItem> _wishlistItemRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public WishlistService(
            IWishlistRepository wishlistRepository,
            IProductRepository productRepository,
            IGenericRepository<WishlistItem> wishlistItemRepository,
            IUnitOfWork unitOfWork,
            IMapper mapper,
            IPricingService pricingService)
        {
            _wishlistRepository = wishlistRepository;
            _productRepository = productRepository;
            _wishlistItemRepository = wishlistItemRepository;
            _unitOfWork = unitOfWork;
            _mapper = mapper;
            _pricingService = pricingService;
        }

        // GET WISHLIST
        public async Task<WishlistDto> GetWishlistAsync(int userId)
        {
            var wishlist = await _wishlistRepository
                .GetByUserIdAsync(userId);

            if (wishlist == null)
            {
                return new WishlistDto();
            }

            var prices = await _pricingService.GetPricesAsync(
                wishlist.Items.Select(i => i.Product));

            var dto = _mapper.Map<WishlistDto>(wishlist);

            foreach (var item in dto.Items)
            {
                item.Pricing = prices[item.ProductId];
            }

            return dto;
        }

        // ADD PRODUCT
        public async Task<WishlistDto> AddItemAsync(
            int userId,
            int productId)
        {
            await _unitOfWork.ExecuteWishlistMutationAsync(userId, async () =>
            {
                var product = await _productRepository
                    .GetReadOnlyByIdAsync(productId);

                if (product == null ||
                    product.Status != ProductStatus.Active)
                {
                    throw new NotFoundException(
                        "Product not found.");
                }

                var wishlist = await _wishlistRepository
                    .GetByUserIdAsync(userId);

                bool isNewWishlist = wishlist == null;

                if (wishlist == null)
                {
                    wishlist = new Wishlist
                    {
                        UserId = userId,
                        CreatedAt = DateTime.UtcNow
                    };
                }

                if (wishlist.Items.Any(i =>
                    i.ProductId == productId))
                {
                    throw new ConflictException(
                        "Product is already in your wishlist.");
                }

                wishlist.Items.Add(new WishlistItem
                {
                    ProductId = productId,
                    AddedAt = DateTime.UtcNow
                });

                if (isNewWishlist)
                {
                    await _wishlistRepository.AddAsync(wishlist);
                }

                await _unitOfWork.SaveChangesAsync();
            });

            return await GetWishlistAsync(userId);
        }

        // REMOVE PRODUCT
        public async Task RemoveItemAsync(
            int userId,
            int productId)
        {
            await _unitOfWork.ExecuteWishlistMutationAsync(userId, async () =>
            {
                var wishlist = await _wishlistRepository
                    .GetByUserIdAsync(userId);

                var item = wishlist?.Items
                    .FirstOrDefault(i =>
                        i.ProductId == productId);

                if (item == null)
                {
                    throw new NotFoundException(
                        "Product not found in your wishlist.");
                }

                _wishlistItemRepository.Delete(item);

                wishlist!.Items.Remove(item);

                await _unitOfWork.SaveChangesAsync();
            });
        }

        // CHECK IF PRODUCT IS SAVED
        public async Task<bool> ItemExistsAsync(
            int userId,
            int productId)
        {
            return await _wishlistRepository
                .ItemExistsAsync(userId, productId);
        }

        // CLEAR WISHLIST
        public async Task ClearWishlistAsync(int userId)
        {
            await _unitOfWork.ExecuteWishlistMutationAsync(userId, async () =>
            {
                var wishlist = await _wishlistRepository
                    .GetByUserIdAsync(userId);

                if (wishlist == null ||
                    wishlist.Items.Count == 0)
                {
                    return;
                }

                foreach (var item in wishlist.Items.ToList())
                {
                    _wishlistItemRepository.Delete(item);
                    wishlist.Items.Remove(item);
                }

                await _unitOfWork.SaveChangesAsync();
            });
        }
    }
}
