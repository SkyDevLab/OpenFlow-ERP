using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Inventory.Persistence;

namespace OpenFlowErp.Modules.Inventory.Application;

internal sealed class InventoryValuationQueryService
{
    private readonly InventoryDbContext _dbContext;
    private readonly ICatalogQueryService _catalogQueryService;

    public InventoryValuationQueryService(
        InventoryDbContext dbContext,
        ICatalogQueryService catalogQueryService)
    {
        _dbContext = dbContext;
        _catalogQueryService = catalogQueryService;
    }

    public async Task<ProductValuationDetailDto?> GetProductValuationAsync(
        Guid productId,
        CancellationToken ct)
    {
        var product = await _catalogQueryService.GetProductByIdAsync(productId, ct);
        if (product is null)
        {
            return null;
        }

        var balances = await (
            from b in _dbContext.StockBalances.AsNoTracking()
            where b.ProductId == productId
            join w in _dbContext.Warehouses.AsNoTracking() on b.WarehouseId equals w.Id
            join l in _dbContext.StorageLocations.AsNoTracking() on b.StorageLocationId equals l.Id into locs
            from l in locs.DefaultIfEmpty()
            select new
            {
                BalanceId = b.Id,
                b.WarehouseId,
                WarehouseCode = w.Code,
                WarehouseName = w.Name,
                b.StorageLocationId,
                StorageLocationCode = l != null ? l.Code : null,
                StorageLocationName = l != null ? l.Name : null,
                b.QuantityOnHand,
                b.UpdatedAtUtc
            })
            .ToListAsync(ct);

        var accounts = await _dbContext.ValuationAccounts
            .AsNoTracking()
            .Where(a => a.ProductId == productId)
            .Select(a => new
            {
                a.WarehouseId,
                a.StorageLocationId,
                a.MovingAverageUnitCost,
                a.TotalValue,
                a.CurrencyCode,
                a.UpdatedAtUtc
            })
            .ToListAsync(ct);

        var accountByLocation = accounts.ToDictionary(
            a => (a.WarehouseId, a.StorageLocationId));

        var locations = balances
            .Select(b =>
            {
                accountByLocation.TryGetValue((b.WarehouseId, b.StorageLocationId), out var account);
                return new ProductLocationValuationDto(
                    b.BalanceId,
                    b.WarehouseId,
                    b.WarehouseCode,
                    b.WarehouseName,
                    b.StorageLocationId,
                    b.StorageLocationCode,
                    b.StorageLocationName,
                    b.QuantityOnHand,
                    account?.MovingAverageUnitCost ?? 0m,
                    account?.TotalValue ?? 0m,
                    account?.CurrencyCode,
                    b.UpdatedAtUtc ?? account?.UpdatedAtUtc);
            })
            .OrderBy(x => x.WarehouseCode, StringComparer.Ordinal)
            .ThenBy(x => x.StorageLocationCode, StringComparer.Ordinal)
            .ToList();

        var totalQuantityOnHand = locations.Sum(x => x.QuantityOnHand);
        var totalInventoryValue = locations.Sum(x => x.TotalValue);
        var weightedAverageUnitCost = totalQuantityOnHand == 0m
            ? 0m
            : decimal.Round(totalInventoryValue / totalQuantityOnHand, 6, MidpointRounding.AwayFromZero);

        var currencyCode = locations
            .Select(x => x.CurrencyCode)
            .FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));

        return new ProductValuationDetailDto(
            product.Id,
            product.Sku,
            product.Name,
            product.UnitAbbreviation,
            product.UnitPrecision,
            totalQuantityOnHand,
            totalInventoryValue,
            weightedAverageUnitCost,
            currencyCode,
            locations);
    }

    public async Task<PagedResult<InventoryValuationEntryDto>> GetValuationEntriesAsync(
        Guid productId,
        Guid? warehouseId,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var entriesQuery = _dbContext.ValuationEntries
            .AsNoTracking()
            .Where(e => e.ProductId == productId);

        if (warehouseId.HasValue)
        {
            entriesQuery = entriesQuery.Where(e => e.WarehouseId == warehouseId.Value);
        }

        var joinedQuery =
            from e in entriesQuery
            join w in _dbContext.Warehouses.AsNoTracking() on e.WarehouseId equals w.Id
            join l in _dbContext.StorageLocations.AsNoTracking() on e.StorageLocationId equals l.Id into locs
            from l in locs.DefaultIfEmpty()
            select new InventoryValuationEntryDto(
                e.Id,
                e.ValuationAccountId,
                e.ProductId,
                e.WarehouseId,
                w.Code,
                e.StorageLocationId,
                l != null ? l.Code : null,
                e.SourceStockMovementId,
                e.SourceOperationType,
                e.QuantityChange,
                e.UnitCost,
                e.TotalValueChange,
                e.CurrencyCode,
                e.ResultingQuantity,
                e.ResultingInventoryValue,
                e.ResultingMovingAverageUnitCost,
                e.EffectiveDate,
                e.CreatedAtUtc,
                e.ReversedValuationEntryId);

        if (_dbContext.Provider == DatabaseProvider.PostgreSQL)
        {
            var total = await entriesQuery.CountAsync(ct);
            var items = await joinedQuery
                .OrderByDescending(e => e.CreatedAtUtc)
                .ThenByDescending(e => e.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(ct);

            return new PagedResult<InventoryValuationEntryDto>(items, page, pageSize, total);
        }

        var allEntries = await joinedQuery.ToListAsync(ct);
        var ordered = allEntries
            .OrderByDescending(e => e.CreatedAtUtc)
            .ThenByDescending(e => e.Id)
            .ToList();

        var pagedItems = ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new PagedResult<InventoryValuationEntryDto>(pagedItems, page, pageSize, ordered.Count);
    }
}
