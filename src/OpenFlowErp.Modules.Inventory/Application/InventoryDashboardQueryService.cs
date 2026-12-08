using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Inventory.Persistence;

namespace OpenFlowErp.Modules.Inventory.Application;

internal sealed class InventoryDashboardQueryService
{
    private const int RecentMovementLimit = 10;

    private readonly InventoryDbContext _dbContext;
    private readonly ICatalogQueryService _catalogQueryService;

    public InventoryDashboardQueryService(
        InventoryDbContext dbContext,
        ICatalogQueryService catalogQueryService)
    {
        _dbContext = dbContext;
        _catalogQueryService = catalogQueryService;
    }

    public async Task<InventoryDashboardDto> GetDashboardAsync(CancellationToken ct)
    {
        var (totalQuantityOnHand, stockedProductCount, zeroStockAccountCount) =
            await GetStockBalanceSummaryAsync(ct);

        var (totalInventoryValue, currencyCode) =
            await GetValuationSummaryAsync(ct);

        var warehouseStates = await _dbContext.Warehouses
            .AsNoTracking()
            .Select(w => w.IsActive)
            .ToListAsync(ct);

        var totalWarehouseCount = warehouseStates.Count;
        var activeWarehouseCount = warehouseStates.Count(isActive => isActive);

        var recentMovements = await GetRecentMovementsAsync(ct);

        return new InventoryDashboardDto(
            totalQuantityOnHand,
            totalInventoryValue,
            currencyCode,
            activeWarehouseCount,
            totalWarehouseCount,
            stockedProductCount,
            zeroStockAccountCount,
            recentMovements);
    }

    public async Task<PagedResult<ValuedStockItemDto>> GetValuedStockAsync(
        string? search,
        Guid? warehouseId,
        Guid? locationId,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var balances = _dbContext.StockBalances.AsNoTracking();
        var valuations = _dbContext.ValuationAccounts.AsNoTracking();

        if (warehouseId.HasValue)
        {
            balances = balances.Where(b => b.WarehouseId == warehouseId.Value);
            valuations = valuations.Where(a => a.WarehouseId == warehouseId.Value);
        }

        if (locationId.HasValue)
        {
            balances = balances.Where(b => b.StorageLocationId == locationId.Value);
            valuations = valuations.Where(a => a.StorageLocationId == locationId.Value);
        }

        var rawRows = await (from b in balances
                             join w in _dbContext.Warehouses.AsNoTracking() on b.WarehouseId equals w.Id
                             join l in _dbContext.StorageLocations.AsNoTracking() on b.StorageLocationId equals l.Id into locs
                             from l in locs.DefaultIfEmpty()
                             select new
                             {
                                 b.Id,
                                 b.ProductId,
                                 b.WarehouseId,
                                 WarehouseCode = w.Code,
                                 b.StorageLocationId,
                                 StorageLocationCode = l != null ? l.Code : null,
                                 b.QuantityOnHand,
                                 b.UpdatedAtUtc
                             })
            .ToListAsync(ct);

        if (rawRows.Count == 0)
        {
            return new PagedResult<ValuedStockItemDto>(
                Array.Empty<ValuedStockItemDto>(),
                page,
                pageSize,
                0);
        }

        var productIds = rawRows.Select(r => r.ProductId).Distinct().ToList();
        var products = await _catalogQueryService.GetProductsByIdsAsync(productIds, ct);

        var valuationRows = await valuations
            .Select(a => new
            {
                a.ProductId,
                a.WarehouseId,
                a.StorageLocationId,
                a.MovingAverageUnitCost,
                a.TotalValue,
                a.CurrencyCode
            })
            .ToListAsync(ct);

        var valuationMap = valuationRows.ToDictionary(
            a => (a.ProductId, a.WarehouseId, a.StorageLocationId));

        IEnumerable<ValuedStockItemDto> items = rawRows.Select(row =>
        {
            products.TryGetValue(row.ProductId, out var product);
            valuationMap.TryGetValue((row.ProductId, row.WarehouseId, row.StorageLocationId), out var valuation);

            return new ValuedStockItemDto(
                row.Id,
                row.ProductId,
                product?.Sku ?? string.Empty,
                product?.Name ?? string.Empty,
                row.WarehouseId,
                row.WarehouseCode,
                row.StorageLocationId,
                row.StorageLocationCode,
                row.QuantityOnHand,
                valuation?.MovingAverageUnitCost ?? 0m,
                valuation?.TotalValue ?? 0m,
                valuation?.CurrencyCode,
                row.UpdatedAtUtc);
        });

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            items = items.Where(x =>
                x.ProductSku.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.ProductName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.WarehouseCode.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        var ordered = items
            .OrderBy(x => x.WarehouseCode, StringComparer.Ordinal)
            .ThenBy(x => x.StorageLocationCode, StringComparer.Ordinal)
            .ThenBy(x => x.ProductSku, StringComparer.Ordinal)
            .ToList();

        var totalCount = ordered.Count;
        var pagedItems = ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new PagedResult<ValuedStockItemDto>(pagedItems, page, pageSize, totalCount);
    }

    private async Task<(decimal TotalQuantityOnHand, int StockedProductCount, int ZeroStockAccountCount)>
        GetStockBalanceSummaryAsync(CancellationToken ct)
    {
        var balancesQuery = _dbContext.StockBalances.AsNoTracking();

        if (_dbContext.Provider == DatabaseProvider.PostgreSQL)
        {
            var totalQuantity = await balancesQuery.SumAsync(b => (decimal?)b.QuantityOnHand, ct) ?? 0m;
            var stockedProductCount = await balancesQuery
                .Where(b => b.QuantityOnHand > 0m)
                .Select(b => b.ProductId)
                .Distinct()
                .CountAsync(ct);
            var zeroStockAccountCount = await balancesQuery
                .CountAsync(b => b.QuantityOnHand == 0m, ct);

            return (totalQuantity, stockedProductCount, zeroStockAccountCount);
        }

        // SQLite stores decimal as TEXT; load scalar rows and aggregate in memory.
        var rows = await balancesQuery
            .Select(b => new { b.ProductId, b.QuantityOnHand })
            .ToListAsync(ct);

        var sum = rows.Sum(r => r.QuantityOnHand);
        var stocked = rows
            .Where(r => r.QuantityOnHand > 0m)
            .Select(r => r.ProductId)
            .Distinct()
            .Count();
        var zeroCount = rows.Count(r => r.QuantityOnHand == 0m);

        return (sum, stocked, zeroCount);
    }

    private async Task<(decimal TotalInventoryValue, string? CurrencyCode)>
        GetValuationSummaryAsync(CancellationToken ct)
    {
        var accountsQuery = _dbContext.ValuationAccounts.AsNoTracking();

        if (_dbContext.Provider == DatabaseProvider.PostgreSQL)
        {
            var totalValue = await accountsQuery.SumAsync(a => (decimal?)a.TotalValue, ct) ?? 0m;
            var currency = await accountsQuery
                .Where(a => a.CurrencyCode != "")
                .Select(a => a.CurrencyCode)
                .FirstOrDefaultAsync(ct);

            return (totalValue, currency);
        }

        // SQLite stores decimal as TEXT; load scalar rows and sum in memory.
        var rows = await accountsQuery
            .Select(a => new { a.TotalValue, a.CurrencyCode })
            .ToListAsync(ct);

        var sum = rows.Sum(r => r.TotalValue);
        var currencyCode = rows
            .Select(r => r.CurrencyCode)
            .FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));

        return (sum, currencyCode);
    }

    private async Task<IReadOnlyList<RecentStockMovementDto>> GetRecentMovementsAsync(CancellationToken ct)
    {
        var movements = await _dbContext.StockMovements
            .AsNoTracking()
            .OrderByDescending(m => m.OccurredAtUtc)
            .ThenByDescending(m => m.CreatedAtUtc)
            .Take(RecentMovementLimit)
            .Select(m => new
            {
                m.Id,
                m.ProductId,
                m.WarehouseId,
                m.StorageLocationId,
                m.MovementType,
                m.Quantity,
                m.ReferenceNumber,
                m.OccurredAtUtc
            })
            .ToListAsync(ct);

        if (movements.Count == 0)
        {
            return Array.Empty<RecentStockMovementDto>();
        }

        var productIds = movements.Select(m => m.ProductId).Distinct().ToList();
        var products = await _catalogQueryService.GetProductsByIdsAsync(productIds, ct);

        var warehouseIds = movements.Select(m => m.WarehouseId).Distinct().ToList();
        var warehouseCodes = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => warehouseIds.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, w => w.Code, ct);

        var locationIds = movements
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

        var movementIds = movements.Select(m => m.Id).ToList();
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

        return movements.Select(m =>
        {
            products.TryGetValue(m.ProductId, out var product);
            warehouseCodes.TryGetValue(m.WarehouseId, out var warehouseCode);

            string? locationCode = null;
            if (m.StorageLocationId.HasValue)
            {
                locationCodes.TryGetValue(m.StorageLocationId.Value, out locationCode);
            }

            valuationByMovement.TryGetValue(m.Id, out var valuation);

            return new RecentStockMovementDto(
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
                m.OccurredAtUtc);
        }).ToList();
    }
}
