using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Inventory.Domain;
using OpenFlowErp.Modules.Inventory.Persistence;

namespace OpenFlowErp.Tests.Unit;

public sealed class InventoryValuationDomainTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);

    [Fact]
    public void AccountCreation_ValidatesIdsCurrencyAndMethod()
    {
        var acc = new InventoryValuationAccount(Guid.NewGuid(), Guid.NewGuid(), null, "usd");
        Assert.Equal("USD", acc.CurrencyCode);
        Assert.Equal(ValuationMethod.MovingAverageCost, acc.ValuationMethod);
        Assert.Equal(0m, acc.QuantityOnHand);
        Assert.Equal(0m, acc.TotalValue);
        Assert.Equal(0m, acc.MovingAverageUnitCost);

        Assert.Throws<InventoryDomainException>(() =>
            new InventoryValuationAccount(Guid.Empty, Guid.NewGuid(), null, "USD"));
        Assert.Throws<InventoryDomainException>(() =>
            new InventoryValuationAccount(Guid.NewGuid(), Guid.Empty, null, "USD"));
        Assert.Throws<InventoryDomainException>(() =>
            new InventoryValuationAccount(Guid.NewGuid(), Guid.NewGuid(), null, "US"));
        Assert.Throws<InventoryDomainException>(() =>
            new InventoryValuationAccount(Guid.NewGuid(), Guid.NewGuid(), null, "USD", (ValuationMethod)99));
    }

    [Fact]
    public void MovingAverageCost_RecalculatesOnInbound_AndIssuesAtCurrentMac()
    {
        var acc = new InventoryValuationAccount(Guid.NewGuid(), Guid.NewGuid(), null, "EUR");

        // Receive 10 @ 10.00 -> Total 100.00, MAC 10.00
        var e1 = acc.RecordInbound(Guid.NewGuid(), StockMovementType.Receipt, 10m, 10m, "EUR", Today);
        Assert.Equal(10m, acc.QuantityOnHand);
        Assert.Equal(100m, acc.TotalValue);
        Assert.Equal(10m, acc.MovingAverageUnitCost);
        Assert.Equal(100m, e1.TotalValueChange);

        // Receive 10 @ 20.00 -> Total 300.00, MAC 15.00
        var e2 = acc.RecordInbound(Guid.NewGuid(), StockMovementType.Receipt, 10m, 20m, "EUR", Today);
        Assert.Equal(20m, acc.QuantityOnHand);
        Assert.Equal(300m, acc.TotalValue);
        Assert.Equal(15m, acc.MovingAverageUnitCost);
        Assert.Equal(200m, e2.TotalValueChange);

        // Issue 5 -> @ MAC 15.00 -> -75.00, Remaining 15 @ 225.00, MAC 15.00
        var e3 = acc.RecordOutbound(Guid.NewGuid(), StockMovementType.Issue, 5m, "EUR", Today);
        Assert.Equal(15m, acc.QuantityOnHand);
        Assert.Equal(225m, acc.TotalValue);
        Assert.Equal(15m, acc.MovingAverageUnitCost);
        Assert.Equal(-5m, e3.QuantityChange);
        Assert.Equal(-75m, e3.TotalValueChange);
        Assert.Equal(15m, e3.UnitCost);
    }

    [Fact]
    public void ZeroQuantity_ClearsTotalValueAndAverageCost_WithoutRoundingDust()
    {
        var acc = new InventoryValuationAccount(Guid.NewGuid(), Guid.NewGuid(), null, "USD");

        // Receive 3 @ 10.0001 -> Total 30.0003, MAC 10.0001
        acc.RecordInbound(Guid.NewGuid(), StockMovementType.Receipt, 3m, 10.0001m, "USD", Today);
        // Issue 2 -> remaining 1
        acc.RecordOutbound(Guid.NewGuid(), StockMovementType.Issue, 2m, "USD", Today);
        // Issue final 1 -> must zero out TotalValue and MovingAverageUnitCost exactly
        var finalEntry = acc.RecordOutbound(Guid.NewGuid(), StockMovementType.Issue, 1m, "USD", Today);

        Assert.Equal(0m, acc.QuantityOnHand);
        Assert.Equal(0m, acc.TotalValue);
        Assert.Equal(0m, acc.MovingAverageUnitCost);
        Assert.Equal(0m, finalEntry.ResultingQuantity);
        Assert.Equal(0m, finalEntry.ResultingInventoryValue);
        Assert.Equal(0m, finalEntry.ResultingMovingAverageUnitCost);
    }

    [Fact]
    public void NegativeValueAndInsufficientStock_AreRejected()
    {
        var acc = new InventoryValuationAccount(Guid.NewGuid(), Guid.NewGuid(), null, "USD");
        acc.RecordInbound(Guid.NewGuid(), StockMovementType.Receipt, 5m, 10m, "USD", Today);

        Assert.Throws<InventoryDomainException>(() =>
            acc.RecordInbound(Guid.NewGuid(), StockMovementType.Receipt, 1m, -1m, "USD", Today));

        var ex = Assert.Throws<InventoryDomainException>(() =>
            acc.RecordOutbound(Guid.NewGuid(), StockMovementType.Issue, 6m, "USD", Today));
        Assert.Equal(InventoryErrorKind.InsufficientStock, ex.Kind);
    }

    [Fact]
    public void CurrencyMismatch_And_QuantityPrecisionViolation_AreRejected()
    {
        var acc = new InventoryValuationAccount(Guid.NewGuid(), Guid.NewGuid(), null, "USD");

        var currencyEx = Assert.Throws<InventoryDomainException>(() =>
            acc.RecordInbound(Guid.NewGuid(), StockMovementType.Receipt, 1m, 10m, "EUR", Today));
        Assert.Equal(InventoryErrorKind.Conflict, currencyEx.Kind);

        Assert.Throws<InventoryDomainException>(() =>
            acc.RecordInbound(Guid.NewGuid(), StockMovementType.Receipt, 1.5m, 10m, "USD", Today, allowedQuantityPrecision: 0));
    }

    [Fact]
    public void Reversal_ReferencesOriginalEntry_AndRejectsMismatchedAccount()
    {
        var acc1 = new InventoryValuationAccount(Guid.NewGuid(), Guid.NewGuid(), null, "USD");
        var acc2 = new InventoryValuationAccount(Guid.NewGuid(), Guid.NewGuid(), null, "USD");

        var orig = acc1.RecordInbound(Guid.NewGuid(), StockMovementType.Receipt, 10m, 12m, "USD", Today);
        var rev = acc1.RecordReversal(orig, Guid.NewGuid(), StockMovementType.AdjustmentOut, Today);

        Assert.Equal(orig.Id, rev.ReversedValuationEntryId);
        Assert.Equal(0m, acc1.QuantityOnHand);
        Assert.Equal(0m, acc1.TotalValue);
        Assert.Equal(0m, acc1.MovingAverageUnitCost);

        Assert.Throws<InventoryDomainException>(() =>
            acc2.RecordReversal(orig, Guid.NewGuid(), StockMovementType.AdjustmentOut, Today));
    }

    [Fact]
    public void EfCoreModel_ConfiguresPrecisionAndUniqueSourceMovementIndex()
    {
        var builder = new DbContextOptionsBuilder<PostgresInventoryDbContext>();
        ModuleDbContextOptions.Configure(
            builder,
            DatabaseProvider.PostgreSQL,
            "Host=localhost;Database=unused",
            InventoryDbContext.SchemaName);

        using var context = new PostgresInventoryDbContext(builder.Options);

        var accountType = context.Model.FindEntityType(typeof(InventoryValuationAccount))!;
        Assert.Equal(18, accountType.FindProperty(nameof(InventoryValuationAccount.QuantityOnHand))!.GetPrecision());
        Assert.Equal(6, accountType.FindProperty(nameof(InventoryValuationAccount.QuantityOnHand))!.GetScale());
        Assert.Equal(18, accountType.FindProperty(nameof(InventoryValuationAccount.TotalValue))!.GetPrecision());
        Assert.Equal(4, accountType.FindProperty(nameof(InventoryValuationAccount.TotalValue))!.GetScale());
        Assert.Equal(18, accountType.FindProperty(nameof(InventoryValuationAccount.MovingAverageUnitCost))!.GetPrecision());
        Assert.Equal(6, accountType.FindProperty(nameof(InventoryValuationAccount.MovingAverageUnitCost))!.GetScale());

        var entryType = context.Model.FindEntityType(typeof(InventoryValuationEntry))!;
        var sourceIdx = entryType.GetIndexes().Single(i =>
            i.Properties.Count == 1 && i.Properties[0].Name == nameof(InventoryValuationEntry.SourceStockMovementId));
        Assert.True(sourceIdx.IsUnique);
    }

    [Fact]
    public void RecordTransferInbound_PreservesExactTotalValue_EvenForNonTerminatingUnitCost()
    {
        var source = new InventoryValuationAccount(Guid.NewGuid(), Guid.NewGuid(), null, "USD");
        var dest = new InventoryValuationAccount(source.ProductId, Guid.NewGuid(), null, "USD");
        var date = new DateOnly(2026, 6, 1);

        source.RecordInbound(Guid.NewGuid(), StockMovementType.OpeningBalance, 7m, 3.333333m, "USD", date);
        var outEntry = source.RecordOutbound(Guid.NewGuid(), StockMovementType.TransferOut, 3m, "USD", date);
        var transferredValue = -outEntry.TotalValueChange;

        var inEntry = dest.RecordTransferInbound(
            Guid.NewGuid(),
            StockMovementType.TransferIn,
            3m,
            transferredValue,
            "USD",
            date);

        Assert.Equal(transferredValue, inEntry.TotalValueChange);
        Assert.Equal(transferredValue, dest.TotalValue);
        Assert.Equal(23.3333m, source.TotalValue + dest.TotalValue);
    }

    [Fact]
    public void RecordTransferInbound_RejectsNegativeTransferredValue()
    {
        var dest = new InventoryValuationAccount(Guid.NewGuid(), Guid.NewGuid(), null, "USD");

        Assert.Throws<InventoryDomainException>(() =>
            dest.RecordTransferInbound(
                Guid.NewGuid(),
                StockMovementType.TransferIn,
                2m,
                -10m,
                "USD",
                new DateOnly(2026, 6, 1)));
    }
}
