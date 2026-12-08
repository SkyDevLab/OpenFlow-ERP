using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Inventory.Domain;
using OpenFlowErp.Modules.Inventory.Persistence;
using OpenFlowErp.Modules.Organization.Contracts;

namespace OpenFlowErp.Modules.Inventory.Application;

internal sealed class InventoryStockService
{
    private const int MaxConcurrencyRetries = 8;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly HashSet<string> RetryablePostgresUniqueConstraints = new(StringComparer.OrdinalIgnoreCase)
    {
        "IX_stock_balances_ProductId_WarehouseId",
        "IX_stock_balances_ProductId_WarehouseId_StorageLocationId",
        "IX_stock_operation_idempotencies_IdempotencyKey",
        "IX_inventory_valuation_accounts_ProductId_WarehouseId",
        "IX_inventory_valuation_accounts_ProductId_WarehouseId_StorageLocationId",
        "IX_inventory_valuation_entries_SourceStockMovementId"
    };

    private readonly InventoryDbContext _dbContext;
    private readonly ICatalogQueryService _catalogQueryService;
    private readonly IOrganizationQueryService _organizationQueryService;
    private readonly TimeProvider _timeProvider;
    private readonly IModuleTransactionCoordinator? _transactionCoordinator;

    public InventoryStockService(
        InventoryDbContext dbContext,
        ICatalogQueryService catalogQueryService,
        IOrganizationQueryService organizationQueryService,
        TimeProvider timeProvider,
        IModuleTransactionCoordinator? transactionCoordinator = null)
    {
        _dbContext = dbContext;
        _catalogQueryService = catalogQueryService;
        _organizationQueryService = organizationQueryService;
        _timeProvider = timeProvider;
        _transactionCoordinator = transactionCoordinator;
    }

    public async Task<PagedResult<StockBalanceDto>> GetStockAsync(
        Guid? productId,
        Guid? warehouseId,
        Guid? locationId,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var balances = FilterBalances(_dbContext.StockBalances.AsNoTracking(), productId, warehouseId, locationId);

        var query = from b in balances
                    join w in _dbContext.Warehouses.AsNoTracking() on b.WarehouseId equals w.Id
                    join l in _dbContext.StorageLocations.AsNoTracking() on b.StorageLocationId equals l.Id into locs
                    from l in locs.DefaultIfEmpty()
                    orderby w.Code, l != null ? l.Code : null, b.ProductId
                    select new
                    {
                        b.Id,
                        b.ProductId,
                        b.WarehouseId,
                        WarehouseCode = w.Code,
                        b.StorageLocationId,
                        StorageLocationCode = l != null ? l.Code : null,
                        b.QuantityOnHand,
                        b.Version,
                        b.UpdatedAtUtc
                    };

        var total = await balances.CountAsync(ct);
        var rawItems = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var products = await _catalogQueryService.GetProductsByIdsAsync(
            rawItems.Select(x => x.ProductId).Distinct().ToList(),
            ct);

        var items = rawItems
            .Select(x =>
            {
                products.TryGetValue(x.ProductId, out var p);
                return new StockBalanceDto(
                    x.Id,
                    x.ProductId,
                    p?.Sku ?? string.Empty,
                    p?.Name ?? string.Empty,
                    x.WarehouseId,
                    x.WarehouseCode,
                    x.StorageLocationId,
                    x.StorageLocationCode,
                    x.QuantityOnHand,
                    x.Version,
                    x.UpdatedAtUtc);
            })
            .ToList();

        return new PagedResult<StockBalanceDto>(items, page, pageSize, total);
    }

    public async Task<ProductStockSummaryDto?> GetProductStockAsync(Guid productId, CancellationToken ct)
    {
        var product = await _catalogQueryService.GetProductByIdAsync(productId, ct);
        if (product is null)
        {
            return null;
        }

        var balancesQuery = _dbContext.StockBalances.AsNoTracking().Where(b => b.ProductId == productId);

        // PostgreSQL translates SumAsync(decimal) directly in SQL.
        // SQLite stores decimal as TEXT, so compute the sum in SQLite via REAL or load only scalar quantities if needed.
        decimal totalQuantity;
        if (_dbContext.Provider == DatabaseProvider.PostgreSQL)
        {
            totalQuantity = await balancesQuery.SumAsync(b => (decimal?)b.QuantityOnHand, ct) ?? 0m;
        }
        else
        {
            var quantities = await balancesQuery.Select(b => b.QuantityOnHand).ToListAsync(ct);
            totalQuantity = quantities.Sum();
        }

        var locations = await (from b in balancesQuery
                               join w in _dbContext.Warehouses.AsNoTracking() on b.WarehouseId equals w.Id
                               join l in _dbContext.StorageLocations.AsNoTracking() on b.StorageLocationId equals l.Id into locs
                               from l in locs.DefaultIfEmpty()
                               orderby w.Code, l != null ? l.Code : null
                               select new StockBalanceDto(
                                   b.Id,
                                   b.ProductId,
                                   product.Sku,
                                   product.Name,
                                   b.WarehouseId,
                                   w.Code,
                                   b.StorageLocationId,
                                   l != null ? l.Code : null,
                                   b.QuantityOnHand,
                                   b.Version,
                                   b.UpdatedAtUtc))
            .ToListAsync(ct);

        return new ProductStockSummaryDto(product.Id, product.Sku, product.Name, totalQuantity, locations);
    }

    public async Task<PagedResult<StockMovementDto>> GetMovementsAsync(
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

        if (fromUtc.HasValue)
        {
            query = query.Where(m => m.OccurredAtUtc >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            query = query.Where(m => m.OccurredAtUtc <= toUtc.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(m => m.OccurredAtUtc)
            .ThenByDescending(m => m.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(m => new StockMovementDto(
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

        return new PagedResult<StockMovementDto>(items, page, pageSize, total);
    }

    public Task<(StockOperationResult Result, bool IsReplay)> RecordOpeningStockAsync(
        string idempotencyKey,
        StockChangeRequest request,
        CancellationToken ct) =>
        RecordSingleMovementAsync(idempotencyKey, "OpeningBalance", StockMovementType.OpeningBalance, request, ct);

    public Task<(StockOperationResult Result, bool IsReplay)> RecordReceiptAsync(
        string idempotencyKey,
        StockChangeRequest request,
        CancellationToken ct) =>
        RecordSingleMovementAsync(idempotencyKey, "Receipt", StockMovementType.Receipt, request, ct);

    public Task<(StockOperationResult Result, bool IsReplay)> RecordIssueAsync(
        string idempotencyKey,
        StockChangeRequest request,
        CancellationToken ct) =>
        RecordSingleMovementAsync(idempotencyKey, "Issue", StockMovementType.Issue, request, ct);

    public Task<(StockOperationResult Result, bool IsReplay)> RecordAdjustmentAsync(
        string idempotencyKey,
        StockAdjustmentRequest request,
        CancellationToken ct)
    {
        if (request.QuantityDelta == 0m)
        {
            throw new InventoryDomainException("Adjustment quantity delta must be non-zero.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new InventoryDomainException("Reason is required for stock adjustments.");
        }

        var movementType = request.QuantityDelta > 0m
            ? StockMovementType.AdjustmentIn
            : StockMovementType.AdjustmentOut;

        var changeRequest = new StockChangeRequest(
            request.ProductId,
            request.WarehouseId,
            request.StorageLocationId,
            Math.Abs(request.QuantityDelta),
            request.ReferenceNumber,
            request.Reason,
            request.OccurredAtUtc,
            request.UnitCost);

        return RecordSingleMovementAsync(idempotencyKey, "Adjustment", movementType, changeRequest, ct);
    }

    public async Task<(TransferOperationResult Result, bool IsReplay)> TransferAsync(
        string idempotencyKey,
        TransferStockRequest request,
        CancellationToken ct)
    {
        var normalizedKey = NormalizeIdempotencyKey(idempotencyKey);
        var requestHash = ComputeRequestHash("Transfer", request);

        if (request.SourceWarehouseId == request.DestinationWarehouseId
            && request.SourceStorageLocationId == request.DestinationStorageLocationId)
        {
            throw new InventoryDomainException("Source and destination warehouse/location must be different.");
        }

        return await ExecuteWithConcurrencyRetryAsync(async () =>
        {
            var replay = await TryGetIdempotentReplayAsync<TransferOperationResult>(
                normalizedKey, "Transfer", requestHash, ct);
            if (replay is not null)
            {
                return (replay, true);
            }

            var precision = await ValidateProductAndGetPrecisionAsync(request.ProductId, ct);
            var quantity = QuantityPrecisionValidator.ValidatePositive(request.Quantity, precision);

            await ValidateWarehouseAndLocationAsync(request.SourceWarehouseId, request.SourceStorageLocationId, ct);
            await ValidateWarehouseAndLocationAsync(request.DestinationWarehouseId, request.DestinationStorageLocationId, ct);

            var currencyCode = await GetCompanyBaseCurrencyAsync(ct);
            var occurredAt = request.OccurredAtUtc ?? _timeProvider.GetUtcNow();
            var effectiveDate = DateOnly.FromDateTime(occurredAt.UtcDateTime);
            var transferGroupId = Guid.NewGuid();

            var (sourceBalance, destBalance) = await GetOrCreateOrderedBalancesAsync(
                request.ProductId,
                (request.SourceWarehouseId, request.SourceStorageLocationId),
                (request.DestinationWarehouseId, request.DestinationStorageLocationId),
                ct);

            var (sourceValuation, destValuation) = await GetOrCreateOrderedValuationAccountsAsync(
                request.ProductId,
                (request.SourceWarehouseId, request.SourceStorageLocationId),
                (request.DestinationWarehouseId, request.DestinationStorageLocationId),
                currencyCode,
                ct);

            sourceBalance.ApplyDelta(-quantity);
            destBalance.ApplyDelta(quantity);

            var outbound = new StockMovement(
                request.ProductId,
                request.SourceWarehouseId,
                request.SourceStorageLocationId,
                StockMovementType.TransferOut,
                quantity,
                request.ReferenceNumber,
                request.Reason,
                occurredAt,
                transferGroupId);

            var inbound = new StockMovement(
                request.ProductId,
                request.DestinationWarehouseId,
                request.DestinationStorageLocationId,
                StockMovementType.TransferIn,
                quantity,
                request.ReferenceNumber,
                request.Reason,
                occurredAt,
                transferGroupId);

            var outboundValuation = sourceValuation.RecordOutbound(
                outbound.Id,
                StockMovementType.TransferOut,
                quantity,
                currencyCode,
                effectiveDate,
                precision);

            var transferredValue = -outboundValuation.TotalValueChange;
            var inboundValuation = destValuation.RecordTransferInbound(
                inbound.Id,
                StockMovementType.TransferIn,
                quantity,
                transferredValue,
                currencyCode,
                effectiveDate,
                precision);

            _dbContext.StockMovements.AddRange(outbound, inbound);
            _dbContext.ValuationEntries.AddRange(outboundValuation, inboundValuation);

            var result = new TransferOperationResult(
                transferGroupId,
                outbound.Id,
                inbound.Id,
                request.ProductId,
                quantity,
                sourceBalance.QuantityOnHand,
                destBalance.QuantityOnHand,
                occurredAt,
                transferredValue,
                currencyCode);

            _dbContext.IdempotencyRecords.Add(new StockOperationIdempotency(
                normalizedKey,
                "Transfer",
                requestHash,
                201,
                JsonSerializer.Serialize(result, JsonOptions)));

            await _dbContext.SaveChangesAsync(ct);
            return (result, false);
        }, ct);
    }

    public async Task<(TransferOperationResult Result, bool IsReplay)> ReverseTransferAsync(
        Guid transferGroupId,
        string idempotencyKey,
        ReverseTransferRequest request,
        CancellationToken ct)
    {
        var normalizedKey = NormalizeIdempotencyKey(idempotencyKey);
        var requestHash = ComputeRequestHash("TransferReversal", new { transferGroupId, request });

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new InventoryDomainException("Reason is required to reverse a transfer.");
        }

        return await ExecuteWithConcurrencyRetryAsync(async () =>
        {
            var replay = await TryGetIdempotentReplayAsync<TransferOperationResult>(
                normalizedKey, "TransferReversal", requestHash, ct);
            if (replay is not null)
            {
                return (replay, true);
            }

            var originalMovements = await _dbContext.StockMovements.AsNoTracking()
                .Where(m => m.TransferGroupId == transferGroupId)
                .ToListAsync(ct);

            var originalOut = originalMovements.FirstOrDefault(m => m.MovementType == StockMovementType.TransferOut);
            var originalIn = originalMovements.FirstOrDefault(m => m.MovementType == StockMovementType.TransferIn);

            if (originalOut is null || originalIn is null)
            {
                throw new InventoryDomainException(
                    $"Transfer '{transferGroupId}' was not found.",
                    InventoryErrorKind.NotFound);
            }

            if (originalOut.ReversedMovementId.HasValue || originalIn.ReversedMovementId.HasValue)
            {
                throw new InventoryDomainException(
                    $"Transfer '{transferGroupId}' is itself a reversal and cannot be reversed.",
                    InventoryErrorKind.Conflict);
            }

            var alreadyReversed = await _dbContext.StockMovements.AsNoTracking()
                .AnyAsync(m => m.ReversedMovementId == originalOut.Id, ct);
            if (alreadyReversed)
            {
                throw new InventoryDomainException(
                    $"Transfer '{transferGroupId}' has already been reversed.",
                    InventoryErrorKind.Conflict);
            }

            var precision = await ValidateProductAndGetPrecisionAsync(originalOut.ProductId, ct);
            var quantity = QuantityPrecisionValidator.ValidatePositive(originalOut.Quantity, precision);

            await ValidateWarehouseAndLocationAsync(originalIn.WarehouseId, originalIn.StorageLocationId, ct);
            await ValidateWarehouseAndLocationAsync(originalOut.WarehouseId, originalOut.StorageLocationId, ct);

            var currencyCode = await GetCompanyBaseCurrencyAsync(ct);
            var originalValuationEntries = await _dbContext.ValuationEntries.AsNoTracking()
                .Where(e => e.SourceStockMovementId == originalOut.Id || e.SourceStockMovementId == originalIn.Id)
                .ToListAsync(ct);

            var originalOutValuation = originalValuationEntries.FirstOrDefault(e => e.SourceStockMovementId == originalOut.Id);
            var originalInValuation = originalValuationEntries.FirstOrDefault(e => e.SourceStockMovementId == originalIn.Id);

            if ((originalOutValuation is null) != (originalInValuation is null))
            {
                throw new InventoryDomainException(
                    $"Transfer '{transferGroupId}' has inconsistent valuation entries and cannot be reversed.",
                    InventoryErrorKind.Conflict);
            }

            if (originalOutValuation is not null)
            {
                var valuationAlreadyReversed = await _dbContext.ValuationEntries.AsNoTracking()
                    .AnyAsync(e => e.ReversedValuationEntryId == originalOutValuation.Id, ct);
                if (valuationAlreadyReversed)
                {
                    throw new InventoryDomainException(
                        $"Transfer '{transferGroupId}' valuation has already been reversed.",
                        InventoryErrorKind.Conflict);
                }
            }

            var occurredAt = request.OccurredAtUtc ?? _timeProvider.GetUtcNow();
            var effectiveDate = DateOnly.FromDateTime(occurredAt.UtcDateTime);
            var reversalGroupId = Guid.NewGuid();

            var (reverseSourceBalance, reverseDestBalance) = await GetOrCreateOrderedBalancesAsync(
                originalOut.ProductId,
                (originalIn.WarehouseId, originalIn.StorageLocationId),
                (originalOut.WarehouseId, originalOut.StorageLocationId),
                ct);

            reverseSourceBalance.ApplyDelta(-quantity);
            reverseDestBalance.ApplyDelta(quantity);

            var reversalOut = new StockMovement(
                originalOut.ProductId,
                originalIn.WarehouseId,
                originalIn.StorageLocationId,
                StockMovementType.TransferOut,
                quantity,
                request.ReferenceNumber ?? originalOut.ReferenceNumber,
                request.Reason,
                occurredAt,
                reversalGroupId,
                originalOut.Id);

            var reversalIn = new StockMovement(
                originalOut.ProductId,
                originalOut.WarehouseId,
                originalOut.StorageLocationId,
                StockMovementType.TransferIn,
                quantity,
                request.ReferenceNumber ?? originalIn.ReferenceNumber,
                request.Reason,
                occurredAt,
                reversalGroupId,
                originalIn.Id);

            _dbContext.StockMovements.AddRange(reversalOut, reversalIn);

            decimal? transferredValue = null;
            string? reversalCurrencyCode = null;
            if (originalInValuation is not null && originalOutValuation is not null)
            {
                var (reverseSourceValuation, reverseDestValuation) = await GetOrCreateOrderedValuationAccountsAsync(
                    originalOut.ProductId,
                    (originalIn.WarehouseId, originalIn.StorageLocationId),
                    (originalOut.WarehouseId, originalOut.StorageLocationId),
                    currencyCode,
                    ct);

                var reversalOutValuation = reverseSourceValuation.RecordReversal(
                    originalInValuation,
                    reversalOut.Id,
                    StockMovementType.TransferOut,
                    effectiveDate);
                var reversalInValuation = reverseDestValuation.RecordReversal(
                    originalOutValuation,
                    reversalIn.Id,
                    StockMovementType.TransferIn,
                    effectiveDate);

                _dbContext.ValuationEntries.AddRange(reversalOutValuation, reversalInValuation);
                transferredValue = -reversalOutValuation.TotalValueChange;
                reversalCurrencyCode = reversalOutValuation.CurrencyCode;
            }

            var result = new TransferOperationResult(
                reversalGroupId,
                reversalOut.Id,
                reversalIn.Id,
                originalOut.ProductId,
                quantity,
                reverseSourceBalance.QuantityOnHand,
                reverseDestBalance.QuantityOnHand,
                occurredAt,
                transferredValue,
                reversalCurrencyCode);

            _dbContext.IdempotencyRecords.Add(new StockOperationIdempotency(
                normalizedKey,
                "TransferReversal",
                requestHash,
                201,
                JsonSerializer.Serialize(result, JsonOptions)));

            await _dbContext.SaveChangesAsync(ct);
            return (result, false);
        }, ct);
    }

    public async Task<IReadOnlyList<StockReconciliationItemDto>> ReconcileBalancesAsync(
        Guid? productId,
        CancellationToken ct)
    {
        var balancesQuery = _dbContext.StockBalances.AsNoTracking();
        var movementsQuery = _dbContext.StockMovements.AsNoTracking();

        if (productId.HasValue)
        {
            balancesQuery = balancesQuery.Where(b => b.ProductId == productId.Value);
            movementsQuery = movementsQuery.Where(m => m.ProductId == productId.Value);
        }

        var balances = await balancesQuery.ToListAsync(ct);
        var movements = await movementsQuery.ToListAsync(ct);

        var ledgerByKey = movements
            .GroupBy(m => (m.ProductId, m.WarehouseId, m.StorageLocationId))
            .ToDictionary(
                g => g.Key,
                g => g.Sum(m => m.MovementType.ToSignedQuantity(m.Quantity)));

        var allKeys = balances
            .Select(b => (b.ProductId, b.WarehouseId, b.StorageLocationId))
            .Union(ledgerByKey.Keys)
            .Distinct()
            .ToList();

        var balanceByKey = balances.ToDictionary(
            b => (b.ProductId, b.WarehouseId, b.StorageLocationId),
            b => b.QuantityOnHand);

        return allKeys
            .Select(key =>
            {
                var persisted = balanceByKey.GetValueOrDefault(key, 0m);
                var ledger = ledgerByKey.GetValueOrDefault(key, 0m);
                return new StockReconciliationItemDto(
                    key.ProductId,
                    key.WarehouseId,
                    key.StorageLocationId,
                    persisted,
                    ledger,
                    persisted == ledger);
            })
            .ToList();
    }

    private static IQueryable<StockBalance> FilterBalances(
        IQueryable<StockBalance> query,
        Guid? productId,
        Guid? warehouseId,
        Guid? locationId)
    {
        if (productId.HasValue)
        {
            query = query.Where(b => b.ProductId == productId.Value);
        }

        if (warehouseId.HasValue)
        {
            query = query.Where(b => b.WarehouseId == warehouseId.Value);
        }

        if (locationId.HasValue)
        {
            query = query.Where(b => b.StorageLocationId == locationId.Value);
        }

        return query;
    }

    private async Task<(StockOperationResult Result, bool IsReplay)> RecordSingleMovementAsync(
        string idempotencyKey,
        string operationType,
        StockMovementType movementType,
        StockChangeRequest request,
        CancellationToken ct)
    {
        var normalizedKey = NormalizeIdempotencyKey(idempotencyKey);
        var requestHash = ComputeRequestHash(operationType, request);

        ValidateUnitCostForMovement(movementType, request.UnitCost);

        return await ExecuteWithConcurrencyRetryAsync(async () =>
        {
            var replay = await TryGetIdempotentReplayAsync<StockOperationResult>(
                normalizedKey, operationType, requestHash, ct);
            if (replay is not null)
            {
                return (replay, true);
            }

            var precision = await ValidateProductAndGetPrecisionAsync(request.ProductId, ct);
            var quantity = QuantityPrecisionValidator.ValidatePositive(request.Quantity, precision);
            await ValidateWarehouseAndLocationAsync(request.WarehouseId, request.StorageLocationId, ct);
            var currencyCode = await GetCompanyBaseCurrencyAsync(ct);

            var balance = await GetOrCreateBalanceAsync(
                request.ProductId, request.WarehouseId, request.StorageLocationId, ct);

            var valuationAccount = await GetOrCreateValuationAccountAsync(
                request.ProductId, request.WarehouseId, request.StorageLocationId, currencyCode, ct);

            var signedDelta = movementType.ToSignedQuantity(quantity);
            balance.ApplyDelta(signedDelta);

            var occurredAt = request.OccurredAtUtc ?? _timeProvider.GetUtcNow();
            var effectiveDate = DateOnly.FromDateTime(occurredAt.UtcDateTime);
            var movement = new StockMovement(
                request.ProductId,
                request.WarehouseId,
                request.StorageLocationId,
                movementType,
                quantity,
                request.ReferenceNumber,
                request.Reason,
                occurredAt);

            var valuationEntry = IsInboundMovement(movementType)
                ? valuationAccount.RecordInbound(
                    movement.Id,
                    movementType,
                    quantity,
                    request.UnitCost!.Value,
                    currencyCode,
                    effectiveDate,
                    precision)
                : valuationAccount.RecordOutbound(
                    movement.Id,
                    movementType,
                    quantity,
                    currencyCode,
                    effectiveDate,
                    precision);

            _dbContext.StockMovements.Add(movement);
            _dbContext.ValuationEntries.Add(valuationEntry);

            var result = new StockOperationResult(
                movement.Id,
                request.ProductId,
                request.WarehouseId,
                request.StorageLocationId,
                movementType,
                quantity,
                balance.QuantityOnHand,
                occurredAt,
                valuationEntry.UnitCost,
                valuationEntry.TotalValueChange,
                valuationEntry.CurrencyCode);

            _dbContext.IdempotencyRecords.Add(new StockOperationIdempotency(
                normalizedKey,
                operationType,
                requestHash,
                201,
                JsonSerializer.Serialize(result, JsonOptions)));

            await _dbContext.SaveChangesAsync(ct);
            return (result, false);
        }, ct);
    }

    private async Task<T?> TryGetIdempotentReplayAsync<T>(
        string idempotencyKey,
        string operationType,
        string requestHash,
        CancellationToken ct)
        where T : class
    {
        var existing = await _dbContext.IdempotencyRecords.AsNoTracking()
            .FirstOrDefaultAsync(i => i.IdempotencyKey == idempotencyKey, ct);

        if (existing is null)
        {
            return null;
        }

        if (!string.Equals(existing.OperationType, operationType, StringComparison.Ordinal)
            || !string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
        {
            throw new InventoryDomainException(
                $"Idempotency-Key '{idempotencyKey}' was already used with a different request payload.",
                InventoryErrorKind.Conflict);
        }

        return JsonSerializer.Deserialize<T>(existing.ResponsePayloadJson, JsonOptions);
    }

    private async Task<T> ExecuteWithConcurrencyRetryAsync<T>(
        Func<Task<T>> action,
        CancellationToken ct)
    {
        if (_transactionCoordinator?.HasActiveTransaction == true)
        {
            return await action();
        }

        for (var attempt = 1; attempt <= MaxConcurrencyRetries; attempt++)
        {
            _dbContext.ChangeTracker.Clear();

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(ct);
            try
            {
                var result = await action();
                await transaction.CommitAsync(ct);
                return result;
            }
            catch (Exception ex) when (attempt < MaxConcurrencyRetries && IsRetryableStockConcurrency(ex))
            {
                // Always roll back the failed/aborted transaction before clearing tracker and retrying in a fresh transaction.
                await transaction.RollbackAsync(CancellationToken.None);
                var delayMs = (15 * attempt) + Random.Shared.Next(5, 25);
                await Task.Delay(TimeSpan.FromMilliseconds(delayMs), ct);
            }
        }

        throw new InventoryDomainException(
            "The stock operation conflicted with concurrent updates. Please retry.",
            InventoryErrorKind.Conflict);
    }

    internal static bool IsRetryableStockConcurrency(Exception ex)
    {
        if (ex is DbUpdateConcurrencyException)
        {
            return true;
        }

        if (ex is DbUpdateException dbEx)
        {
            if (dbEx.InnerException is PostgresException pgEx)
            {
                return pgEx.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected
                    || (pgEx.SqlState == PostgresErrorCodes.UniqueViolation
                        && pgEx.ConstraintName is not null
                        && RetryablePostgresUniqueConstraints.Contains(pgEx.ConstraintName));
            }

            if (dbEx.InnerException is SqliteException sqliteInner)
            {
                return IsRetryableSqliteException(sqliteInner);
            }
        }

        if (ex is PostgresException directPg)
        {
            return directPg.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected;
        }

        if (ex is SqliteException directSqlite)
        {
            return IsRetryableSqliteException(directSqlite);
        }

        return false;
    }

    private static bool IsRetryableSqliteException(SqliteException sqliteEx)
    {
        // SQLITE_BUSY (5) or SQLITE_LOCKED (6)
        if (sqliteEx.SqliteErrorCode is 5 or 6)
        {
            return true;
        }

        // SQLITE_CONSTRAINT (19) with extended SQLITE_CONSTRAINT_UNIQUE (2067) or SQLITE_CONSTRAINT_PRIMARYKEY (1555)
        // Only retry if the unique conflict is on stock_balances, stock_operation_idempotencies,
        // valuation_accounts, or valuation_entries.
        if (sqliteEx.SqliteErrorCode == 19 && sqliteEx.SqliteExtendedErrorCode is 2067 or 1555)
        {
            return sqliteEx.Message.Contains("inventory_stock_balances.", StringComparison.Ordinal)
                || sqliteEx.Message.Contains("inventory_stock_operation_idempotencies.", StringComparison.Ordinal)
                || sqliteEx.Message.Contains("inventory_valuation_accounts.", StringComparison.Ordinal)
                || sqliteEx.Message.Contains("inventory_valuation_entries.", StringComparison.Ordinal);
        }

        return false;
    }

    private async Task<int> ValidateProductAndGetPrecisionAsync(Guid productId, CancellationToken ct)
    {
        var product = await _catalogQueryService.GetProductByIdAsync(productId, ct)
            ?? throw new InventoryDomainException($"Product '{productId}' was not found.", InventoryErrorKind.NotFound);

        if (_dbContext.Provider == DatabaseProvider.PostgreSQL)
        {
            var lockedUnitId = product.UnitOfMeasureId;
            await _dbContext.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock({0})",
                [UnitPrecisionLockKey.FromUnitId(lockedUnitId)],
                ct);

            product = await _catalogQueryService.GetProductByIdAsync(productId, ct)
                ?? throw new InventoryDomainException($"Product '{productId}' was not found.", InventoryErrorKind.NotFound);

            if (product.UnitOfMeasureId != lockedUnitId)
            {
                await _dbContext.Database.ExecuteSqlRawAsync(
                    "SELECT pg_advisory_xact_lock({0})",
                    [UnitPrecisionLockKey.FromUnitId(product.UnitOfMeasureId)],
                    ct);

                product = await _catalogQueryService.GetProductByIdAsync(productId, ct)
                    ?? throw new InventoryDomainException($"Product '{productId}' was not found.", InventoryErrorKind.NotFound);
            }
        }

        if (!product.IsActive)
        {
            throw new InventoryDomainException($"Product '{product.Sku}' is inactive.");
        }

        if (!product.UnitIsActive)
        {
            throw new InventoryDomainException($"Unit of measure '{product.UnitAbbreviation}' is inactive.");
        }

        return product.UnitPrecision;
    }

    private async Task ValidateWarehouseAndLocationAsync(
        Guid warehouseId,
        Guid? locationId,
        CancellationToken ct)
    {
        var warehouse = await _dbContext.Warehouses.AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == warehouseId, ct)
            ?? throw new InventoryDomainException($"Warehouse '{warehouseId}' was not found.", InventoryErrorKind.NotFound);

        if (!warehouse.IsActive)
        {
            throw new InventoryDomainException($"Warehouse '{warehouse.Code}' is inactive.");
        }

        if (!locationId.HasValue)
        {
            return;
        }

        var location = await _dbContext.StorageLocations.AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == locationId.Value, ct)
            ?? throw new InventoryDomainException(
                $"Storage location '{locationId.Value}' was not found.",
                InventoryErrorKind.NotFound);

        if (location.WarehouseId != warehouseId)
        {
            throw new InventoryDomainException(
                $"Storage location '{location.Code}' does not belong to warehouse '{warehouse.Code}'.");
        }

        if (!location.IsActive)
        {
            throw new InventoryDomainException($"Storage location '{location.Code}' is inactive.");
        }
    }

    private async Task<(StockBalance First, StockBalance Second)> GetOrCreateOrderedBalancesAsync(
        Guid productId,
        (Guid WarehouseId, Guid? LocationId) source,
        (Guid WarehouseId, Guid? LocationId) destination,
        CancellationToken ct)
    {
        var sourceFirst = CompareLocations(source, destination) <= 0;

        if (sourceFirst)
        {
            var s = await GetOrCreateBalanceAsync(productId, source.WarehouseId, source.LocationId, ct);
            var d = await GetOrCreateBalanceAsync(productId, destination.WarehouseId, destination.LocationId, ct);
            return (s, d);
        }

        var dFirst = await GetOrCreateBalanceAsync(productId, destination.WarehouseId, destination.LocationId, ct);
        var sSecond = await GetOrCreateBalanceAsync(productId, source.WarehouseId, source.LocationId, ct);
        return (sSecond, dFirst);
    }

    private static int CompareLocations((Guid WarehouseId, Guid? LocationId) a, (Guid WarehouseId, Guid? LocationId) b)
    {
        var warehouseComparison = a.WarehouseId.CompareTo(b.WarehouseId);
        if (warehouseComparison != 0)
        {
            return warehouseComparison;
        }

        return (a.LocationId ?? Guid.Empty).CompareTo(b.LocationId ?? Guid.Empty);
    }

    private async Task<StockBalance> GetOrCreateBalanceAsync(
        Guid productId,
        Guid warehouseId,
        Guid? storageLocationId,
        CancellationToken ct)
    {
        var balance = await _dbContext.StockBalances.FirstOrDefaultAsync(
            b => b.ProductId == productId
                && b.WarehouseId == warehouseId
                && b.StorageLocationId == storageLocationId,
            ct);

        if (balance is not null)
        {
            return balance;
        }

        balance = new StockBalance(productId, warehouseId, storageLocationId);
        _dbContext.StockBalances.Add(balance);
        return balance;
    }

    private static bool IsInboundMovement(StockMovementType movementType) =>
        movementType is StockMovementType.OpeningBalance or StockMovementType.Receipt or StockMovementType.AdjustmentIn;

    private static void ValidateUnitCostForMovement(StockMovementType movementType, decimal? unitCost)
    {
        if (IsInboundMovement(movementType))
        {
            if (!unitCost.HasValue)
            {
                throw new InventoryDomainException(
                    "Unit cost is required for opening stock, receipts, and positive adjustments.");
            }

            if (unitCost.Value < 0m)
            {
                throw new InventoryDomainException("Unit cost cannot be negative.");
            }

            return;
        }

        if (unitCost.HasValue)
        {
            throw new InventoryDomainException(
                "Unit cost cannot be specified for stock issues or negative adjustments; outbound cost is derived from Moving Average Cost.");
        }
    }

    private async Task<string> GetCompanyBaseCurrencyAsync(CancellationToken ct)
    {
        var settings = await _organizationQueryService.GetCompanySettingsAsync(ct);
        if (settings is null || string.IsNullOrWhiteSpace(settings.BaseCurrencyCode))
        {
            throw new InventoryDomainException(
                "Company base currency is not configured. Configure organization company settings before recording stock valuation operations.",
                InventoryErrorKind.Conflict);
        }

        return settings.BaseCurrencyCode.Trim().ToUpperInvariant();
    }

    private async Task<(InventoryValuationAccount First, InventoryValuationAccount Second)> GetOrCreateOrderedValuationAccountsAsync(
        Guid productId,
        (Guid WarehouseId, Guid? LocationId) source,
        (Guid WarehouseId, Guid? LocationId) destination,
        string currencyCode,
        CancellationToken ct)
    {
        var sourceFirst = CompareLocations(source, destination) <= 0;

        if (sourceFirst)
        {
            var s = await GetOrCreateValuationAccountAsync(productId, source.WarehouseId, source.LocationId, currencyCode, ct);
            var d = await GetOrCreateValuationAccountAsync(productId, destination.WarehouseId, destination.LocationId, currencyCode, ct);
            return (s, d);
        }

        var dFirst = await GetOrCreateValuationAccountAsync(productId, destination.WarehouseId, destination.LocationId, currencyCode, ct);
        var sSecond = await GetOrCreateValuationAccountAsync(productId, source.WarehouseId, source.LocationId, currencyCode, ct);
        return (sSecond, dFirst);
    }

    private async Task<InventoryValuationAccount> GetOrCreateValuationAccountAsync(
        Guid productId,
        Guid warehouseId,
        Guid? storageLocationId,
        string currencyCode,
        CancellationToken ct)
    {
        var account = await _dbContext.ValuationAccounts.FirstOrDefaultAsync(
            a => a.ProductId == productId
                && a.WarehouseId == warehouseId
                && a.StorageLocationId == storageLocationId,
            ct);

        if (account is not null)
        {
            if (!string.Equals(account.CurrencyCode, currencyCode, StringComparison.Ordinal))
            {
                throw new InventoryDomainException(
                    $"Currency mismatch: valuation account uses '{account.CurrencyCode}' but company base currency is '{currencyCode}'.",
                    InventoryErrorKind.Conflict);
            }

            return account;
        }

        account = new InventoryValuationAccount(productId, warehouseId, storageLocationId, currencyCode);
        _dbContext.ValuationAccounts.Add(account);
        return account;
    }

    private static string NormalizeIdempotencyKey(string idempotencyKey)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new InventoryDomainException("Idempotency-Key header is required for stock-changing operations.");
        }

        var trimmed = idempotencyKey.Trim();
        if (trimmed.Length > 128)
        {
            throw new InventoryDomainException("Idempotency-Key must not exceed 128 characters.");
        }

        return trimmed;
    }

    private static string ComputeRequestHash(string operationType, object payload)
    {
        var json = JsonSerializer.Serialize(new { operationType, payload }, JsonOptions);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(bytes);
    }
}
