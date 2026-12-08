using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Modules.Inventory.Domain;
using OpenFlowErp.Modules.Inventory.Persistence;

namespace OpenFlowErp.Tests.Integration;

public sealed class InventoryValuationPersistenceTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    public InventoryValuationPersistenceTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ValuationEntry_IsAppendOnly_AndRejectsUpdateOrDelete()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();

        var wh = new Warehouse($"VW-{Guid.NewGuid():N}"[..10], "Valuation WH");
        db.Warehouses.Add(wh);

        var acc = new InventoryValuationAccount(Guid.NewGuid(), wh.Id, null, "USD");
        var entry = acc.RecordInbound(Guid.NewGuid(), StockMovementType.Receipt, 5m, 10m, "USD", new DateOnly(2026, 12, 7));

        db.ValuationAccounts.Add(acc);
        db.ValuationEntries.Add(entry);
        await db.SaveChangesAsync();

        db.Entry(entry).State = EntityState.Modified;
        var modEx = await Assert.ThrowsAsync<InventoryDomainException>(() => db.SaveChangesAsync());
        Assert.Equal(InventoryErrorKind.Conflict, modEx.Kind);

        db.Entry(entry).State = EntityState.Deleted;
        var delEx = await Assert.ThrowsAsync<InventoryDomainException>(() => db.SaveChangesAsync());
        Assert.Equal(InventoryErrorKind.Conflict, delEx.Kind);
    }

    [Fact]
    public async Task ValuationEntry_RejectsDuplicateSourceStockMovementId()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();

        var wh = new Warehouse($"VD-{Guid.NewGuid():N}"[..10], "Dup WH");
        db.Warehouses.Add(wh);

        var movementId = Guid.NewGuid();
        var acc1 = new InventoryValuationAccount(Guid.NewGuid(), wh.Id, null, "USD");
        var acc2 = new InventoryValuationAccount(Guid.NewGuid(), wh.Id, null, "USD");

        db.ValuationAccounts.AddRange(acc1, acc2);
        db.ValuationEntries.Add(acc1.RecordInbound(movementId, StockMovementType.Receipt, 5m, 10m, "USD", new DateOnly(2026, 12, 7)));
        await db.SaveChangesAsync();

        db.ValuationEntries.Add(acc2.RecordInbound(movementId, StockMovementType.Receipt, 3m, 10m, "USD", new DateOnly(2026, 12, 7)));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}
