using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Inventory.Domain;

namespace OpenFlowErp.Modules.Inventory.Endpoints;

internal static class InventoryEndpoints
{
    public static void MapInventoryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/inventory")
            .WithTags("Inventory")
            .RequireAuthorization();

        MapWarehouseEndpoints(group);
        MapStockEndpoints(group);
        group.MapInventoryDashboardEndpoints();
        group.MapInventoryValuationEndpoints();
        group.MapInventoryMovementQueryEndpoints();
    }

    private static void MapWarehouseEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/warehouses", async (
            InventoryCatalogService catalog,
            bool? isActive,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var (p, ps) = NormalizePaging(page, pageSize);
            return Results.Ok(await catalog.GetWarehousesAsync(isActive, p, ps, ct));
        })
        .RequirePermission(InventoryPermissions.WarehousesRead);

        group.MapGet("/warehouses/{id:guid}", async (
            Guid id,
            InventoryCatalogService catalog,
            CancellationToken ct) =>
        {
            var item = await catalog.GetWarehouseByIdAsync(id, ct);
            return item is null ? Results.NotFound() : Results.Ok(item);
        })
        .RequirePermission(InventoryPermissions.WarehousesRead);

        group.MapPost("/warehouses", (
            CreateWarehouseRequest request,
            InventoryCatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await catalog.CreateWarehouseAsync(request, ct);
                return Results.Created($"/api/inventory/warehouses/{created.Id}", created);
            }))
            .RequirePermission(InventoryPermissions.WarehousesManage);

        group.MapPut("/warehouses/{id:guid}", (
            Guid id,
            UpdateWarehouseRequest request,
            InventoryCatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
                Results.Ok(await catalog.UpdateWarehouseAsync(id, request, ct))))
            .RequirePermission(InventoryPermissions.WarehousesManage);

        group.MapDelete("/warehouses/{id:guid}", (
            Guid id,
            InventoryCatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                await catalog.DeactivateWarehouseAsync(id, ct);
                return Results.NoContent();
            }))
            .RequirePermission(InventoryPermissions.WarehousesManage);

        group.MapGet("/warehouses/{warehouseId:guid}/locations", async (
            Guid warehouseId,
            InventoryCatalogService catalog,
            bool? isActive,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var (p, ps) = NormalizePaging(page, pageSize);
            return Results.Ok(await catalog.GetLocationsByWarehouseAsync(warehouseId, isActive, p, ps, ct));
        })
        .RequirePermission(InventoryPermissions.WarehousesRead);

        group.MapGet("/locations/{id:guid}", async (
            Guid id,
            InventoryCatalogService catalog,
            CancellationToken ct) =>
        {
            var item = await catalog.GetLocationByIdAsync(id, ct);
            return item is null ? Results.NotFound() : Results.Ok(item);
        })
        .RequirePermission(InventoryPermissions.WarehousesRead);

        group.MapPost("/warehouses/{warehouseId:guid}/locations", (
            Guid warehouseId,
            CreateStorageLocationRequest request,
            InventoryCatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await catalog.CreateLocationAsync(warehouseId, request, ct);
                return Results.Created($"/api/inventory/locations/{created.Id}", created);
            }))
            .RequirePermission(InventoryPermissions.WarehousesManage);

        group.MapPut("/locations/{id:guid}", (
            Guid id,
            UpdateStorageLocationRequest request,
            InventoryCatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
                Results.Ok(await catalog.UpdateLocationAsync(id, request, ct))))
            .RequirePermission(InventoryPermissions.WarehousesManage);

        group.MapDelete("/locations/{id:guid}", (
            Guid id,
            InventoryCatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                await catalog.DeactivateLocationAsync(id, ct);
                return Results.NoContent();
            }))
            .RequirePermission(InventoryPermissions.WarehousesManage);
    }

    private static void MapStockEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/stock", async (
            InventoryStockService stock,
            Guid? productId,
            Guid? warehouseId,
            Guid? locationId,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var (p, ps) = NormalizePaging(page, pageSize);
            return Results.Ok(await stock.GetStockAsync(productId, warehouseId, locationId, p, ps, ct));
        })
        .RequirePermission(InventoryPermissions.StockRead);

        group.MapGet("/stock/{productId:guid}", async (
            Guid productId,
            InventoryStockService stock,
            CancellationToken ct) =>
        {
            var summary = await stock.GetProductStockAsync(productId, ct);
            return summary is null ? Results.NotFound() : Results.Ok(summary);
        })
        .RequirePermission(InventoryPermissions.StockRead);

        group.MapGet("/stock/reconciliation", async (
            InventoryStockService stock,
            Guid? productId,
            CancellationToken ct = default) =>
            Results.Ok(await stock.ReconcileBalancesAsync(productId, ct)))
            .RequirePermission(InventoryPermissions.StockRead);

        group.MapGet("/movements", async (
            InventoryStockService stock,
            Guid? productId,
            Guid? warehouseId,
            Guid? locationId,
            StockMovementType? movementType,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtc,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var (p, ps) = NormalizePaging(page, pageSize);
            return Results.Ok(await stock.GetMovementsAsync(
                productId, warehouseId, locationId, movementType, fromUtc, toUtc, p, ps, ct));
        })
        .RequirePermission(InventoryPermissions.StockRead);

        group.MapPost("/opening-stock", (
            HttpContext httpContext,
            StockChangeRequest request,
            InventoryStockService stock,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var key = GetIdempotencyKey(httpContext);
                var (result, isReplay) = await stock.RecordOpeningStockAsync(key, request, ct);
                return isReplay
                    ? Results.Ok(result)
                    : Results.Created($"/api/inventory/movements/{result.MovementId}", result);
            }))
            .RequirePermission(InventoryPermissions.StockOpen);

        group.MapPost("/receipts", (
            HttpContext httpContext,
            StockChangeRequest request,
            InventoryStockService stock,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var key = GetIdempotencyKey(httpContext);
                var (result, isReplay) = await stock.RecordReceiptAsync(key, request, ct);
                return isReplay
                    ? Results.Ok(result)
                    : Results.Created($"/api/inventory/movements/{result.MovementId}", result);
            }))
            .RequirePermission(InventoryPermissions.StockReceive);

        group.MapPost("/issues", (
            HttpContext httpContext,
            StockChangeRequest request,
            InventoryStockService stock,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var key = GetIdempotencyKey(httpContext);
                var (result, isReplay) = await stock.RecordIssueAsync(key, request, ct);
                return isReplay
                    ? Results.Ok(result)
                    : Results.Created($"/api/inventory/movements/{result.MovementId}", result);
            }))
            .RequirePermission(InventoryPermissions.StockIssue);

        group.MapPost("/adjustments", (
            HttpContext httpContext,
            StockAdjustmentRequest request,
            InventoryStockService stock,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var key = GetIdempotencyKey(httpContext);
                var (result, isReplay) = await stock.RecordAdjustmentAsync(key, request, ct);
                return isReplay
                    ? Results.Ok(result)
                    : Results.Created($"/api/inventory/movements/{result.MovementId}", result);
            }))
            .RequirePermission(InventoryPermissions.StockAdjust);

        group.MapPost("/transfers", (
            HttpContext httpContext,
            TransferStockRequest request,
            InventoryStockService stock,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var key = GetIdempotencyKey(httpContext);
                var (result, isReplay) = await stock.TransferAsync(key, request, ct);
                return isReplay
                    ? Results.Ok(result)
                    : Results.Created($"/api/inventory/movements?transferGroupId={result.TransferGroupId}", result);
            }))
            .RequirePermission(InventoryPermissions.StockTransfer);

        group.MapPost("/transfers/{transferGroupId:guid}/reverse", (
            Guid transferGroupId,
            HttpContext httpContext,
            ReverseTransferRequest request,
            InventoryStockService stock,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var key = GetIdempotencyKey(httpContext);
                var (result, isReplay) = await stock.ReverseTransferAsync(transferGroupId, key, request, ct);
                return isReplay
                    ? Results.Ok(result)
                    : Results.Created($"/api/inventory/movements?transferGroupId={result.TransferGroupId}", result);
            }))
            .RequirePermission(InventoryPermissions.StockReverse);
    }

    private static string GetIdempotencyKey(HttpContext httpContext) =>
        httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault() ?? string.Empty;

    private static (int Page, int PageSize) NormalizePaging(int page, int pageSize)
    {
        var p = page < 1 ? 1 : page;
        var ps = pageSize switch
        {
            < 1 => 20,
            > 100 => 100,
            _ => pageSize
        };
        return (p, ps);
    }

    private static async Task<IResult> ExecuteAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (InventoryDomainException ex)
        {
            var statusCode = ex.Kind switch
            {
                InventoryErrorKind.NotFound => StatusCodes.Status404NotFound,
                InventoryErrorKind.Conflict => StatusCodes.Status409Conflict,
                InventoryErrorKind.InsufficientStock => StatusCodes.Status422UnprocessableEntity,
                _ => StatusCodes.Status400BadRequest
            };

            return Results.Problem(
                statusCode: statusCode,
                title: ex.Kind.ToString(),
                detail: ex.Message);
        }
    }
}
