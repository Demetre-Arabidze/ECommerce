using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Repositories
{
    public class InventoryRepository : IInventoryRepository
    {
        private readonly ApplicationDbContext _context;
        private readonly IStaffStockNotificationService _stockNotifications;

        public InventoryRepository(ApplicationDbContext context, IStaffStockNotificationService stockNotifications)
        {
            _context = context;
            _stockNotifications = stockNotifications;
        }

        // GET CURRENT PRODUCT STOCK
        public async Task<Product?> GetProductStockAsync(int productId)
        {
            return await _context.Products
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == productId);
        }

        // GET MOVEMENT HISTORY
        public async Task<IReadOnlyList<StockMovement>> GetMovementsAsync(
            int productId)
        {
            return await _context.StockMovements
                .AsNoTracking()
                .Where(m => m.ProductId == productId)
                .OrderByDescending(m => m.CreatedAt)
                .ThenByDescending(m => m.Id)
                .ToListAsync();
        }

        // APPLY ATOMIC STOCK CHANGE

        public async Task<StockMovement> ApplyStockChangeAsync(
            int productId,
            int expectedStock,
            int quantityChange,
            StockMovementType type,
            string reason,
            int? performedByUserId)
        {
            // Ensure the caller started a transaction.
            if (_context.Database.CurrentTransaction == null)
            {
                throw new InvalidOperationException(
                    "Stock changes require an active transaction.");
            }

            long newStockValue = (long)expectedStock + quantityChange;

            if (newStockValue < 0)
            {
                throw new ConflictException(
                    "Insufficient stock.");
            }

            if (newStockValue > int.MaxValue)
            {
                throw new BadRequestException(
                    "Stock quantity exceeds the allowed limit.");
            }

            int newStock = (int)newStockValue;

            var now = DateTime.UtcNow;

            // Update only if stock hasn't changed.
            var affectedRows = await _context.Products
                .Where(p =>
                    p.Id == productId &&
                    p.Stock == expectedStock)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(p => p.Stock, newStock)
                    .SetProperty(p => p.UpdatedAt, now));

            if (affectedRows == 0)
            {
                throw new ConflictException(
                    "Stock was modified by another request. Please retry.");
            }

            var movement = new StockMovement
            {
                ProductId = productId,
                Type = type,
                QuantityChange = quantityChange,
                PreviousStock = expectedStock,
                NewStock = newStock,
                Reason = reason,
                PerformedByUserId = performedByUserId,
                CreatedAt = now
            };

            _context.StockMovements.Add(movement);

            await _context.SaveChangesAsync();

            // Saving the movement supplies its identity. The caller still owns the transaction.
            if (await _stockNotifications.TryStageAsync(movement))
                await _context.SaveChangesAsync();

            return movement;
        }
    }
}
