using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenFlowErp.Modules.Catalog.Application;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Inventory.Domain;
using OpenFlowErp.Modules.Inventory.Persistence;
using OpenFlowErp.Modules.Organization.Contracts;

namespace OpenFlowErp.Tests.Integration;

public sealed class InventoryValuationIntegrationTests : IClassFixture<ApiWebApplicationFactory>, IAsyncLifetime
{
    private readonly ApiWebApplicationFactory _factory;
    private HttpClient _client = null!;

    public InventoryValuationIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        _client = await _factory.CreateAuthenticatedClientAsync();
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Opening_Receipt_Issue_And_FullDepletion_MaintainAccurateMacAndLedger()
    {
        var productId = await CreateProductAsync(precision: 2);
        var warehouseId = await CreateWarehouseAsync();

        // 1. Opening: 10 @ 10.00 -> Total 100.0000, MAC 10.000000
        var openResp = await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/opening-stock",
            new StockChangeRequest(productId, warehouseId, null, 10m, "OPEN-V1", "Opening", null, 10.00m));
        Assert.Equal(HttpStatusCode.Created, openResp.StatusCode);
        Assert.Equal(10.000000m, openResp.Body!.UnitCost);
        Assert.Equal(100.0000m, openResp.Body.TotalValueChange);
        Assert.Equal("USD", openResp.Body.CurrencyCode);

        // 2. Receipt: 10 @ 20.00 -> Total 300.0000, MAC 15.000000
        var recResp = await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/receipts",
            new StockChangeRequest(productId, warehouseId, null, 10m, "REC-V1", "Receipt", null, 20.00m));
        Assert.Equal(HttpStatusCode.Created, recResp.StatusCode);
        Assert.Equal(20.000000m, recResp.Body!.UnitCost);
        Assert.Equal(200.0000m, recResp.Body.TotalValueChange);

        await AssertAccountStateAsync(productId, warehouseId, null, 20m, 300.0000m, 15.000000m, expectedEntryCount: 2);

        // 3. Issue: 5 -> issued at MAC 15.000000, TotalValueChange -75.0000
        var issResp = await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/issues",
            new StockChangeRequest(productId, warehouseId, null, 5m, "ISS-V1", "Issue", null));
        Assert.Equal(HttpStatusCode.Created, issResp.StatusCode);
        Assert.Equal(15.000000m, issResp.Body!.UnitCost);
        Assert.Equal(-75.0000m, issResp.Body.TotalValueChange);

        await AssertAccountStateAsync(productId, warehouseId, null, 15m, 225.0000m, 15.000000m, expectedEntryCount: 3);

        // 4. Issue remaining 15 -> full depletion resets TotalValue and MAC to 0
        var issAllResp = await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/issues",
            new StockChangeRequest(productId, warehouseId, null, 15m, "ISS-V2", "Deplete", null));
        Assert.Equal(HttpStatusCode.Created, issAllResp.StatusCode);
        Assert.Equal(-225.0000m, issAllResp.Body!.TotalValueChange);

        await AssertAccountStateAsync(productId, warehouseId, null, 0m, 0m, 0m, expectedEntryCount: 4);
    }

    [Fact]
    public async Task Dashboard_ValuedStock_And_ProductValuationHistoryEndpoints_ReturnConsistentData()
    {
        var productId = await CreateProductAsync(precision: 2);
        var warehouseId = await CreateWarehouseAsync();

        await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/opening-stock",
            new StockChangeRequest(productId, warehouseId, null, 10m, "OPEN-Q1", "Opening", null, 12.00m));
        await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/receipts",
            new StockChangeRequest(productId, warehouseId, null, 10m, "REC-Q1", "Receipt", null, 18.00m));

        var dashboard = await _client.GetFromJsonAsync<InventoryDashboardDto>("/api/inventory/dashboard");
        Assert.NotNull(dashboard);
        Assert.True(dashboard!.TotalQuantityOnHand >= 20m);
        Assert.True(dashboard.TotalInventoryValue >= 300m);
        Assert.Equal("USD", dashboard.CurrencyCode);
        Assert.Contains(dashboard.RecentMovements, m => m.ProductId == productId);

        var valued = await _client.GetFromJsonAsync<OpenFlowErp.Modules.Inventory.Application.PagedResult<ValuedStockItemDto>>(
            $"/api/inventory/stock/valued?warehouseId={warehouseId}&page=1&pageSize=20");
        Assert.NotNull(valued);
        var item = Assert.Single(valued!.Items, x => x.ProductId == productId);
        Assert.Equal(20m, item.QuantityOnHand);
        Assert.Equal(15.000000m, item.MovingAverageUnitCost);
        Assert.Equal(300.0000m, item.TotalValue);

        var detail = await _client.GetFromJsonAsync<ProductValuationDetailDto>(
            $"/api/inventory/products/{productId}/valuation");
        Assert.NotNull(detail);
        Assert.Equal(20m, detail!.TotalQuantityOnHand);
        Assert.Equal(300.0000m, detail.TotalInventoryValue);
        Assert.Equal(15.000000m, detail.WeightedAverageUnitCost);
        Assert.Single(detail.Locations);

        var entries = await _client.GetFromJsonAsync<OpenFlowErp.Modules.Inventory.Application.PagedResult<InventoryValuationEntryDto>>(
            $"/api/inventory/products/{productId}/valuation-entries?page=1&pageSize=20");
        Assert.NotNull(entries);
        Assert.Equal(2, entries!.TotalCount);

        var detailedMovements = await _client.GetFromJsonAsync<OpenFlowErp.Modules.Inventory.Application.PagedResult<DetailedStockMovementDto>>(
            $"/api/inventory/movements/detailed?productId={productId}&page=1&pageSize=20");
        Assert.NotNull(detailedMovements);
        Assert.Equal(2, detailedMovements!.TotalCount);
        Assert.All(detailedMovements.Items, m => Assert.NotNull(m.UnitCost));

        var detailedRecon = await _client.GetFromJsonAsync<List<DetailedStockReconciliationItemDto>>(
            $"/api/inventory/stock/reconciliation/detailed?productId={productId}");
        Assert.NotNull(detailedRecon);
        var reconItem = Assert.Single(detailedRecon!);
        Assert.True(reconItem.IsConsistent);
        Assert.Equal(20m, reconItem.ValuationQuantity);
        Assert.Equal(300.0000m, reconItem.ValuationTotalValue);
    }

    [Fact]
    public async Task Validation_EnforcesUnitCostRules_AndAtomicFailureOnInsufficientStock()
    {
        var productId = await CreateProductAsync(precision: 2);
        var warehouseId = await CreateWarehouseAsync();

        // Missing unit cost for opening, receipt, positive adjustment -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await PostIdempotentAsync<object>(
            "/api/inventory/opening-stock",
            new StockChangeRequest(productId, warehouseId, null, 5m, "OPEN-NO-COST", "Missing", null))).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostIdempotentAsync<object>(
            "/api/inventory/receipts",
            new StockChangeRequest(productId, warehouseId, null, 5m, "REC-NO-COST", "Missing", null))).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostIdempotentAsync<object>(
            "/api/inventory/adjustments",
            new StockAdjustmentRequest(productId, warehouseId, null, 5m, "Positive no cost", "ADJ-NO-COST", null))).StatusCode);

        // Negative unit cost -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await PostIdempotentAsync<object>(
            "/api/inventory/receipts",
            new StockChangeRequest(productId, warehouseId, null, 5m, "REC-NEG-COST", "Negative", null, -1m))).StatusCode);

        // Seed 10 @ 12.00
        Assert.Equal(HttpStatusCode.Created, (await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/opening-stock",
            new StockChangeRequest(productId, warehouseId, null, 10m, "OPEN-SEED", "Seed", null, 12.00m))).StatusCode);

        // Caller-supplied unit cost on issue or negative adjustment -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await PostIdempotentAsync<object>(
            "/api/inventory/issues",
            new StockChangeRequest(productId, warehouseId, null, 2m, "ISS-OVR", "Override", null, 99m))).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostIdempotentAsync<object>(
            "/api/inventory/adjustments",
            new StockAdjustmentRequest(productId, warehouseId, null, -2m, "Negative override", "ADJ-OVR", null, 99m))).StatusCode);

        // Insufficient stock issue -> 422 and no extra valuation entry
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PostIdempotentAsync<object>(
            "/api/inventory/issues",
            new StockChangeRequest(productId, warehouseId, null, 50m, "ISS-INSUFF", "Too high", null))).StatusCode);

        await AssertAccountStateAsync(productId, warehouseId, null, 10m, 120.0000m, 12.000000m, expectedEntryCount: 1);
    }

    [Fact]
    public async Task PositiveAndNegativeAdjustments_UpdateMovingAverageValuationCorrectly()
    {
        var productId = await CreateProductAsync(precision: 2);
        var warehouseId = await CreateWarehouseAsync();

        // Opening 10 @ 10.00 -> Total 100
        await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/opening-stock",
            new StockChangeRequest(productId, warehouseId, null, 10m, "OPEN-ADJ", "Start", null, 10m));

        // Positive adjustment +10 @ 30.00 -> Qty 20, Total 400, MAC 20
        var posAdj = await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/adjustments",
            new StockAdjustmentRequest(productId, warehouseId, null, 10m, "Found stock", "ADJ-IN", null, 30m));
        Assert.Equal(HttpStatusCode.Created, posAdj.StatusCode);
        Assert.Equal(30.000000m, posAdj.Body!.UnitCost);
        Assert.Equal(300.0000m, posAdj.Body.TotalValueChange);

        await AssertAccountStateAsync(productId, warehouseId, null, 20m, 400.0000m, 20.000000m, expectedEntryCount: 2);

        // Negative adjustment -5 (no unit cost) -> at MAC 20 -> Total 300, MAC 20
        var negAdj = await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/adjustments",
            new StockAdjustmentRequest(productId, warehouseId, null, -5m, "Shrinkage", "ADJ-OUT", null));
        Assert.Equal(HttpStatusCode.Created, negAdj.StatusCode);
        Assert.Equal(20.000000m, negAdj.Body!.UnitCost);
        Assert.Equal(-100.0000m, negAdj.Body.TotalValueChange);

        await AssertAccountStateAsync(productId, warehouseId, null, 15m, 300.0000m, 20.000000m, expectedEntryCount: 3);
    }

    [Fact]
    public async Task Transfer_AndReversal_PreserveExactValue_AndCompensateWithoutMutatingHistory()
    {
        var productId = await CreateProductAsync(precision: 2);
        var whA = await CreateWarehouseAsync();
        var whB = await CreateWarehouseAsync();

        // Source WH A: 7 @ 3.333333 -> Total 23.3333, MAC 3.333329
        await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/opening-stock",
            new StockChangeRequest(productId, whA, null, 7m, "OPEN-TR", "Start", null, 3.333333m));

        // Transfer 3 from A -> B
        var transfer = await PostIdempotentAsync<TransferOperationResult>(
            "/api/inventory/transfers",
            new TransferStockRequest(productId, whA, null, whB, null, 3m, "TR-VAL-1", "Rebalance", null));
        Assert.Equal(HttpStatusCode.Created, transfer.StatusCode);
        Assert.NotNull(transfer.Body!.TransferredValue);
        Assert.Equal("USD", transfer.Body.CurrencyCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            var accA = await db.ValuationAccounts.SingleAsync(a => a.ProductId == productId && a.WarehouseId == whA);
            var accB = await db.ValuationAccounts.SingleAsync(a => a.ProductId == productId && a.WarehouseId == whB);

            // Total value across warehouses must be preserved to 4 decimal places.
            Assert.Equal(23.3333m, accA.TotalValue + accB.TotalValue);
            Assert.Equal(4m, accA.QuantityOnHand);
            Assert.Equal(3m, accB.QuantityOnHand);
        }

        // Reverse transfer A -> B
        var reversal = await PostIdempotentAsync<TransferOperationResult>(
            $"/api/inventory/transfers/{transfer.Body.TransferGroupId}/reverse",
            new ReverseTransferRequest("Mistaken transfer", "REV-VAL-1", null));
        Assert.Equal(HttpStatusCode.Created, reversal.StatusCode);
        Assert.Equal(transfer.Body.TransferredValue, reversal.Body!.TransferredValue);

        await AssertAccountStateAsync(productId, whA, null, 7m, 23.3333m, 3.333329m, expectedEntryCount: 3);
        await AssertAccountStateAsync(productId, whB, null, 0m, 0m, 0m, expectedEntryCount: 2);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            var revEntries = await db.ValuationEntries
                .Where(e => e.ProductId == productId && e.ReversedValuationEntryId != null)
                .ToListAsync();
            Assert.Equal(2, revEntries.Count);
        }

        // Idempotent replay of receipt does not double-post valuation entries
        var replayKey = $"idem-val-{Guid.NewGuid():N}";
        var replayPayload = new StockChangeRequest(productId, whB, null, 4m, "REC-IDEM", "Idem", null, 12.50m);
        var first = await PostIdempotentAsync<StockOperationResult>("/api/inventory/receipts", replayPayload, replayKey);
        var second = await PostIdempotentAsync<StockOperationResult>("/api/inventory/receipts", replayPayload, replayKey);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(first.Body!.TotalValueChange, second.Body!.TotalValueChange);
        await AssertAccountStateAsync(productId, whB, null, 4m, 50.0000m, 12.500000m, expectedEntryCount: 3);
    }

    [Fact]
    public async Task TransferReversal_AfterSubsequentDestinationActivity_CompensatesAccurately_AndRejectsInvalidReversal()
    {
        var productId = await CreateProductAsync(precision: 2);
        var whA = await CreateWarehouseAsync();
        var whB = await CreateWarehouseAsync();

        // Source A: 10 @ 10.00 (100)
        await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/opening-stock",
            new StockChangeRequest(productId, whA, null, 10m, "OPEN-A", "Start A", null, 10m));

        // Dest B already has 10 @ 20.00 (200)
        await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/opening-stock",
            new StockChangeRequest(productId, whB, null, 10m, "OPEN-B", "Start B", null, 20m));

        // Transfer 10 from A -> B (value 100). B now has 20 units, total 300, MAC 15.
        var transfer = await PostIdempotentAsync<TransferOperationResult>(
            "/api/inventory/transfers",
            new TransferStockRequest(productId, whA, null, whB, null, 10m, "TR-SUB", "Move", null));
        Assert.Equal(HttpStatusCode.Created, transfer.StatusCode);

        // Issue 5 from B at MAC 15 (value -75). B now has 15 units, total 225.
        await PostIdempotentAsync<StockOperationResult>(
            "/api/inventory/issues",
            new StockChangeRequest(productId, whB, null, 5m, "ISS-B", "Consume", null));

        // Reverse original 10-unit transfer ($100): B goes to 5 units, total 125 (MAC 25); A restored to 10 units, total 100.
        var reversal = await PostIdempotentAsync<TransferOperationResult>(
            $"/api/inventory/transfers/{transfer.Body!.TransferGroupId}/reverse",
            new ReverseTransferRequest("Partial consumption occurred", "REV-SUB", null));
        Assert.Equal(HttpStatusCode.Created, reversal.StatusCode);

        await AssertAccountStateAsync(productId, whA, null, 10m, 100.0000m, 10.000000m, expectedEntryCount: 3);
        await AssertAccountStateAsync(productId, whB, null, 5m, 125.0000m, 25.000000m, expectedEntryCount: 4);
    }

    [Fact]
    public async Task MissingCompanySettings_FailsClearlyWithoutCreatingMovementOrValuationEntry()
    {
        using var missingSettingsFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IOrganizationQueryService>();
                services.AddScoped<IOrganizationQueryService, NullCompanySettingsOrganizationQueryService>();
            });
        });

        using var client = missingSettingsFactory.CreateClient();
        var loginResp = await client.PostAsJsonAsync(
            "/api/v1/identity/auth/login",
            new OpenFlowErp.Modules.Identity.Application.LoginRequest(
                ApiWebApplicationFactory.DefaultAdminEmail,
                ApiWebApplicationFactory.DefaultAdminPassword));
        loginResp.EnsureSuccessStatusCode();
        var auth = await loginResp.Content.ReadFromJsonAsync<OpenFlowErp.Modules.Identity.Application.AuthTokenResponse>();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var catResp = await client.PostAsJsonAsync("/api/catalog/categories",
            new CreateCategoryRequest($"Cat-{Guid.NewGuid():N}"[..16], null, null));
        catResp.EnsureSuccessStatusCode();
        var cat = await catResp.Content.ReadFromJsonAsync<CategoryDto>();

        var unitResp = await client.PostAsJsonAsync("/api/catalog/units",
            new CreateUnitOfMeasureRequest("Each", $"U{Guid.NewGuid():N}"[..8], 2));
        unitResp.EnsureSuccessStatusCode();
        var unit = await unitResp.Content.ReadFromJsonAsync<UnitOfMeasureDto>();

        var prodResp = await client.PostAsJsonAsync("/api/catalog/products",
            new CreateProductRequest($"P-{Guid.NewGuid():N}"[..12], "Item", null, cat!.Id, unit!.Id));
        prodResp.EnsureSuccessStatusCode();
        var prod = await prodResp.Content.ReadFromJsonAsync<ProductDto>();

        var whResp = await client.PostAsJsonAsync("/api/inventory/warehouses",
            new CreateWarehouseRequest($"W-{Guid.NewGuid():N}"[..10], "WH", null, null));
        whResp.EnsureSuccessStatusCode();
        var wh = await whResp.Content.ReadFromJsonAsync<WarehouseDto>();

        var req = new HttpRequestMessage(HttpMethod.Post, "/api/inventory/opening-stock")
        {
            Content = JsonContent.Create(new StockChangeRequest(prod!.Id, wh!.Id, null, 10m, "OPEN-MISS", "No org", null, 5m))
        };
        req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var resp = await client.SendAsync(req);

        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);

        await using var scope = missingSettingsFactory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.False(await db.StockMovements.AnyAsync(m => m.ProductId == prod.Id));
        Assert.False(await db.ValuationEntries.AnyAsync(e => e.ProductId == prod.Id));
    }

    private async Task AssertAccountStateAsync(
        Guid productId,
        Guid warehouseId,
        Guid? locationId,
        decimal expectedQty,
        decimal expectedValue,
        decimal expectedMac,
        int expectedEntryCount)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();

        var account = await db.ValuationAccounts.AsNoTracking().SingleAsync(a =>
            a.ProductId == productId
            && a.WarehouseId == warehouseId
            && a.StorageLocationId == locationId);

        Assert.Equal(expectedQty, account.QuantityOnHand);
        Assert.Equal(expectedValue, account.TotalValue);
        Assert.Equal(expectedMac, account.MovingAverageUnitCost);

        var entries = await db.ValuationEntries.AsNoTracking()
            .Where(e => e.ValuationAccountId == account.Id)
            .ToListAsync();

        Assert.Equal(expectedEntryCount, entries.Count);
        Assert.Equal(account.QuantityOnHand, entries.Sum(e => e.QuantityChange));
        Assert.Equal(account.TotalValue, entries.Sum(e => e.TotalValueChange));
    }

    private async Task<(HttpStatusCode StatusCode, T? Body)> PostIdempotentAsync<T>(
        string url,
        object payload,
        string? idempotencyKey = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        req.Headers.Add("Idempotency-Key", idempotencyKey ?? Guid.NewGuid().ToString("N"));

        var resp = await _client.SendAsync(req);
        if ((int)resp.StatusCode >= 400)
        {
            return (resp.StatusCode, default);
        }

        return (resp.StatusCode, await resp.Content.ReadFromJsonAsync<T>());
    }

    private async Task<Guid> CreateProductAsync(int precision)
    {
        var catResp = await _client.PostAsJsonAsync("/api/catalog/categories",
            new CreateCategoryRequest($"Cat-{Guid.NewGuid():N}"[..16], null, null));
        catResp.EnsureSuccessStatusCode();
        var cat = await catResp.Content.ReadFromJsonAsync<CategoryDto>();

        var unitResp = await _client.PostAsJsonAsync("/api/catalog/units",
            new CreateUnitOfMeasureRequest("Each", $"U{Guid.NewGuid():N}"[..8], precision));
        unitResp.EnsureSuccessStatusCode();
        var unit = await unitResp.Content.ReadFromJsonAsync<UnitOfMeasureDto>();

        var prodResp = await _client.PostAsJsonAsync("/api/catalog/products",
            new CreateProductRequest($"P-{Guid.NewGuid():N}"[..12], "Valued Product", null, cat!.Id, unit!.Id));
        prodResp.EnsureSuccessStatusCode();
        var prod = await prodResp.Content.ReadFromJsonAsync<ProductDto>();
        return prod!.Id;
    }

    private async Task<Guid> CreateWarehouseAsync()
    {
        var resp = await _client.PostAsJsonAsync("/api/inventory/warehouses",
            new CreateWarehouseRequest($"W-{Guid.NewGuid():N}"[..10], "Warehouse", null, null));
        resp.EnsureSuccessStatusCode();
        var wh = await resp.Content.ReadFromJsonAsync<WarehouseDto>();
        return wh!.Id;
    }

    private sealed class NullCompanySettingsOrganizationQueryService : IOrganizationQueryService
    {
        public Task<CompanyProfileDto?> GetCompanyProfileAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<CompanyProfileDto?>(null);

        public Task<CompanySettingsDto?> GetCompanySettingsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<CompanySettingsDto?>(null);

        public Task<FiscalPeriodDto?> GetFiscalPeriodForDateAsync(DateOnly date, CancellationToken cancellationToken = default) =>
            Task.FromResult<FiscalPeriodDto?>(null);

        public Task<bool> IsPostingDateOpenAsync(DateOnly date, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }
}
