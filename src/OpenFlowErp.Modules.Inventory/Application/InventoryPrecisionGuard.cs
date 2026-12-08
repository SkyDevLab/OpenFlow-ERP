using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Inventory.Persistence;

namespace OpenFlowErp.Modules.Inventory.Application;

internal sealed class InventoryPrecisionGuard : IUnitPrecisionChangeGuard
{
    private readonly InventoryDbContext _dbContext;

    public InventoryPrecisionGuard(InventoryDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<UnitPrecisionCheckResult> CanReducePrecisionAsync(
        Guid unitOfMeasureId,
        int newPrecision,
        IReadOnlyCollection<Guid> productIdsUsingUnit,
        CancellationToken cancellationToken = default)
    {
        if (productIdsUsingUnit.Count == 0)
        {
            return new UnitPrecisionCheckResult(true);
        }

        var nonZeroBalances = await _dbContext.StockBalances
            .AsNoTracking()
            .Where(b => productIdsUsingUnit.Contains(b.ProductId) && b.QuantityOnHand != 0m)
            .Select(b => b.QuantityOnHand)
            .ToListAsync(cancellationToken);

        foreach (var qty in nonZeroBalances)
        {
            var normalized = qty / 1.0000000000000000000000000000m;
            if (normalized.Scale > newPrecision)
            {
                return new UnitPrecisionCheckResult(
                    false,
                    $"Cannot reduce unit of measure precision to {newPrecision} because existing stock balance '{normalized}' has higher decimal precision.");
            }
        }

        return new UnitPrecisionCheckResult(true);
    }
}
