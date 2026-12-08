using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Modules.Catalog.Application;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Inventory.Domain;
using OpenFlowErp.Modules.Inventory.Persistence;

namespace OpenFlowErp.Tests.Integration;

public sealed class InventoryIntegrityTests : IClassFixture<ApiWebApplicationFactory>, IAsyncLifetime
{
    private readonly ApiWebApplicationFactory _factory;
    private HttpClient _client = default!;

    public InventoryIntegrityTests(ApiWebApplicationFactory factory)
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
    public async Task ConcurrentFirstTimeReceipts_CreateSingleBalanceAndPreserveTotal()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 2);
        var productId = await CreateProductAsync(categoryId, unitId);
        var warehouseId = await CreateWarehouseAsync();

        // No StockBalance exists yet; fire 6 concurrent receipts for the exact same new key.
        var tasks = Enumerable.Range(0, 6).Select(i =>
            PostIdempotentAsync<StockOperationResult>(
                "/api/inventory/receipts",
                Guid.NewGuid().ToString("N"),
                new StockChangeRequest(productId, warehouseId, null, 10.25m, $"INIT-{i}", "Race", null, 10m)));

        var results = await Task.WhenAll(tasks);
        Assert.All(results, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));

        var summary = await _client.GetFromJsonAsync<ProductStockSummaryDto>($"/api/inventory/stock/{productId}");
        Assert.Equal(61.50m, summary!.TotalQuantityOnHand);

        var reconciliation = await _client.GetFromJsonAsync<List<StockReconciliationItemDto>>(
            $"/api/inventory/stock/reconciliation?productId={productId}");
        Assert.Single(reconciliation!);
        Assert.True(reconciliation![0].IsConsistent);
    }

    [Fact]
    public async Task SimultaneousIdenticalIdempotencyKey_ExecutesOnlyOnce()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 0);
        var productId = await CreateProductAsync(categoryId, unitId);
        var warehouseId = await CreateWarehouseAsync();

        var sharedKey = $"same-{Guid.NewGuid():N}";
        var payload = new StockChangeRequest(productId, warehouseId, null, 25m, "REC-SAME", "Retry storm", null, 10m);

        var tasks = Enumerable.Range(0, 5).Select(_ =>
            PostIdempotentAsync<StockOperationResult>("/api/inventory/receipts", sharedKey, payload));

        var results = await Task.WhenAll(tasks);
        Assert.All(results, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK));

        var movementIds = results.Select(r => r.Body!.MovementId).Distinct().ToList();
        Assert.Single(movementIds);

        var summary = await _client.GetFromJsonAsync<ProductStockSummaryDto>($"/api/inventory/stock/{productId}");
        Assert.Equal(25m, summary!.TotalQuantityOnHand);
    }

    [Fact]
    public async Task CompetingIssues_NeverProduceNegativeStock()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 0);
        var productId = await CreateProductAsync(categoryId, unitId);
        var warehouseId = await CreateWarehouseAsync();

        await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/opening-stock",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, warehouseId, null, 10m, "OPEN-10", "Initial", null, 10m));

        // Two simultaneous issues of 7 against a balance of 10: exactly 1 succeeds (balance 3), 1 fails (422).
        var t1 = PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/issues",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, warehouseId, null, 7m, "ISS-1", "Compete 1", null));
        var t2 = PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/issues",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, warehouseId, null, 7m, "ISS-2", "Compete 2", null));

        var results = await Task.WhenAll(t1, t2);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.UnprocessableEntity);

        var summary = await _client.GetFromJsonAsync<ProductStockSummaryDto>($"/api/inventory/stock/{productId}");
        Assert.Equal(3m, summary!.TotalQuantityOnHand);
    }

    [Fact]
    public async Task SimultaneousDuplicateSku_ReturnsCreatedAndConflict()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 0);
        var sku = $"RACE-{Guid.NewGuid():N}"[..16];

        var t1 = _client.PostAsJsonAsync("/api/catalog/products",
            new CreateProductRequest(sku, "Item 1", null, categoryId, unitId));
        var t2 = _client.PostAsJsonAsync("/api/catalog/products",
            new CreateProductRequest(sku, "Item 2", null, categoryId, unitId));

        var responses = await Task.WhenAll(t1, t2);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task WrongWarehouseLocation_AndDeactivatedEntities_AreRejected()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 0);
        var productId = await CreateProductAsync(categoryId, unitId);
        var wh1 = await CreateWarehouseAsync();
        var wh2 = await CreateWarehouseAsync();

        var locResp = await _client.PostAsJsonAsync($"/api/inventory/warehouses/{wh2}/locations",
            new CreateStorageLocationRequest("BIN-1", "Bin 1", null));
        locResp.EnsureSuccessStatusCode();
        var loc = await locResp.Content.ReadFromJsonAsync<StorageLocationDto>();

        // Wrong warehouse for location
        var wrongLoc = await PostIdempotentAsync<object>(
            "/api/inventory/receipts",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, wh1, loc!.Id, 5m, "REC-WRONG", "Wrong WH", null, 10m));
        Assert.Equal(HttpStatusCode.BadRequest, wrongLoc.StatusCode);

        // Deactivate location -> rejected
        var delLoc = await _client.DeleteAsync($"/api/inventory/locations/{loc.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delLoc.StatusCode);

        var inactiveLoc = await PostIdempotentAsync<object>(
            "/api/inventory/receipts",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, wh2, loc.Id, 5m, "REC-INACT-LOC", "Inactive loc", null, 10m));
        Assert.Equal(HttpStatusCode.BadRequest, inactiveLoc.StatusCode);

        // Deactivate product -> rejected
        var delProd = await _client.DeleteAsync($"/api/catalog/products/{productId}");
        Assert.Equal(HttpStatusCode.NoContent, delProd.StatusCode);

        var inactiveProd = await PostIdempotentAsync<object>(
            "/api/inventory/receipts",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, wh1, null, 5m, "REC-INACT-PROD", "Inactive prod", null, 10m));
        Assert.Equal(HttpStatusCode.BadRequest, inactiveProd.StatusCode);
    }

    [Fact]
    public async Task ChainedTransferReversal_IsRejectedWithConflict()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 0);
        var productId = await CreateProductAsync(categoryId, unitId);
        var wh1 = await CreateWarehouseAsync();
        var wh2 = await CreateWarehouseAsync();

        await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/opening-stock",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, wh1, null, 20m, "OPEN", "Start", null, 10m));

        var transfer = await PostIdempotentAsync<TransferOperationResult>(
            "/api/inventory/transfers",
            Guid.NewGuid().ToString("N"),
            new TransferStockRequest(productId, wh1, null, wh2, null, 10m, "TR-1", "Move", null));
        Assert.Equal(HttpStatusCode.Created, transfer.StatusCode);

        var reversal = await PostIdempotentAsync<TransferOperationResult>(
            $"/api/inventory/transfers/{transfer.Body!.TransferGroupId}/reverse",
            Guid.NewGuid().ToString("N"),
            new ReverseTransferRequest("Reverse original", "REV-1", null));
        Assert.Equal(HttpStatusCode.Created, reversal.StatusCode);

        // Attempting to reverse the reversal itself -> 409 Conflict
        var chained = await PostIdempotentAsync<object>(
            $"/api/inventory/transfers/{reversal.Body!.TransferGroupId}/reverse",
            Guid.NewGuid().ToString("N"),
            new ReverseTransferRequest("Reverse reversal", "REV-2", null));
        Assert.Equal(HttpStatusCode.Conflict, chained.StatusCode);
    }

    [Fact]
    public async Task LoweringUnitPrecision_WhenFractionalStockExists_ReturnsConflict()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 3);
        var productId = await CreateProductAsync(categoryId, unitId);
        var warehouseId = await CreateWarehouseAsync();

        await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/opening-stock",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, warehouseId, null, 5.125m, "OPEN-FRAC", "Fractional", null, 10m));

        var updateResp = await _client.PutAsJsonAsync($"/api/catalog/units/{unitId}",
            new UpdateUnitOfMeasureRequest("Updated", $"U{Guid.NewGuid():N}"[..8], 1));

        Assert.Equal(HttpStatusCode.Conflict, updateResp.StatusCode);
    }

    [Fact]
    public async Task ProductStockSummary_AggregatesMoreThan1000LocationsAccurately()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 0);
        var productId = await CreateProductAsync(categoryId, unitId);
        var warehouseId = await CreateWarehouseAsync();

        // Seed 1,050 storage locations and balances directly in DB + matching movements
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            var now = DateTimeOffset.UtcNow;

            for (var i = 0; i < 1050; i++)
            {
                var loc = new StorageLocation(warehouseId, $"L{i:D4}", $"Location {i}");
                db.StorageLocations.Add(loc);

                var balance = new StockBalance(productId, warehouseId, loc.Id);
                balance.ApplyDelta(2m);
                db.StockBalances.Add(balance);

                db.StockMovements.Add(new StockMovement(
                    productId, warehouseId, loc.Id, StockMovementType.OpeningBalance, 2m, "BULK", "Seed", now));
            }

            await db.SaveChangesAsync();
        }

        var summary = await _client.GetFromJsonAsync<ProductStockSummaryDto>($"/api/inventory/stock/{productId}");
        Assert.NotNull(summary);
        Assert.Equal(1050, summary!.Locations.Count);
        Assert.Equal(2100m, summary.TotalQuantityOnHand);

        var reconciliation = await _client.GetFromJsonAsync<List<StockReconciliationItemDto>>(
            $"/api/inventory/stock/reconciliation?productId={productId}");
        Assert.Equal(1050, reconciliation!.Count);
        Assert.All(reconciliation, r => Assert.True(r.IsConsistent));
    }

    [Fact]
    public async Task SqliteDecimalCheckConstraints_RejectNegativeDecimalTextAndZero_AllowPositive()
    {
        var (categoryId, unitId) = await CreateCategoryAndUnitAsync(precision: 3);
        var productId = await CreateProductAsync(categoryId, unitId);
        var warehouseId = await CreateWarehouseAsync();

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();

        // Negative TEXT decimal on StockMovement
        await Assert.ThrowsAnyAsync<Exception>(() =>
            db.Database.ExecuteSqlAsync(
                $"INSERT INTO inventory_stock_movements (\"Id\", \"ProductId\", \"WarehouseId\", \"MovementType\", \"Quantity\", \"OccurredAtUtc\", \"CreatedAtUtc\") VALUES ({Guid.NewGuid()}, {productId}, {warehouseId}, 2, {"-5.0"}, 0, 0)"));

        // Negative fractional TEXT decimal on StockBalance
        await Assert.ThrowsAnyAsync<Exception>(() =>
            db.Database.ExecuteSqlAsync(
                $"INSERT INTO inventory_stock_balances (\"Id\", \"ProductId\", \"WarehouseId\", \"QuantityOnHand\", \"Version\", \"CreatedAtUtc\") VALUES ({Guid.NewGuid()}, {productId}, {warehouseId}, {"-0.001"}, 1, 0)"));

        // Zero TEXT decimal on StockMovement
        await Assert.ThrowsAnyAsync<Exception>(() =>
            db.Database.ExecuteSqlAsync(
                $"INSERT INTO inventory_stock_movements (\"Id\", \"ProductId\", \"WarehouseId\", \"MovementType\", \"Quantity\", \"OccurredAtUtc\", \"CreatedAtUtc\") VALUES ({Guid.NewGuid()}, {productId}, {warehouseId}, 2, {"0"}, 0, 0)"));

        // Valid positive decimal via normal receipt succeeds
        var valid = await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/receipts",
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(productId, warehouseId, null, 0.001m, "REC-POS", "Valid", null, 10m));
        Assert.Equal(HttpStatusCode.Created, valid.StatusCode);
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
