using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Inventory.Domain;
using OpenFlowErp.Modules.Inventory.Persistence;

namespace OpenFlowErp.Modules.Inventory.Application;

internal sealed class InventoryMovementQueryService
{
    private readonly InventoryDbContext _dbContext;
    private readonly ICatalogQueryService _catalogQueryService;

    public InventoryMovementQueryService(
        InventoryDbContext dbContext,
        ICatalogQueryService catalogQueryService)
    {
        _dbContext = dbContext;
        _catalogQueryService = catalogQueryService;
    }

    public async Task<PagedResult<DetailedStockMovementDto>> GetDetailedMovementsAsync(
        Guid? productId,
        Guid? warehouseId,
        Guid? locationId,
        StockMovementType? movementType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _dbContext.StockMovements.AsNoTracking();

        if (productId.HasValue)
        {
            query = query.Where(m => m.ProductId == productId.Value);
        }

        if (warehouseId.HasValue)
        {
            query = query.Where(m => m.WarehouseId == warehouseId.Value);
        }

        if (locationId.HasValue)
        {
            query = query.Where(m => m.StorageLocationId == locationId.Value);
        }

        if (movementType.HasValue)
        {
            query = query.Where(m => m.MovementType == movementType.Value);
        }

        int totalCount;
        List<MovementRow> pagedMovements;

        if (_dbContext.Provider == DatabaseProvider.PostgreSQL)
        {
            if (fromUtc.HasValue)
            {
                query = query.Where(m => m.OccurredAtUtc >= fromUtc.Value);
            }

            if (toUtc.HasValue)
            {
                query = query.Where(m => m.OccurredAtUtc <= toUtc.Value);
            }

            totalCount = await query.CountAsync(ct);
            pagedMovements = await query
                .OrderByDescending(m => m.OccurredAtUtc)
                .ThenByDescending(m => m.CreatedAtUtc)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(m => new MovementRow(
                    m.Id,
                    m.ProductId,
                    m.WarehouseId,
                    m.StorageLocationId,
                    m.MovementType,
                    m.Quantity,
                    m.ReferenceNumber,
                    m.Reason,
                    m.TransferGroupId,
                    m.ReversedMovementId,
                    m.OccurredAtUtc,
                    m.CreatedAtUtc))
                .ToListAsync(ct);
        }
        else
        {
            // SQLite stores DateTimeOffset as TEXT; filter and order in memory for accurate comparison.
            var allMatching = await query
                .Select(m => new MovementRow(
                    m.Id,
                    m.ProductId,
                    m.WarehouseId,
                    m.StorageLocationId,
                    m.MovementType,
                    m.Quantity,
                    m.ReferenceNumber,
                    m.Reason,
                    m.TransferGroupId,
                    m.ReversedMovementId,
                    m.OccurredAtUtc,
                    m.CreatedAtUtc))
                .ToListAsync(ct);

            IEnumerable<MovementRow> filtered = allMatching;

            if (fromUtc.HasValue)
            {
                filtered = filtered.Where(m => m.OccurredAtUtc >= fromUtc.Value);
            }

            if (toUtc.HasValue)
            {
                filtered = filtered.Where(m => m.OccurredAtUtc <= toUtc.Value);
            }

            var ordered = filtered
                .OrderByDescending(m => m.OccurredAtUtc)
                .ThenByDescending(m => m.CreatedAtUtc)
                .ToList();

            totalCount = ordered.Count;
            pagedMovements = ordered
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();
        }

        if (pagedMovements.Count == 0)
        {
            return new PagedResult<DetailedStockMovementDto>(
                Array.Empty<DetailedStockMovementDto>(),
                page,
                pageSize,
                totalCount);
        }

        var productIds = pagedMovements.Select(m => m.ProductId).Distinct().ToList();
        var products = await _catalogQueryService.GetProductsByIdsAsync(productIds, ct);

        var warehouseIds = pagedMovements.Select(m => m.WarehouseId).Distinct().ToList();
        var warehouseCodes = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => warehouseIds.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, w => w.Code, ct);

        var locationIds = pagedMovements
            .Where(m => m.StorageLocationId.HasValue)
            .Select(m => m.StorageLocationId!.Value)
            .Distinct()
            .ToList();

        var locationCodes = locationIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _dbContext.StorageLocations
                .AsNoTracking()
                .Where(l => locationIds.Contains(l.Id))
                .ToDictionaryAsync(l => l.Id, l => l.Code, ct);

        var movementIds = pagedMovements.Select(m => m.Id).ToList();
        var valuationByMovement = await _dbContext.ValuationEntries
            .AsNoTracking()
            .Where(e => movementIds.Contains(e.SourceStockMovementId))
            .Select(e => new
            {
                e.SourceStockMovementId,
                e.UnitCost,
                e.TotalValueChange,
                e.CurrencyCode
            })
            .ToDictionaryAsync(e => e.SourceStockMovementId, ct);

        var items = pagedMovements.Select(m =>
        {
            products.TryGetValue(m.ProductId, out var product);
            warehouseCodes.TryGetValue(m.WarehouseId, out var warehouseCode);

            string? locationCode = null;
            if (m.StorageLocationId.HasValue)
            {
                locationCodes.TryGetValue(m.StorageLocationId.Value, out locationCode);
            }

            valuationByMovement.TryGetValue(m.Id, out var valuation);

            return new DetailedStockMovementDto(
                m.Id,
                m.ProductId,
                product?.Sku ?? string.Empty,
                product?.Name ?? string.Empty,
                m.WarehouseId,
                warehouseCode ?? string.Empty,
                m.StorageLocationId,
                locationCode,
                m.MovementType,
                m.Quantity,
                valuation?.UnitCost,
                valuation?.TotalValueChange,
                valuation?.CurrencyCode,
                m.ReferenceNumber,
                m.Reason,
                m.TransferGroupId,
                m.ReversedMovementId,
                m.OccurredAtUtc,
                m.CreatedAtUtc);
        }).ToList();

        return new PagedResult<DetailedStockMovementDto>(items, page, pageSize, totalCount);
    }

    public async Task<IReadOnlyList<DetailedStockReconciliationItemDto>> GetDetailedReconciliationAsync(
        Guid? productId,
        CancellationToken ct)
    {
        var balancesQuery = _dbContext.StockBalances.AsNoTracking();
        var movementsQuery = _dbContext.StockMovements.AsNoTracking();
        var valuationsQuery = _dbContext.ValuationAccounts.AsNoTracking();

        if (productId.HasValue)
        {
            balancesQuery = balancesQuery.Where(b => b.ProductId == productId.Value);
            movementsQuery = movementsQuery.Where(m => m.ProductId == productId.Value);
            valuationsQuery = valuationsQuery.Where(a => a.ProductId == productId.Value);
        }

        var balances = await balancesQuery
            .Select(b => new
            {
                b.ProductId,
                b.WarehouseId,
                b.StorageLocationId,
                b.QuantityOnHand
            })
            .ToListAsync(ct);

        Dictionary<(Guid ProductId, Guid WarehouseId, Guid? StorageLocationId), decimal> ledgerByKey;

        if (_dbContext.Provider == DatabaseProvider.PostgreSQL)
        {
            var grouped = await movementsQuery
                .GroupBy(m => new { m.ProductId, m.WarehouseId, m.StorageLocationId })
                .Select(g => new
                {
                    g.Key.ProductId,
                    g.Key.WarehouseId,
                    g.Key.StorageLocationId,
                    NetQuantity = g.Sum(m =>
                        m.MovementType == StockMovementType.OpeningBalance ||
                        m.MovementType == StockMovementType.Receipt ||
                        m.MovementType == StockMovementType.AdjustmentIn ||
                        m.MovementType == StockMovementType.TransferIn
                            ? m.Quantity
                            : -m.Quantity)
                })
                .ToListAsync(ct);

            ledgerByKey = grouped.ToDictionary(
                g => (g.ProductId, g.WarehouseId, g.StorageLocationId),
                g => g.NetQuantity);
        }
        else
        {
            // SQLite stores decimal as TEXT; load scalar rows and aggregate in memory.
            var movementRows = await movementsQuery
                .Select(m => new
                {
                    m.ProductId,
                    m.WarehouseId,
                    m.StorageLocationId,
                    m.MovementType,
                    m.Quantity
                })
                .ToListAsync(ct);

            ledgerByKey = movementRows
                .GroupBy(m => (m.ProductId, m.WarehouseId, m.StorageLocationId))
                .ToDictionary(
                    g => g.Key,
                    g => g.Sum(m => m.MovementType.ToSignedQuantity(m.Quantity)));
        }

        var valuationRows = await valuationsQuery
            .Select(a => new
            {
                a.ProductId,
                a.WarehouseId,
                a.StorageLocationId,
                a.QuantityOnHand,
                a.TotalValue,
                a.CurrencyCode
            })
            .ToListAsync(ct);

        var balanceByKey = balances.ToDictionary(
            b => (b.ProductId, b.WarehouseId, b.StorageLocationId),
            b => b.QuantityOnHand);

        var valuationByKey = valuationRows.ToDictionary(
            a => (a.ProductId, a.WarehouseId, a.StorageLocationId));

        var allKeys = balanceByKey.Keys
            .Union(ledgerByKey.Keys)
            .Union(valuationByKey.Keys)
            .Distinct()
            .ToList();

        if (allKeys.Count == 0)
        {
            return Array.Empty<DetailedStockReconciliationItemDto>();
        }

        var productIds = allKeys.Select(k => k.ProductId).Distinct().ToList();
        var products = await _catalogQueryService.GetProductsByIdsAsync(productIds, ct);

        var warehouseIds = allKeys.Select(k => k.WarehouseId).Distinct().ToList();
        var warehouseCodes = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => warehouseIds.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, w => w.Code, ct);

        var locationIds = allKeys
            .Where(k => k.StorageLocationId.HasValue)
            .Select(k => k.StorageLocationId!.Value)
            .Distinct()
            .ToList();

        var locationCodes = locationIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _dbContext.StorageLocations
                .AsNoTracking()
                .Where(l => locationIds.Contains(l.Id))
                .ToDictionaryAsync(l => l.Id, l => l.Code, ct);

        return allKeys
            .Select(key =>
            {
                products.TryGetValue(key.ProductId, out var product);
                warehouseCodes.TryGetValue(key.WarehouseId, out var warehouseCode);

                string? locationCode = null;
                if (key.StorageLocationId.HasValue)
                {
                    locationCodes.TryGetValue(key.StorageLocationId.Value, out locationCode);
                }

                var persistedBalance = balanceByKey.GetValueOrDefault(key, 0m);
                var ledgerBalance = ledgerByKey.GetValueOrDefault(key, 0m);
                valuationByKey.TryGetValue(key, out var valuation);

                var valuationQuantity = valuation?.QuantityOnHand ?? 0m;
                var valuationTotalValue = valuation?.TotalValue ?? 0m;
                var isConsistent = persistedBalance == ledgerBalance && persistedBalance == valuationQuantity;

                return new DetailedStockReconciliationItemDto(
                    key.ProductId,
                    product?.Sku ?? string.Empty,
                    product?.Name ?? string.Empty,
                    key.WarehouseId,
                    warehouseCode ?? string.Empty,
                    key.StorageLocationId,
                    locationCode,
                    persistedBalance,
                    ledgerBalance,
                    isConsistent,
                    valuationQuantity,
                    valuationTotalValue,
                    valuation?.CurrencyCode);
            })
            .OrderBy(x => x.WarehouseCode, StringComparer.Ordinal)
            .ThenBy(x => x.StorageLocationCode, StringComparer.Ordinal)
            .ThenBy(x => x.ProductSku, StringComparer.Ordinal)
            .ToList();
    }

    private sealed record MovementRow(
        Guid Id,
        Guid ProductId,
        Guid WarehouseId,
        Guid? StorageLocationId,
        StockMovementType MovementType,
        decimal Quantity,
        string? ReferenceNumber,
        string? Reason,
        Guid? TransferGroupId,
        Guid? ReversedMovementId,
        DateTimeOffset OccurredAtUtc,
        DateTimeOffset CreatedAtUtc);
}
