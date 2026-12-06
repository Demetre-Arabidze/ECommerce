using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Inventory;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using MapsterMapper;

namespace ECommerce.Application.Services
{
    public class InventoryService : IInventoryService
    {
        private readonly IInventoryRepository _inventoryRepository;
        private readonly IMapper _mapper;
        private readonly IUnitOfWork _unitOfWork;

        public InventoryService(
            IInventoryRepository inventoryRepository,
            IUnitOfWork unitOfWork,
            IMapper mapper)
        {
            _inventoryRepository = inventoryRepository;
            _unitOfWork = unitOfWork;
            _mapper = mapper;
        }

        // GET STOCK
        public async Task<StockDto> GetStockAsync(int productId)
        {
            var product = await GetProductAsync(productId);

            return new StockDto
            {
                ProductId = product.Id,
                Stock = product.Stock,
                MinimumStock = product.MinimumStock,
                IsLowStock = product.Stock <= product.MinimumStock
            };
        }

        // GET HISTORY
        public async Task<IEnumerable<StockMovementDto>> GetMovementsAsync(
            int productId)
        {
            await GetProductAsync(productId);

            var movements = await _inventoryRepository
                .GetMovementsAsync(productId);

            return _mapper.Map<List<StockMovementDto>>(movements);
        }

        // STOCK IN
        public async Task<StockMovementDto> StockInAsync(
            int productId,
            StockChangeDto request,
            int performedByUserId)
        {
            ValidateChangeRequest(request);

            StockMovement movement = null!;

            await _unitOfWork.ExecuteInventoryMutationAsync(async () =>
            {
                var product = await GetProductAsync(productId);

                movement = await _inventoryRepository
                    .ApplyStockChangeAsync(
                        productId,
                        product.Stock,
                        request.Quantity,
                        StockMovementType.StockIn,
                        request.Reason.Trim(),
                        performedByUserId);
            });

            return _mapper.Map<StockMovementDto>(movement);
        }



        // STOCK OUT

        public async Task<StockMovementDto> StockOutAsync(
            int productId,
            StockChangeDto request,
            int performedByUserId)
        {
            ValidateChangeRequest(request);

            StockMovement movement = null!;

            await _unitOfWork.ExecuteInventoryMutationAsync(async () =>
            {
                var product = await GetProductAsync(productId);

                if (product.Stock < request.Quantity)
                {
                    throw new ConflictException(
                        "Insufficient stock.");
                }

                movement = await _inventoryRepository
                    .ApplyStockChangeAsync(
                        productId,
                        product.Stock,
                        -request.Quantity,
                        StockMovementType.StockOut,
                        request.Reason.Trim(),
                        performedByUserId);
            });

            return _mapper.Map<StockMovementDto>(movement);
        }


        // ADJUST STOCK

        public async Task<StockMovementDto> AdjustStockAsync(
            int productId,
            StockAdjustmentDto request,
            int performedByUserId)
        {
            ValidateReason(request.Reason);

            if (request.NewStock < 0)
            {
                throw new BadRequestException(
                    "Stock cannot be negative.");
            }

            StockMovement movement = null!;

            await _unitOfWork.ExecuteInventoryMutationAsync(async () =>
            {
                var product = await GetProductAsync(productId);

                if (product.Stock == request.NewStock)
                {
                    throw new BadRequestException(
                        "New stock is the same as current stock.");
                }

                long change =
                    (long)request.NewStock - product.Stock;

                if (change < int.MinValue || change > int.MaxValue)
                {
                    throw new BadRequestException(
                        "Stock adjustment exceeds the allowed range.");
                }

                movement = await _inventoryRepository
                    .ApplyStockChangeAsync(
                        productId,
                        product.Stock,
                        (int)change,
                        StockMovementType.Adjustment,
                        request.Reason.Trim(),
                        performedByUserId);
            });

            return _mapper.Map<StockMovementDto>(movement);
        }


        // HELPERS
        private async Task<Product> GetProductAsync(int productId)
        {
            var product = await _inventoryRepository
                .GetProductStockAsync(productId);

            if (product == null)
            {
                throw new NotFoundException("Product not found.");
            }

            return product;
        }

        private static void ValidateChangeRequest(StockChangeDto request)
        {
            if (request.Quantity <= 0)
            {
                throw new BadRequestException(
                    "Quantity must be greater than zero.");
            }

            ValidateReason(request.Reason);
        }

        private static void ValidateReason(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new BadRequestException(
                    "Reason cannot be empty.");
            }

            if (reason.Trim().Length > 500)
            {
                throw new BadRequestException(
                    "Reason cannot exceed 500 characters.");
            }
        }
    }
}
