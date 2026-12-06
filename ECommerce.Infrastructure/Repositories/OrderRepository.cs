using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Repositories
{
    public class OrderRepository : GenericRepository<Order>, IOrderRepository
    {
        private readonly ApplicationDbContext _context;

        public OrderRepository(ApplicationDbContext context)
            : base(context)
        {
            _context = context;
        }

        public Task<Order?> GetByCheckoutKeyAsync(int userId, Guid key) =>
            // The checkout lock already protects this customer's keys. Avoid a Serializable
            // range lock over missing keys that could block other customers' order inserts.
            _context.Orders.FromSqlInterpolated($"""
                SELECT * FROM [Orders] WITH (READCOMMITTED) WHERE [UserId] = {userId} AND [CheckoutKey] = {key}
                """).AsNoTracking().Include(order => order.Items).AsSplitQuery().SingleOrDefaultAsync();

        // GET CUSTOMER ORDER DETAILS
        public async Task<Order?> GetByUserAndIdAsync(
            int userId,
            int orderId)
        {
            return await _context.Orders
                .AsNoTracking()
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o =>
                    o.UserId == userId &&
                    o.Id == orderId);
        }

        // GET CUSTOMER ORDER HISTORY
        public async Task<PagedResult<Order>> GetByUserIdAsync(
            int userId,
            int pageNumber,
            int pageSize)
        {
            var query = _context.Orders
                .AsNoTracking()
                .Where(o => o.UserId == userId);

            var totalCount = await query.CountAsync();

            long offset = (long)(pageNumber - 1) * pageSize;

            var orders = new List<Order>();

            if (offset < totalCount)
            {
                orders = await query
                    .OrderByDescending(o => o.CreatedAt)
                    .ThenByDescending(o => o.Id)
                    .Skip((int)offset)
                    .Take(pageSize)
                    .Include(o => o.Items)
                    .AsSplitQuery()
                    .ToListAsync();
            }

            return new PagedResult<Order>
            {
                Items = orders,
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize
            };
        }

        public async Task<Order?> GetOrderDetailsAsync(int orderId)
        {
            return await _context.Orders
                .AsNoTracking()
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId);
        }

        public async Task<Order?> GetForUpdateAsync(int orderId)
        {
            return await _context.Orders
                .Include(o => o.Items)
                    .ThenInclude(i => i.Product)
                .FirstOrDefaultAsync(o => o.Id == orderId);
        }


        public async Task<PagedResult<Order>> GetOrdersAsync(OrderQueryParameters parameters)
        {
            var query = _context.Orders
                .AsNoTracking()
                .AsQueryable();

            // FILTER BY CUSTOMER
            if (parameters.UserId.HasValue)
            {
                query = query.Where(o =>
                    o.UserId == parameters.UserId.Value);
            }

            // FILTER BY ORDER STATUS
            if (parameters.Status.HasValue)
            {
                query = query.Where(o =>
                    o.Status == parameters.Status.Value);
            }

            // FILTER BY PAYMENT STATUS
            if (parameters.PaymentStatus.HasValue)
            {
                query = query.Where(o =>
                    o.PaymentStatus == parameters.PaymentStatus.Value);
            }

            // FILTER BY DATE
            if (parameters.FromDate.HasValue)
            {
                query = query.Where(o =>
                    o.CreatedAt >= parameters.FromDate.Value);
            }

            if (parameters.ToDate.HasValue)
            {
                query = query.Where(o =>
                    o.CreatedAt < parameters.ToDate.Value);
            }

            // COUNT MATCHING ORDERS
            var totalCount = await query.CountAsync();

            long offset =
                (long)(parameters.PageNumber - 1) *
                parameters.PageSize;

            var orders = new List<Order>();

            if (offset < totalCount)
            {
                orders = await query
                    .OrderByDescending(o => o.CreatedAt)
                    .ThenByDescending(o => o.Id)
                    .Skip((int)offset)
                    .Take(parameters.PageSize)
                    .Include(o => o.Items)
                    .AsSplitQuery()
                    .ToListAsync();
            }

            return new PagedResult<Order>
            {
                Items = orders,
                TotalCount = totalCount,
                PageNumber = parameters.PageNumber,
                PageSize = parameters.PageSize
            };
        }

        public async Task<bool> HasDeliveredProductAsync(int userId,int productId)
        {
            return await _context.OrderItems
                .AnyAsync(oi =>
                    oi.ProductId == productId &&
                    oi.Order.UserId == userId &&
                    oi.Order.Status == OrderStatus.Delivered);
        }
    }
}
