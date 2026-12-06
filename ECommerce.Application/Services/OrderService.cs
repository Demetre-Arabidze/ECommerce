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
        private readonly ICheckoutConfirmation _confirmation;
        private readonly IOrderNotificationService _notifications;

        public OrderService(
            IOrderRepository orderRepository,
            ICartRepository cartRepository,
            IAddressRepository addressRepository,
            IInventoryRepository inventoryRepository,
            IGenericRepository<CartItem> cartItemRepository,
            IUnitOfWork unitOfWork,
            IMapper mapper,
            IPricingService pricingService,
            ICheckoutConfirmation confirmation,
            IOrderNotificationService notifications)
        {
            _orderRepository = orderRepository;
            _cartRepository = cartRepository;
            _addressRepository = addressRepository;
            _inventoryRepository = inventoryRepository;
            _cartItemRepository = cartItemRepository;
            _unitOfWork = unitOfWork;
            _mapper = mapper;
            _pricingService = pricingService;
            _confirmation = confirmation;
            _notifications = notifications;
        }


        public async Task<CheckoutPreviewDto> PreviewAsync(int userId, CheckoutPreviewRequest request)
        {
            ValidateSelection(request.AddressId, request.PaymentMethod);
            var (purchase, _) = await BuildPurchaseAsync(userId, request.AddressId, request.PaymentMethod);
            var confirmation = _confirmation.Issue(userId, CheckoutFingerprint.Purchase(purchase));
            return new CheckoutPreviewDto(purchase, confirmation.Token, confirmation.ExpiresAt);
        }

        public async Task<OrderDto> CreateOrderAsync(int userId, CreateOrderDto request)
        {
            if (request.AddressId <= 0)
                throw new BadRequestException("Invalid shipping address.");
            if (request.ExpectedTotalAmount is not decimal expectedTotal || expectedTotal < 0m || expectedTotal > CommerceLimits.MaxStoredMoney)
                throw new BadRequestException("A valid non-negative expected total is required.");
            if (!Guid.TryParseExact(request.IdempotencyKey, "D", out var key) || key == Guid.Empty
                || request.IdempotencyKey.Length != 36)
            {
                throw new BadRequestException("A non-empty checkout UUID in standard format is required.");
            }
            if (string.IsNullOrWhiteSpace(request.ConfirmationToken) || request.ConfirmationToken.Length > 256)
                throw new BadRequestException("A checkout confirmation token is required.");

            var fingerprint = CheckoutFingerprint.Submission(request);
            Order order = null!;
            await _unitOfWork.ExecuteCheckoutAsync(userId, async () =>
            {
                var previous = await _orderRepository.GetByCheckoutKeyAsync(userId, key);
                if (previous is not null)
                {
                    if (!string.Equals(previous.CheckoutRequestFingerprint, fingerprint, StringComparison.Ordinal))
                    {
                        throw new CheckoutConflictException(CheckoutConflictException.IncompatibleKey,
                            "This checkout key is already associated with a different purchase request.");
                    }

                    order = previous;
                    return;
                }

                if (expectedTotal > CommerceLimits.MaxOrderSubtotal || decimal.Round(expectedTotal, 2) != expectedTotal)
                    throw new BadRequestException("Expected order total must be within the order limit and in whole cents.");

                ValidateSelection(request.AddressId, request.PaymentMethod);
                var reviewedFingerprint = _confirmation.Validate(userId, request.ConfirmationToken);
                var (purchase, cart) = await BuildPurchaseAsync(userId, request.AddressId, request.PaymentMethod);

                if (purchase.TotalAmount != expectedTotal)
                {
                    throw new CheckoutConflictException(CheckoutConflictException.ConfirmationRequired,
                        "Your order total has changed. Review the updated cart total before placing your order.");
                }
                if (!string.Equals(reviewedFingerprint, CheckoutFingerprint.Purchase(purchase), StringComparison.Ordinal))
                {
                    throw new CheckoutConflictException(CheckoutConflictException.ConfirmationRequired,
                        "Your purchase details changed. Review a new preview before placing your order.");
                }

                var address = purchase.ShippingAddress;
                order = new Order
                {
                    UserId = userId,
                    CheckoutKey = key,
                    CheckoutRequestFingerprint = fingerprint,
                    PaymentMethod = purchase.PaymentMethod,
                    RecipientName = address.RecipientName,
                    PhoneNumber = address.PhoneNumber,
                    AddressLine = address.AddressLine,
                    City = address.City,
                    PostalCode = address.PostalCode,
                    Country = address.Country,
                    Subtotal = purchase.Subtotal,
                    DiscountAmount = purchase.DiscountAmount,
                    ShippingCost = purchase.ShippingCost,
                    TaxAmount = purchase.TaxAmount,
                    TotalAmount = purchase.TotalAmount,
                    Items = purchase.Items.Select(line => new OrderItem
                    {
                        ProductId = line.ProductId,
                        ProductName = line.ProductName,
                        UnitPrice = line.UnitPrice,
                        Quantity = line.Quantity,
                        TotalPrice = line.TotalPrice,
                        DiscountAmount = line.DiscountAmount,
                        DiscountName = line.DiscountName
                    }).ToList()
                };

                await _orderRepository.AddAsync(order);
                await _unitOfWork.SaveChangesAsync();
                foreach (var item in cart.Items.OrderBy(item => item.ProductId))
                {
                    await _inventoryRepository.ApplyStockChangeAsync(item.ProductId, item.Product.Stock, -item.Quantity,
                        StockMovementType.OrderPlaced, $"Order #{order.Id} placed.", userId);
                }

                foreach (var item in cart.Items.ToList())
                {
                    _cartItemRepository.Delete(item);
                    cart.Items.Remove(item);
                }
                cart.UpdatedAt = DateTime.UtcNow;
                await _notifications.StagePlacedAsync(order);
                await _unitOfWork.SaveChangesAsync();
            });

            return _mapper.Map<OrderDto>(order);
        }

        private static void ValidateSelection(int addressId, PaymentMethod method)
        {
            if (addressId <= 0)
                throw new BadRequestException("Invalid shipping address.");
            if (method != PaymentMethod.CashOnDelivery)
                throw new BadRequestException("This payment method is not currently supported.");
        }

        private async Task<(PurchaseSnapshot Purchase, Cart Cart)> BuildPurchaseAsync(
            int userId, int addressId, PaymentMethod paymentMethod)
        {
            var cart = await _cartRepository.GetByUserIdAsync(userId);
            if (cart is null || cart.Items.Count == 0)
                throw new BadRequestException("Your shopping cart is empty.");

            var address = await _addressRepository.GetByUserAndIdAsync(userId, addressId)
                ?? throw new NotFoundException("Shipping address not found.");

            if (CommerceLimits.GetCartLimitMessage(cart.Items.Select(item => ((long)item.Quantity, item.Product.Price))) is { } message)
                throw new BadRequestException(message);

            foreach (var item in cart.Items)
            {
                if (item.Product.Status != ProductStatus.Active)
                    throw new ConflictException($"Product '{item.Product.Name}' is no longer available.");
                if (item.Quantity > item.Product.Stock)
                    throw new ConflictException($"Insufficient stock for '{item.Product.Name}'.");
            }

            var prices = await _pricingService.GetPricesAsync(cart.Items.Select(item => item.Product));
            var lines = new List<CheckoutLine>(cart.Items.Count);
            decimal subtotal = 0m;
            decimal discount = 0m;
            foreach (var item in cart.Items.OrderBy(item => item.ProductId))
            {
                var price = prices[item.ProductId];
                var line = new CheckoutLine(item.ProductId, item.Product.Name, item.Quantity, price.OriginalPrice,
                    price.FinalPrice, price.DiscountId, price.DiscountName, price.DiscountAmount);
                if (line.UnitPrice is < 0m or > CommerceLimits.MaxProductPrice)
                    throw new BadRequestException("A cart item has an invalid price.");
                if (subtotal + line.TotalPrice > CommerceLimits.MaxOrderSubtotal)
                    throw new BadRequestException(CommerceLimits.SubtotalLimitMessage);
                if (line.UnitDiscountAmount < 0m || line.UnitDiscountAmount > line.UnitPrice)
                    throw new BadRequestException("A cart item has an invalid discount.");

                lines.Add(line);
                subtotal += line.TotalPrice;
                discount += line.DiscountAmount;
            }

            const decimal shipping = 0m;
            const decimal tax = 0m;
            var total = subtotal - discount + shipping + tax;
            if (total < 0m || total > CommerceLimits.MaxOrderSubtotal)
                throw new BadRequestException("Order total exceeds the allowed limit.");

            var snapshot = new OrderShippingAddressDto
            {
                RecipientName = address.RecipientName,
                PhoneNumber = address.PhoneNumber,
                AddressLine = address.AddressLine,
                City = address.City,
                PostalCode = address.PostalCode,
                Country = address.Country
            };
            return (new PurchaseSnapshot(addressId, snapshot, paymentMethod, "GEL", lines, subtotal, discount, shipping, tax, total), cart);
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

            await _unitOfWork.ExecuteOrderMutationAsync(orderId, async () =>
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

                await _notifications.StageStatusChangeAsync(order);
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

            await _unitOfWork.ExecuteOrderMutationAsync(orderId, async () =>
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
                await _notifications.StageStatusChangeAsync(order);
                await _unitOfWork.SaveChangesAsync();
            });

            return _mapper.Map<OrderDto>(order);
        }

    }
}
