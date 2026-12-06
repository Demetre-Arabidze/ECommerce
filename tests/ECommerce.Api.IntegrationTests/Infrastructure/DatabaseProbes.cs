using System.Collections.Concurrent;
using System.Data.Common;
using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace ECommerce.Api.IntegrationTests.Infrastructure;

internal sealed class DatabaseProbes : SaveChangesInterceptor
{
    internal Func<ApplicationDbContext, CancellationToken, Task>? BeforeSave { get; set; }
    internal Func<ApplicationDbContext, CancellationToken, Task>? AfterSave { get; set; }
    internal Func<StockWrite, Task>? BeforeStock { get; set; }
    internal Func<ApplicationDbContext, int, Task>? BeforeCustomerRole { get; set; }
    internal Func<ApplicationDbContext, CancellationToken, Task>? BeforeRegistrationLock { get; set; }
    internal Func<ApplicationDbContext, CancellationToken, Task>? BeforeShoppingLock { get; set; }
    internal string? RegistrationEmail { get; set; }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (BeforeSave is { } beforeSave && eventData.Context is ApplicationDbContext db)
        {
            await beforeSave(db, cancellationToken);
        }

        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        if (AfterSave is { } afterSave && eventData.Context is ApplicationDbContext db)
            await afterSave(db, cancellationToken);

        return result;
    }
}

internal sealed class ApplicationLockProbe(DatabaseProbes probes) : DbCommandInterceptor
{
    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is ApplicationDbContext db
            && command.CommandText.Contains("sys.sp_getapplock", StringComparison.Ordinal))
        {
            var beforeLock = command.CommandText.Contains("@shoppingLockResult", StringComparison.Ordinal)
                ? probes.BeforeShoppingLock : probes.BeforeRegistrationLock;
            if (beforeLock is not null) await beforeLock(db, cancellationToken);
        }

        return result;
    }
}

internal sealed record StockWrite(ApplicationDbContext Db, int ProductId, int ExpectedStock, StockMovementType Type);

internal sealed class ObservedInventoryRepository(ApplicationDbContext db, DatabaseProbes probes, IStaffStockNotificationService stockNotifications) : IInventoryRepository
{
    private readonly InventoryRepository _repository = new(db, stockNotifications);

    public Task<Product?> GetProductStockAsync(int productId) => _repository.GetProductStockAsync(productId);

    public Task<IReadOnlyList<StockMovement>> GetMovementsAsync(int productId) => _repository.GetMovementsAsync(productId);

    public async Task<StockMovement> ApplyStockChangeAsync(
        int productId, int expectedStock, int quantityChange, StockMovementType type, string reason, int? performedByUserId)
    {
        if (probes.BeforeStock is { } beforeStock)
        {
            await beforeStock(new StockWrite(db, productId, expectedStock, type));
        }

        return await _repository.ApplyStockChangeAsync(productId, expectedStock, quantityChange, type, reason, performedByUserId);
    }
}

internal sealed class SqlDiagnostics : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _errors = new();

    public ILogger CreateLogger(string categoryName) => new Logger(
        categoryName == "ECommerce_API.Middlewares.ErrorHandlingMiddleware", _errors);

    internal string[] Drain()
    {
        var errors = new List<string>();
        while (_errors.TryDequeue(out var error))
        {
            errors.Add(error);
        }

        return errors.ToArray();
    }

    public void Dispose() { }

    private sealed class Logger(bool enabled, ConcurrentQueue<string> errors) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => enabled && logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel) || exception is null)
            {
                return;
            }

            // Never include exception messages, request data, SQL text, or configuration.
            var chain = new List<string>();
            for (var current = exception; current is not null; current = current.InnerException)
            {
                chain.Add(current is SqlException sql
                    ? $"SqlException [{string.Join(", ", sql.Errors.Cast<SqlError>().Select(error => error.Number))}]"
                    : current.GetType().Name);
            }

            errors.Enqueue(string.Join(" -> ", chain));
        }
    }
}
