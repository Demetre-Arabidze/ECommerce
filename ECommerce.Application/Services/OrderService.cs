using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.Orders;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using MapsterMapper;

namespace ECommerce.Application.Services
{
    public class OrderService : IOrderService
    {
        private readonly IOrderRepository _orderRepository;
        private readonly ICartRepository _cartRepository;
        private readonly IAddressRepository _addressRepository;
        private readonly IInventoryRepository _inventoryRepository;
        private readonly IPricingService _pricingService;
        private readonly IGenericRepository<CartItem> _cartItemRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public OrderService(
            IOrderRepository orderRepository,
            ICartRepository cartRepository,
            IAddressRepository addressRepository,
            IInventoryRepository inventoryRepository,
            IGenericRepository<CartItem> cartItemRepository,
            IUnitOfWork unitOfWork,
            IMapper mapper,
            IPricingService pricingService)
        {
            _orderRepository = orderRepository;
            _cartRepository = cartRepository;
            _addressRepository = addressRepository;
            _inventoryRepository = inventoryRepository;
            _cartItemRepository = cartItemRepository;
            _unitOfWork = unitOfWork;
            _mapper = mapper;
            _pricingService = pricingService;
        }


        public async Task<OrderDto> CreateOrderAsync(int userId,CreateOrderDto request)
        {
            if (request.AddressId <= 0)
            {
                throw new BadRequestException(
                    "Invalid shipping address.");
            }

            if (request.PaymentMethod != PaymentMethod.CashOnDelivery)
            {
                throw new BadRequestException(
                    "This payment method is not currently supported.");
            }

            if (request.ExpectedTotalAmount is not decimal expectedTotal || expectedTotal < 0m)
            {
                throw new BadRequestException(
                    "A non-negative expected total is required.");
            }

            Order order = null!;

            await _unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                // 1. RETRIEVE CUSTOMER CART
                var cart = await _cartRepository
                    .GetByUserIdAsync(userId);

                if (cart == null || cart.Items.Count == 0)
                {
                    throw new BadRequestException(
                        "Your shopping cart is empty.");
                }

                // 2. VALIDATE SHIPPING ADDRESS
                var address = await _addressRepository
                    .GetByUserAndIdAsync(userId, request.AddressId);

                if (address == null)
                {
                    throw new NotFoundException(
                        "Shipping address not found.");
                }

                // 3. VALIDATE CART PRODUCTS
                foreach (var item in cart.Items)
                {
                    if (item.Product.Status != ProductStatus.Active)
                    {
                        throw new ConflictException(
                            $"Product '{item.Product.Name}' is no longer available.");
                    }

                    if (item.Quantity <= 0)
                    {
                        throw new BadRequestException(
                            "Invalid cart item quantity.");
                    }

                    if (item.Quantity > item.Product.Stock)
                    {
                        throw new ConflictException(
                            $"Insufficient stock for '{item.Product.Name}'.");
                    }
                }

                // 4. CALCULATE CURRENT PRODUCT PRICES AND LINE SNAPSHOTS
                var prices = await _pricingService.GetPricesAsync(
                    cart.Items.Select(i => i.Product));

                const decimal maxMoney = 9999999999999999.99m;
                const decimal shippingCost = 0m;
                const decimal taxAmount = 0m;
                decimal subtotal = 0m;
                decimal discountAmount = 0m;
                var orderItems = new List<OrderItem>();

                foreach (var item in cart.Items)
                {
                    var pricing = prices[item.ProductId];

                    decimal lineTotal =
                        pricing.OriginalPrice * item.Quantity;

                    decimal lineDiscount =
                        pricing.DiscountAmount * item.Quantity;

                    if (lineTotal > maxMoney ||
                        subtotal > maxMoney - lineTotal)
                    {
                        throw new BadRequestException(
                            "Order subtotal exceeds the allowed limit.");
                    }

                    var orderItem = new OrderItem
                    {
                        ProductId = item.ProductId,

                        ProductName = item.Product.Name,

                        UnitPrice = pricing.OriginalPrice,

                        Quantity = item.Quantity,

                        TotalPrice = lineTotal,

                        DiscountAmount = lineDiscount,

                        DiscountName = pricing.DiscountName
                    };

                    orderItems.Add(orderItem);
                    subtotal += lineTotal;
                    discountAmount += lineDiscount;
                }

                // 5. CONFIRM THE TOTAL BEFORE MAKING ANY WRITES
                decimal totalAmount = subtotal - discountAmount + shippingCost + taxAmount;

                if (totalAmount > maxMoney)
                {
                    throw new BadRequestException(
                        "Order total exceeds the allowed limit.");
                }

                if (totalAmount != expectedTotal)
                {
                    throw new ConflictException(
                        "Your order total has changed. Review the updated cart total before placing your order.");
                }

                // 6. CREATE ORDER AND SHIPPING SNAPSHOT
                order = new Order
                {
                    UserId = userId,
                    Status = OrderStatus.Pending,
                    PaymentStatus = PaymentStatus.Pending,
                    PaymentMethod = request.PaymentMethod,
                    RecipientName = address.RecipientName,
                    PhoneNumber = address.PhoneNumber,
                    AddressLine = address.AddressLine,
                    City = address.City,
                    PostalCode = address.PostalCode,
                    Country = address.Country,
                    Subtotal = subtotal,
                    DiscountAmount = discountAmount,
                    ShippingCost = shippingCost,
                    TaxAmount = taxAmount,
                    TotalAmount = totalAmount,
                    CreatedAt = DateTime.UtcNow,
                    Items = orderItems
                };

                // 7. SAVE ORDER AND ORDER ITEMS
                await _orderRepository.AddAsync(order);

                await _unitOfWork.SaveChangesAsync();

                // 8. REDUCE INVENTORY
                foreach (var item in cart.Items
                    .OrderBy(i => i.ProductId))
                {
                    await _inventoryRepository.ApplyStockChangeAsync(
                        item.ProductId,
                        item.Product.Stock,
                        -item.Quantity,
                        StockMovementType.OrderPlaced,
                        $"Order #{order.Id} placed.",
                        userId);
                }   

                // 9. CLEAR CUSTOMER CART
                foreach (var item in cart.Items.ToList())
                {
                    _cartItemRepository.Delete(item);
                    cart.Items.Remove(item);
                }

                cart.UpdatedAt = DateTime.UtcNow;

                // 10. SAVE REMAINING CHANGES
                await _unitOfWork.SaveChangesAsync();
            });

            // Transaction successfully committed.
            return _mapper.Map<OrderDto>(order);
        }

        public async Task<OrderDto> GetMyOrderByIdAsync(int userId,int orderId)
        {
            var order = await _orderRepository
                .GetByUserAndIdAsync(userId, orderId);

            if (order == null)
            {
                throw new NotFoundException(
                    "Order not found.");
            }

            return _mapper.Map<OrderDto>(order);
        }

        public async Task<PagedResult<OrderSummaryDto>> GetMyOrdersAsync(int userId,int pageNumber,int pageSize)
        {
            if (pageNumber < 1)
            {
                throw new BadRequestException(
                    "Page number must be greater than zero.");
            }

            if (pageSize < 1 || pageSize > 100)
            {
                throw new BadRequestException(
                    "Page size must be between 1 and 100.");
            }

            var result = await _orderRepository
                .GetByUserIdAsync(
                    userId,
                    pageNumber,
                    pageSize);

            return new PagedResult<OrderSummaryDto>
            {
                Items = _mapper.Map<List<OrderSummaryDto>>(
                    result.Items),

                TotalCount = result.TotalCount,
                PageNumber = result.PageNumber,
                PageSize = result.PageSize
            };
        }


        public async Task<PagedResult<OrderSummaryDto>> GetAllOrdersAsync(
            OrderQueryParameters parameters)
        {
            if (parameters.PageNumber < 1)
            {
                throw new BadRequestException(
                    "Page number must be greater than zero.");
            }

            if (parameters.PageSize < 1 ||
                parameters.PageSize > 100)
            {
                throw new BadRequestException(
                    "Page size must be between 1 and 100.");
            }

            if (parameters.UserId.HasValue &&
                parameters.UserId.Value <= 0)
            {
                throw new BadRequestException(
                    "Invalid user ID.");
            }

            if (parameters.Status.HasValue &&
                !Enum.IsDefined(parameters.Status.Value))
            {
                throw new BadRequestException(
                    "Invalid order status.");
            }

            if (parameters.PaymentStatus.HasValue &&
                !Enum.IsDefined(parameters.PaymentStatus.Value))
            {
                throw new BadRequestException(
                    "Invalid payment status.");
            }

            if (parameters.FromDate.HasValue &&
                parameters.ToDate.HasValue &&
                parameters.FromDate.Value >= parameters.ToDate.Value)
            {
                throw new BadRequestException(
                    "FromDate must be earlier than ToDate.");
            }

            var result = await _orderRepository
                .GetOrdersAsync(parameters);

            return new PagedResult<OrderSummaryDto>
            {
                Items = _mapper.Map<List<OrderSummaryDto>>(
                    result.Items),

                TotalCount = result.TotalCount,
                PageNumber = result.PageNumber,
                PageSize = result.PageSize
            };
        }
        public async Task<OrderDto> GetOrderByIdAsync(int orderId)
        {
            var order = await _orderRepository
                .GetOrderDetailsAsync(orderId);

            if (order == null)
            {
                throw new NotFoundException(
                    "Order not found.");
            }

            return _mapper.Map<OrderDto>(order);
        }


        public async Task<OrderDto> UpdateStatusAsync(int orderId,UpdateOrderStatusDto request)
        {
            if (!Enum.IsDefined(request.Status))
            {
                throw new BadRequestException(
                    "Invalid order status.");
            }

            if (request.Status == OrderStatus.Cancelled)
            {
                throw new BadRequestException(
                    "Use the cancellation endpoint to cancel an order.");
            }

            if (request.PaymentReceived &&
                request.Status != OrderStatus.Delivered)
            {
                throw new BadRequestException(
                    "Payment confirmation is only supported during delivery.");
            }

            Order order = null!;

            await _unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                var existingOrder = await _orderRepository
                    .GetForUpdateAsync(orderId);

                if (existingOrder == null)
                {
                    throw new NotFoundException(
                        "Order not found.");
                }

                order = existingOrder;

                // Repeating an already-completed transition
                // does not change the order.
                if (order.Status == request.Status)
                {
                    return;
                }

                if (!IsValidStatusTransition(
                    order.Status, request.Status))
                {
                    throw new ConflictException(
                        $"Cannot change order status from " +
                        $"{order.Status} to {request.Status}.");
                }

                // CASH ON DELIVERY PAYMENT CONFIRMATION
                if (request.Status == OrderStatus.Delivered)
                {
                    if (order.PaymentMethod !=
                        PaymentMethod.CashOnDelivery)
                    {
                        throw new ConflictException(
                            "This payment method is not supported.");
                    }

                    if (order.TotalAmount > 0m && !request.PaymentReceived)
                    {
                        throw new BadRequestException(
                            "Confirm that payment was received.");
                    }

                    order.PaymentStatus = PaymentStatus.Paid;
                }

                order.Status = request.Status;
                order.UpdatedAt = DateTime.UtcNow;

                await _unitOfWork.SaveChangesAsync();
            });

            return _mapper.Map<OrderDto>(order);
        }

        public async Task<OrderDto> CancelMyOrderAsync(int userId,int orderId)
        {
            return await CancelOrderInternalAsync(
                orderId,
                userId,
                customerOnly: true);
        }

        public async Task<OrderDto> CancelOrderAsync(int orderId,int performedByUserId)
        {
            return await CancelOrderInternalAsync(
                orderId,
                performedByUserId,
                customerOnly: false);
        }

        private static bool IsValidStatusTransition(OrderStatus currentStatus,OrderStatus newStatus)
        {
            return (currentStatus, newStatus) switch
            {
                (OrderStatus.Pending,
                 OrderStatus.Confirmed) => true,

                (OrderStatus.Confirmed,
                 OrderStatus.Processing) => true,

                (OrderStatus.Processing,
                 OrderStatus.Shipped) => true,

                (OrderStatus.Shipped,
                 OrderStatus.Delivered) => true,

                _ => false
            };
        }


        private async Task<OrderDto> CancelOrderInternalAsync(
            int orderId,
            int performedByUserId,
            bool customerOnly)
        {
            Order order = null!;

            await _unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                // 1. RETRIEVE ORDER
                var existingOrder = await _orderRepository
                    .GetForUpdateAsync(orderId);

                if (existingOrder == null)
                {
                    throw new NotFoundException(
                        "Order not found.");
                }

                order = existingOrder;

                // 2. VALIDATE CUSTOMER OWNERSHIP
                if (customerOnly &&
                    order.UserId != performedByUserId)
                {
                    throw new NotFoundException(
                        "Order not found.");
                }

                // 3. PREVENT DOUBLE CANCELLATION
                if (order.Status == OrderStatus.Cancelled)
                {
                    throw new ConflictException(
                        "This order has already been cancelled.");
                }

                // 4. VALIDATE CANCELLATION PERMISSIONS
                bool canCancel = customerOnly
                    ? order.Status is
                        OrderStatus.Pending or
                        OrderStatus.Confirmed

                    : order.Status is
                        OrderStatus.Pending or
                        OrderStatus.Confirmed or
                        OrderStatus.Processing;

                if (!canCancel)
                {
                    throw new ConflictException(
                        $"An order with status '{order.Status}' " +
                        "cannot be cancelled.");
                }

                // 5. PREVENT CANCELLATION OF PAID ORDERS
                if (order.PaymentStatus == PaymentStatus.Paid ||
                    order.PaymentStatus == PaymentStatus.Refunded)
                {
                    throw new ConflictException(
                        "This order requires a payment refund workflow.");
                }

                // 6. RESTORE INVENTORY
                var productGroups = order.Items
                    .GroupBy(i => i.ProductId)
                    .OrderBy(g => g.Key);

                foreach (var group in productGroups)
                {
                    var product = group.First().Product;

                    long quantity = group.Sum(i => (long)i.Quantity);

                    if (quantity <= 0 || quantity > int.MaxValue)
                    {
                        throw new ConflictException(
                            "Invalid inventory restoration quantity.");
                    }

                    await _inventoryRepository
                        .ApplyStockChangeAsync(
                            product.Id,
                            product.Stock,
                            (int)quantity,
                            StockMovementType.OrderCancelled,
                            $"Order #{order.Id} cancelled.",
                            performedByUserId);
                }

                // 7. UPDATE ORDER STATUS
                order.Status = OrderStatus.Cancelled;
                order.UpdatedAt = DateTime.UtcNow;

                // 8. SAVE CHANGES
                await _unitOfWork.SaveChangesAsync();
            });

            return _mapper.Map<OrderDto>(order);
        }

    }
}
