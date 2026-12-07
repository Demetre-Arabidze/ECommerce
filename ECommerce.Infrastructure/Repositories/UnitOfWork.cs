using ECommerce.Application.Contracts.Repositories;
using ECommerce.Infrastructure.Data;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Data;

namespace ECommerce.Infrastructure.Repositories
{
    public class UnitOfWork : IUnitOfWork
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<UnitOfWork> _logger;

        public UnitOfWork(ApplicationDbContext context, ILogger<UnitOfWork> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<int> SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            return await _context.SaveChangesAsync(
                cancellationToken);
        }

        public async Task ExecuteCheckoutAsync(int userId, Func<Task> operation)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                var status = await AcquireCustomerLockAsync(CartResource(userId));
                if (status is -1 or -3)
                {
                    await transaction.RollbackAsync();
                    _logger.LogWarning("Checkout lock was unavailable (SQL lock result {Result}).", status);
                    throw new CheckoutConflictException(CheckoutConflictException.InProgress,
                        "Another checkout is in progress. Retry this purchase shortly.");
                }
                if (status < 0)
                {
                    throw new InvalidOperationException("The checkout lock could not be acquired.");
                }

                await operation();
            }
            catch (Exception exception) when (IsDeadlockVictim(exception))
            {
                // SQL Server already rolled back the victim. Commit failures take the separate path below.
                _logger.LogWarning("Checkout was rolled back by SQL Server (1205).");
                throw new CheckoutConflictException(CheckoutConflictException.Contention,
                    "Inventory or checkout details changed during your purchase. Retry or review a new preview.");
            }

            await transaction.CommitAsync();
        }

        public Task ExecuteCartMutationAsync(int userId, Func<Task> operation) =>
            ExecuteShoppingMutationAsync(CartResource(userId), "The cart is busy. Try again shortly.", operation);

        public Task ExecuteWishlistMutationAsync(int userId, Func<Task> operation) =>
            ExecuteShoppingMutationAsync($"NexoraWishlist:{userId}", "The wishlist is busy. Try again shortly.", operation);

        public Task ExecuteOrderMutationAsync(int orderId, Func<Task> operation) =>
            ExecuteContentionAwareAsync("Order update", operation, IsolationLevel.Serializable, $"NexoraOrder:{orderId}");

        public Task ExecuteInventoryMutationAsync(Func<Task> operation) =>
            ExecuteContentionAwareAsync("Inventory update", operation, IsolationLevel.Serializable);

        public Task ExecuteAddressMutationAsync(int userId, Func<Task> operation) =>
            ExecuteContentionAwareAsync("Address update", operation, IsolationLevel.ReadCommitted, $"NexoraAddresses:{userId}");

        public Task ExecuteCategoryMutationAsync(Func<Task> operation) =>
            ExecuteContentionAwareAsync("Category hierarchy update", async () =>
            {
                try
                {
                    await operation();
                }
                catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 547 } sql
                    && sql.Message.Contains("FK_Discounts_Categories_CategoryId", StringComparison.Ordinal))
                {
                    _logger.LogWarning("Category mutation conflicted with the discount category foreign key (SQL 547).");
                    var deletingCategory = exception.Entries.Any(entry => entry is { Entity: Category, State: EntityState.Deleted });
                    throw new ConflictException(deletingCategory
                        ? "Cannot delete a category that is referenced by discounts."
                        : "The selected category is no longer available. Refresh and try again.");
                }
            }, IsolationLevel.Serializable, "NexoraCategoryHierarchy");

        public Task ExecuteProductImageMutationAsync(int productId, Func<Task> operation) =>
            ExecuteContentionAwareAsync("Product image update", operation, IsolationLevel.ReadCommitted, ProductImageResource(productId));

        internal async Task LockProductImagesForDemoAsync(int productId)
        {
            if (_context.Database.CurrentTransaction is null)
                throw new InvalidOperationException("Demo image locking requires an active transaction.");

            var status = await AcquireCustomerLockAsync(ProductImageResource(productId));
            if (status is -1 or -3)
                throw new ConflictException("Product images are busy. Retry demo image seeding shortly.");
            if (status < 0)
                throw new InvalidOperationException("The product image lock could not be acquired.");
        }

        private static string ProductImageResource(int productId) => $"NexoraProductImages:{productId}";

        private async Task ExecuteContentionAwareAsync(
            string operationName, Func<Task> operation, IsolationLevel isolationLevel, string? resource = null)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(isolationLevel);
            try
            {
                if (resource is not null)
                {
                    var status = await AcquireCustomerLockAsync(resource);
                    if (status is -1 or -3)
                    {
                        await transaction.RollbackAsync();
                        _logger.LogWarning("{Operation} lock was unavailable (SQL lock result {Result}).", operationName, status);
                        throw new ConflictException($"{operationName} is busy. Refresh and try again.");
                    }
                    if (status < 0)
                        throw new InvalidOperationException("The mutation lock could not be acquired.");
                }

                await operation();
            }
            catch (Exception exception) when (IsDeadlockVictim(exception))
            {
                _logger.LogWarning("{Operation} was rolled back by SQL Server (1205).", operationName);
                throw new ConflictException($"{operationName} was rolled back due to contention. Refresh and try again.");
            }

            // A commit failure may have an uncertain outcome, so leave it outside the conflict translation.
            await transaction.CommitAsync();
        }

        // Preserve the existing resource so checkout and cart writes serialize across API instances.
        private static string CartResource(int userId) => $"NexoraCheckout:{userId}";

        private async Task ExecuteShoppingMutationAsync(string resource, string busyMessage, Func<Task> operation)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            var status = await AcquireCustomerLockAsync(resource);
            if (status is -1 or -3)
                throw new ConflictException(busyMessage);
            if (status < 0)
                throw new InvalidOperationException("The shopping mutation lock could not be acquired.");

            await operation();
            await transaction.CommitAsync();
        }

        private async Task<int> AcquireCustomerLockAsync(string resource)
        {
            var status = new SqlParameter("@shoppingLockResult", SqlDbType.Int) { Direction = ParameterDirection.Output };
            await _context.Database.ExecuteSqlInterpolatedAsync($"""
                EXEC {status} = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction', @LockTimeout = 5000
                """);
            return status.Value is int result
                ? result
                : throw new InvalidOperationException("SQL Server returned no customer lock result.");
        }

        private static bool IsDeadlockVictim(Exception exception)
        {
            for (var cause = exception; cause is not null; cause = cause.InnerException)
            {
                if (cause is SqlException { Number: 1205 }) return true;
            }
            return false;
        }

        public async Task ExecuteInTransactionAsync(Func<Task> operation)
        {
            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    System.Data.IsolationLevel.Serializable);

            try
            {
                await operation();

                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();

                throw;
            }
        }
    }
}
