using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Modules.Catalog.Application;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Inventory.Domain;
using OpenFlowErp.Modules.Inventory.Persistence;

namespace OpenFlowErp.Tests.Integration;

public sealed class InventoryEndpointTests : IClassFixture<ApiWebApplicationFactory>, IAsyncLifetime
{
    private readonly ApiWebApplicationFactory _factory;
    private HttpClient _client = default!;

    public InventoryEndpointTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync() =>
        _client = await _factory.CreateAuthenticatedClientAsync();

    public Task DisposeAsync()
    {
        _client?.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task DuplicateSku_ReturnsConflict()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 0);
        var sku = $"SKU-{Guid.NewGuid():N}"[..16];

        var first = await _client.PostAsJsonAsync("/api/catalog/products",
            new CreateProductRequest(sku, "Bolt", null, categoryId, unitId));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var duplicate = await _client.PostAsJsonAsync("/api/catalog/products",
            new CreateProductRequest(sku.ToLowerInvariant(), "Bolt Copy", null, categoryId, unitId));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task ReceiveStock_WithNonexistentCatalogProductId_ReturnsNotFound()
    {
        var warehouseId = await CreateWarehouseAsync();

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/inventory/receipts")
        {
            Content = JsonContent.Create(new StockChangeRequest(
                Guid.NewGuid(), warehouseId, null, 5m, "REC-MISSING", "Missing product", null, 10m))
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));

        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PrecisionValidation_RejectsExcessDecimalsAtApiBoundary()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 0);
        var productId = await CreateProductAsync(categoryId, unitId);
        var warehouseId = await CreateWarehouseAsync();

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/inventory/receipts")
        {
            Content = JsonContent.Create(new StockChangeRequest(
                productId, warehouseId, null, 1.5m, "REC-PREC", "Precision test", null, 10m))
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));

        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task OpeningStock_Receipt_Issue_Adjustment_And_Reconciliation_WorkEndToEnd()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 2);
        var productId = await CreateProductAsync(categoryId, unitId);
        var warehouseId = await CreateWarehouseAsync();

        // 1. Opening stock: +100.00
        var openResp = await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/opening-stock",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, warehouseId, null, 100.00m, "OPEN-1", "Migration", null, 10m));
        Assert.Equal(HttpStatusCode.Created, openResp.StatusCode);
        Assert.Equal(100.00m, openResp.Body!.BalanceOnHand);

        // 2. Receipt: +25.50 -> 125.50
        var recResp = await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/receipts",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, warehouseId, null, 25.50m, "PO-10", "Restock", null, 12m));
        Assert.Equal(125.50m, recResp.Body!.BalanceOnHand);

        // 3. Issue: -10.25 -> 115.25
        var issResp = await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/issues",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, warehouseId, null, 10.25m, "SO-20", "Shipped", null));
        Assert.Equal(115.25m, issResp.Body!.BalanceOnHand);

        // 4. Adjustment: -5.25 -> 110.00
        var adjResp = await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/adjustments",
            Guid.NewGuid().ToString("N"),
            new StockAdjustmentRequest(productId, warehouseId, null, -5.25m, "Cycle count", "ADJ-1", null));
        Assert.Equal(110.00m, adjResp.Body!.BalanceOnHand);

        // 5. Insufficient stock issue: -200 -> 422 Unprocessable Entity
        var failIssue = await PostIdempotentAsync<object>(
            "/api/inventory/issues",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, warehouseId, null, 200m, "SO-FAIL", "Too much", null));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, failIssue.StatusCode);

        // 6. Verify product stock summary & reconciliation
        var summary = await _client.GetFromJsonAsync<ProductStockSummaryDto>($"/api/inventory/stock/{productId}");
        Assert.NotNull(summary);
        Assert.Equal(110.00m, summary!.TotalQuantityOnHand);

        var reconciliation = await _client.GetFromJsonAsync<List<StockReconciliationItemDto>>(
            $"/api/inventory/stock/reconciliation?productId={productId}");
        Assert.NotNull(reconciliation);
        Assert.Single(reconciliation!);
        Assert.True(reconciliation[0].IsConsistent);
        Assert.Equal(110.00m, reconciliation[0].PersistedBalance);
        Assert.Equal(110.00m, reconciliation[0].LedgerBalance);
    }

    [Fact]
    public async Task IdempotencyKey_ReplaysIdenticalRequest_AndRejectsDifferentPayload()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 0);
        var productId = await CreateProductAsync(categoryId, unitId);
        var warehouseId = await CreateWarehouseAsync();

        var key = $"idem-{Guid.NewGuid():N}";
        var payload = new StockChangeRequest(productId, warehouseId, null, 10m, "REC-1", "Initial", null, 15m);

        var first = await PostIdempotentAsync<StockOperationResult>("/api/inventory/receipts", key, payload);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(10m, first.Body!.BalanceOnHand);

        // Replay with same key and same payload -> 200 OK, same MovementId, balance still 10
        var replay = await PostIdempotentAsync<StockOperationResult>("/api/inventory/receipts", key, payload);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(first.Body.MovementId, replay.Body!.MovementId);

        var summary = await _client.GetFromJsonAsync<ProductStockSummaryDto>($"/api/inventory/stock/{productId}");
        Assert.Equal(10m, summary!.TotalQuantityOnHand);

        // Reuse same key with different payload -> 409 Conflict
        var differentPayload = payload with { Quantity = 99m };
        var conflict = await PostIdempotentAsync<object>("/api/inventory/receipts", key, differentPayload);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
    }

    [Fact]
    public async Task Transfer_IsAtomic_AndSupportsReversalWithoutMutatingHistory()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 0);
        var productId = await CreateProductAsync(categoryId, unitId);
        var whA = await CreateWarehouseAsync();
        var whB = await CreateWarehouseAsync();

        await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/opening-stock",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, whA, null, 50m, "OPEN", "Migration", null, 20m));

        // Attempt transfer > available -> 422 and zero movements for whB
        var failedTransfer = await PostIdempotentAsync<object>(
            "/api/inventory/transfers",
            Guid.NewGuid().ToString("N"),
            new TransferStockRequest(productId, whA, null, whB, null, 80m, "TR-FAIL", "Too large", null));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, failedTransfer.StatusCode);

        // Valid transfer of 20 from A -> B
        var transfer = await PostIdempotentAsync<TransferOperationResult>(
            "/api/inventory/transfers",
            Guid.NewGuid().ToString("N"),
            new TransferStockRequest(productId, whA, null, whB, null, 20m, "TR-1", "Rebalance", null));
        Assert.Equal(HttpStatusCode.Created, transfer.StatusCode);
        Assert.Equal(30m, transfer.Body!.SourceBalanceOnHand);
        Assert.Equal(20m, transfer.Body.DestinationBalanceOnHand);

        // Reverse the transfer
        var reversal = await PostIdempotentAsync<TransferOperationResult>(
            $"/api/inventory/transfers/{transfer.Body.TransferGroupId}/reverse",
            Guid.NewGuid().ToString("N"),
            new ReverseTransferRequest("Mistaken transfer", "REV-1", null));
        Assert.Equal(HttpStatusCode.Created, reversal.StatusCode);
        Assert.Equal(0m, reversal.Body!.SourceBalanceOnHand);
        Assert.Equal(50m, reversal.Body.DestinationBalanceOnHand);

        // Second reversal attempt -> 409 Conflict
        var duplicateReversal = await PostIdempotentAsync<object>(
            $"/api/inventory/transfers/{transfer.Body.TransferGroupId}/reverse",
            Guid.NewGuid().ToString("N"),
            new ReverseTransferRequest("Duplicate", "REV-2", null));
        Assert.Equal(HttpStatusCode.Conflict, duplicateReversal.StatusCode);

        // Verify all 5 historical movements exist (1 opening + 2 transfer + 2 reversal) and reconciliation passes
        var movements = await _client.GetFromJsonAsync<OpenFlowErp.Modules.Inventory.Application.PagedResult<StockMovementDto>>(
            $"/api/inventory/movements?productId={productId}&page=1&pageSize=50");
        Assert.Equal(5, movements!.TotalCount);

        var reconciliation = await _client.GetFromJsonAsync<List<StockReconciliationItemDto>>(
            $"/api/inventory/stock/reconciliation?productId={productId}");
        Assert.All(reconciliation!, item => Assert.True(item.IsConsistent));
    }

    [Fact]
    public async Task ConcurrentStockOperations_MaintainConsistentBalances()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 0);
        var productId = await CreateProductAsync(categoryId, unitId);
        var warehouseId = await CreateWarehouseAsync();

        await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/opening-stock",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, warehouseId, null, 100m, "OPEN-CONC", "Start", null, 10m));

        // Fire 10 concurrent receipts of +5 each -> expected final balance = 150
        var tasks = Enumerable.Range(0, 10).Select(i =>
            PostIdempotentAsync<StockOperationResult>(
                "/api/inventory/receipts",
                $"conc-{Guid.NewGuid():N}",
                new StockChangeRequest(productId, warehouseId, null, 5m, $"REC-{i}", "Concurrent", null, 10m)));

        var results = await Task.WhenAll(tasks);
        Assert.All(results, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));

        var summary = await _client.GetFromJsonAsync<ProductStockSummaryDto>($"/api/inventory/stock/{productId}");
        Assert.Equal(150m, summary!.TotalQuantityOnHand);

        var reconciliation = await _client.GetFromJsonAsync<List<StockReconciliationItemDto>>(
            $"/api/inventory/stock/reconciliation?productId={productId}");
        Assert.Single(reconciliation!);
        Assert.True(reconciliation![0].IsConsistent);
        Assert.Equal(150m, reconciliation[0].LedgerBalance);
    }

    [Fact]
    public async Task MovementsEndpoint_DoesNotExposeMutationMethods_AndDbConstraintsEnforceInvariants()
    {
        var deleteResp = await _client.DeleteAsync($"/api/inventory/movements/{Guid.NewGuid()}");
        Assert.True(deleteResp.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotFound);

        // Verify DB-level CHECK constraint rejects non-positive StockMovement quantity
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();

        await Assert.ThrowsAnyAsync<Exception>(() =>
            db.Database.ExecuteSqlAsync(
                $"INSERT INTO inventory_stock_movements (\"Id\", \"ProductId\", \"WarehouseId\", \"MovementType\", \"Quantity\", \"OccurredAtUtc\", \"CreatedAtUtc\") VALUES ({Guid.NewGuid()}, {Guid.NewGuid()}, {Guid.NewGuid()}, 2, 0, 0, 0)"));
    }

    private async Task<(Guid CategoryId, Guid UnitId)> CreateCategoryAndUnitAsync(int precision)
    {
        var catResp = await _client.PostAsJsonAsync("/api/catalog/categories",
            new CreateCategoryRequest($"Cat-{Guid.NewGuid():N}"[..16], null, null));
        catResp.EnsureSuccessStatusCode();
        var cat = await catResp.Content.ReadFromJsonAsync<CategoryDto>();

        var unitResp = await _client.PostAsJsonAsync("/api/catalog/units",
            new CreateUnitOfMeasureRequest($"Unit-{Guid.NewGuid():N}"[..12], $"U{Guid.NewGuid():N}"[..8], precision));
        unitResp.EnsureSuccessStatusCode();
        var unit = await unitResp.Content.ReadFromJsonAsync<UnitOfMeasureDto>();

        return (cat!.Id, unit!.Id);
    }

    private async Task<Guid> CreateProductAsync(Guid categoryId, Guid unitId)
    {
        var sku = $"SKU-{Guid.NewGuid():N}"[..16];
        var resp = await _client.PostAsJsonAsync("/api/catalog/products",
            new CreateProductRequest(sku, $"Product {sku}", null, categoryId, unitId));
        resp.EnsureSuccessStatusCode();
        var dto = await resp.Content.ReadFromJsonAsync<ProductDto>();
        return dto!.Id;
    }

    private async Task<Guid> CreateWarehouseAsync()
    {
        var code = $"WH-{Guid.NewGuid():N}"[..12];
        var resp = await _client.PostAsJsonAsync("/api/inventory/warehouses",
            new CreateWarehouseRequest(code, $"Warehouse {code}", null, null));
        resp.EnsureSuccessStatusCode();
        var dto = await resp.Content.ReadFromJsonAsync<WarehouseDto>();
        return dto!.Id;
    }

    private async Task<(HttpStatusCode StatusCode, T? Body)> PostIdempotentAsync<T>(
        string url,
        string idempotencyKey,
        object payload)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey);

        using var response = await _client.SendAsync(request);
        T? body = default;
        if (response.IsSuccessStatusCode && response.Content.Headers.ContentLength != 0)
        {
            body = await response.Content.ReadFromJsonAsync<T>();
        }

        return (response.StatusCode, body);
    }
}
