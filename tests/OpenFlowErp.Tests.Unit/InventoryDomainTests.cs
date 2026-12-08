using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Inventory.Domain;

namespace OpenFlowErp.Tests.Unit;

public sealed class InventoryDomainTests
{
    [Fact]
    public void StorageLocation_RejectsSelfParenting()
    {
        var location = new StorageLocation(Guid.NewGuid(), "bin-a1", "Bin A1");

        Assert.Equal("BIN-A1", location.Code);
        Assert.Throws<InventoryDomainException>(() =>
            location.Update("Bin A1", location.Id));
    }

    [Theory]
    [InlineData(5.0, 0, 5)]
    [InlineData(5.5000, 1, 5.5)]
    [InlineData(12.345, 3, 12.345)]
    public void QuantityPrecisionValidator_AcceptsValidPrecision(decimal input, int precision, decimal expected)
    {
        var result = QuantityPrecisionValidator.ValidatePositive(input, precision);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(1.5, 0)]
    [InlineData(1.25, 1)]
    [InlineData(0.1234567, 6)]
    public void QuantityPrecisionValidator_RejectsExcessPrecision(decimal input, int precision)
    {
        Assert.Throws<InventoryDomainException>(() =>
            QuantityPrecisionValidator.ValidatePositive(input, precision));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void QuantityPrecisionValidator_RejectsNonPositiveQuantity(decimal input)
    {
        Assert.Throws<InventoryDomainException>(() =>
            QuantityPrecisionValidator.ValidatePositive(input, 2));
    }

    [Fact]
    public void StockBalance_ApplyDelta_UpdatesQuantityAndIncrementsVersion()
    {
        var balance = new StockBalance(Guid.NewGuid(), Guid.NewGuid(), null);
        Assert.Equal(0m, balance.QuantityOnHand);
        Assert.Equal(1L, balance.Version);

        balance.ApplyDelta(10.5m);
        Assert.Equal(10.5m, balance.QuantityOnHand);
        Assert.Equal(2L, balance.Version);

        balance.ApplyDelta(-4.25m);
        Assert.Equal(6.25m, balance.QuantityOnHand);
        Assert.Equal(3L, balance.Version);
    }

    [Fact]
    public void StockBalance_ApplyDelta_ThrowsInsufficientStockWhenResultNegative()
    {
        var balance = new StockBalance(Guid.NewGuid(), Guid.NewGuid(), null);
        balance.ApplyDelta(5m);

        var ex = Assert.Throws<InventoryDomainException>(() => balance.ApplyDelta(-6m));

        Assert.Equal(InventoryErrorKind.InsufficientStock, ex.Kind);
        Assert.Equal(5m, balance.QuantityOnHand);
        Assert.Equal(2L, balance.Version);
    }

    [Fact]
    public void StockMovement_RejectsNonPositiveQuantity()
    {
        Assert.Throws<InventoryDomainException>(() => new StockMovement(
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            StockMovementType.Receipt,
            0m,
            "REF-1",
            "Initial",
            DateTimeOffset.UtcNow));
    }

    [Theory]
    [InlineData(StockMovementType.OpeningBalance, 10, 10)]
    [InlineData(StockMovementType.Receipt, 10, 10)]
    [InlineData(StockMovementType.AdjustmentIn, 10, 10)]
    [InlineData(StockMovementType.TransferIn, 10, 10)]
    [InlineData(StockMovementType.Issue, 10, -10)]
    [InlineData(StockMovementType.AdjustmentOut, 10, -10)]
    [InlineData(StockMovementType.TransferOut, 10, -10)]
    public void StockMovementType_ToSignedQuantity_ReturnsExpectedSign(
        StockMovementType type,
        decimal qty,
        decimal expected)
    {
        Assert.Equal(expected, type.ToSignedQuantity(qty));
    }

    [Theory]
    [InlineData(PostgresErrorCodes.SerializationFailure, null, true)]
    [InlineData(PostgresErrorCodes.DeadlockDetected, null, true)]
    [InlineData(PostgresErrorCodes.UniqueViolation, "IX_stock_balances_ProductId_WarehouseId", true)]
    [InlineData(PostgresErrorCodes.UniqueViolation, "IX_stock_balances_ProductId_WarehouseId_StorageLocationId", true)]
    [InlineData(PostgresErrorCodes.UniqueViolation, "IX_stock_operation_idempotencies_IdempotencyKey", true)]
    [InlineData(PostgresErrorCodes.UniqueViolation, "IX_products_Sku", false)]
    [InlineData(PostgresErrorCodes.ForeignKeyViolation, null, false)]
    [InlineData(PostgresErrorCodes.CheckViolation, null, false)]
    public void IsRetryableStockConcurrency_ClassifiesPostgresExceptionsCorrectly(
        string sqlState,
        string? constraintName,
        bool expectedRetryable)
    {
        var pgEx = new PostgresException(
            "err", "ERROR", "ERROR", sqlState,
            constraintName: constraintName);
        var dbEx = new DbUpdateException("update failed", pgEx);

        Assert.Equal(expectedRetryable, InventoryStockService.IsRetryableStockConcurrency(dbEx));
    }

    [Fact]
    public void IsRetryableStockConcurrency_RetriesDbUpdateConcurrencyException()
    {
        Assert.True(InventoryStockService.IsRetryableStockConcurrency(new DbUpdateConcurrencyException()));
    }
}
