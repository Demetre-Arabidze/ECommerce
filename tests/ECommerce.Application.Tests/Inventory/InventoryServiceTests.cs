using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.DTOs.Inventory;
using ECommerce.Application.Exceptions;
using ECommerce.Application.Services;
using ECommerce.Application.Tests.TestHelpers;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using NSubstitute;
using static ECommerce.Application.Tests.TestHelpers.CommerceFixtures;

namespace ECommerce.Application.Tests.Inventory;

public sealed class InventoryServiceTests
{
    private const int ProductId = 7;
    private const int StaffId = 22;
    private readonly IInventoryRepository _inventory = Substitute.For<IInventoryRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly InventoryService _service;

    public InventoryServiceTests()
    {
        _unitOfWork.ExecuteInventoryMutationAsync(Arg.Any<Func<Task>>()).Returns(call => call.Arg<Func<Task>>()());
        _service = new InventoryService(_inventory, _unitOfWork, CreateMapper());
    }

    [Theory]
    [InlineData(ProductStatus.Active, 0, true)]
    [InlineData(ProductStatus.Active, 2, true)]
    [InlineData(ProductStatus.Inactive, 3, false)]
    public async Task GetStockAsync_UsesInclusiveMinimumForActiveAndInactiveProducts(ProductStatus status, int stock, bool low)
    {
        var product = ArrangeProduct(stock);
        product.Status = status;
        product.MinimumStock = 2;

        var result = await _service.GetStockAsync(ProductId);

        Assert.Equal((ProductId, stock, 2, low), (result.ProductId, result.Stock, result.MinimumStock, result.IsLowStock));
    }

    [Fact]
    public async Task GetMovementsAsync_ForInactiveProduct_MapsStoredHistory()
    {
        ArrangeProduct(3).Status = ProductStatus.Inactive;
        var first = Movement(StockMovementType.StockOut, 5, -2, 3, "Dispatch");
        var second = Movement(StockMovementType.StockIn, 0, 5, 5, "Opening stock");
        second.Id = 22;
        _inventory.GetMovementsAsync(ProductId).Returns(new[] { first, second });

        var result = await _service.GetMovementsAsync(ProductId);

        Assert.Collection(result, movement => AssertMapped(first, movement), movement => AssertMapped(second, movement));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadInventory_ForMissingProduct_ThrowsNotFound(bool history)
    {
        _inventory.GetProductStockAsync(ProductId).Returns((Product?)null);

        Func<Task> read = history ? () => _service.GetMovementsAsync(ProductId) : () => _service.GetStockAsync(ProductId);
        await Assert.ThrowsAsync<NotFoundException>(read);

        await _inventory.DidNotReceive().GetMovementsAsync(ProductId);
    }

    [Theory]
    [InlineData(5, 3, 8)]
    [InlineData(0, int.MaxValue, int.MaxValue)]
    public async Task StockInAsync_WithPositiveQuantity_DelegatesSignedChangeWithinTransaction(int previous, int quantity, int next)
    {
        ArrangeProduct(previous);
        var movement = ArrangeMovement(StockMovementType.StockIn, previous, quantity, next);

        var result = await _service.StockInAsync(ProductId, Change(quantity), StaffId);

        AssertMapped(movement, result);
        await AssertDelegatedAsync(movement);
    }

    [Theory]
    [InlineData(2, 3)]
    [InlineData(5, 0)]
    public async Task StockOutAsync_WithAvailableStock_DelegatesNegativeChangeIncludingRemovalOfAllStock(int quantity, int next)
    {
        ArrangeProduct(5);
        var movement = ArrangeMovement(StockMovementType.StockOut, 5, -quantity, next);

        var result = await _service.StockOutAsync(ProductId, Change(quantity), StaffId);

        AssertMapped(movement, result);
        await AssertDelegatedAsync(movement);
    }

    [Fact]
    public async Task StockOutAsync_WithInsufficientStock_RejectsBeforeMovement()
    {
        ArrangeProduct(3);

        await Assert.ThrowsAsync<ConflictException>(() => _service.StockOutAsync(ProductId, Change(4), StaffId));

        await _unitOfWork.Received(1).ExecuteInventoryMutationAsync(Arg.Any<Func<Task>>());
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, -1)]
    [InlineData(false, 0)]
    [InlineData(false, -1)]
    public async Task ChangeStock_WithNonPositiveQuantity_RejectsBeforeTransaction(bool stockIn, int quantity)
    {
        Func<Task> change = stockIn
            ? () => _service.StockInAsync(ProductId, Change(quantity), StaffId)
            : () => _service.StockOutAsync(ProductId, Change(quantity), StaffId);

        await Assert.ThrowsAsync<BadRequestException>(change);

        await _unitOfWork.DidNotReceive().ExecuteInventoryMutationAsync(Arg.Any<Func<Task>>());
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(8, 3)]
    [InlineData(2, -3)]
    [InlineData(0, -5)]
    public async Task AdjustStockAsync_WithDifferentAbsoluteStock_DelegatesDifference(int target, int signedChange)
    {
        ArrangeProduct(5);
        var movement = ArrangeMovement(StockMovementType.Adjustment, 5, signedChange, target);

        var result = await _service.AdjustStockAsync(ProductId, new StockAdjustmentDto { NewStock = target, Reason = " Counted " }, StaffId);

        AssertMapped(movement, result);
        await AssertDelegatedAsync(movement);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(5, true)]
    public async Task AdjustStockAsync_WithInvalidOrUnchangedTarget_DoesNotWrite(int target, bool entersTransaction)
    {
        ArrangeProduct(5);

        await Assert.ThrowsAsync<BadRequestException>(() => _service.AdjustStockAsync(ProductId,
            new StockAdjustmentDto { NewStock = target, Reason = "Counted" }, StaffId));

        await _unitOfWork.Received(entersTransaction ? 1 : 0).ExecuteInventoryMutationAsync(Arg.Any<Func<Task>>());
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(501)]
    public async Task StockInAsync_WithBlankOrTooLongReason_RejectsBeforeTransaction(int length)
    {
        var request = Change(1);
        request.Reason = $" {new string('X', length)} ";

        await Assert.ThrowsAsync<BadRequestException>(() => _service.StockInAsync(ProductId, request, StaffId));

        await _unitOfWork.DidNotReceive().ExecuteInventoryMutationAsync(Arg.Any<Func<Task>>());
        await AssertNoWritesAsync();
    }

    [Fact]
    public async Task StockInAsync_ForMissingProduct_ThrowsNotFoundWithoutMovement()
    {
        _inventory.GetProductStockAsync(ProductId).Returns((Product?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.StockInAsync(ProductId, Change(1), StaffId));

        await AssertNoWritesAsync();
    }

    [Fact]
    public async Task StockInAsync_WhenRepositoryRejectsStaleStock_PropagatesConflict()
    {
        ArrangeProduct(5);
        var conflict = new ConflictException("Stock changed");
        _inventory.ApplyStockChangeAsync(ProductId, 5, 1, StockMovementType.StockIn, "Counted", StaffId)
            .Returns(Task.FromException<StockMovement>(conflict));

        var error = await Assert.ThrowsAsync<ConflictException>(() => _service.StockInAsync(ProductId, Change(1), StaffId));

        Assert.Same(conflict, error);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private Product ArrangeProduct(int stock)
    {
        var product = Product(ProductId, stock);
        _inventory.GetProductStockAsync(ProductId).Returns(product);
        return product;
    }

    private StockMovement ArrangeMovement(StockMovementType type, int previous, int signedChange, int next)
    {
        var movement = Movement(type, previous, signedChange, next, "Counted");
        _inventory.ApplyStockChangeAsync(ProductId, previous, signedChange, type, "Counted", StaffId).Returns(movement);
        return movement;
    }

    private async Task AssertDelegatedAsync(StockMovement movement)
    {
        await _unitOfWork.Received(1).ExecuteInventoryMutationAsync(Arg.Any<Func<Task>>());
        await _inventory.Received(1).ApplyStockChangeAsync(ProductId, movement.PreviousStock, movement.QuantityChange,
            movement.Type, "Counted", StaffId);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private async Task AssertNoWritesAsync()
    {
        await _inventory.AssertNoStockChangeAsync();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private static StockChangeDto Change(int quantity) => new() { Quantity = quantity, Reason = " Counted " };

    private static StockMovement Movement(StockMovementType type, int previous, int change, int next, string reason) => new()
    {
        Id = 23, ProductId = ProductId, Type = type, PreviousStock = previous, QuantityChange = change, NewStock = next,
        Reason = reason, PerformedByUserId = StaffId, CreatedAt = new DateTime(2030, 1, 2, 0, 0, 0, DateTimeKind.Utc)
    };

    private static void AssertMapped(StockMovement entity, StockMovementDto dto) =>
        Assert.Equal((entity.Id, entity.ProductId, entity.Type, entity.PreviousStock, entity.QuantityChange, entity.NewStock,
                entity.Reason, entity.PerformedByUserId, entity.CreatedAt),
            (dto.Id, dto.ProductId, dto.Type, dto.PreviousStock, dto.QuantityChange, dto.NewStock,
                dto.Reason, dto.PerformedByUserId, dto.CreatedAt));
}
