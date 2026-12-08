using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Inventory.Domain;

namespace OpenFlowErp.Modules.Inventory.Endpoints;

internal static class InventoryMovementQueryEndpoints
{
    public static void MapInventoryMovementQueryEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/movements/detailed", async (
            InventoryMovementQueryService service,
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
            var normalizedPage = page < 1 ? 1 : page;
            var normalizedPageSize = Math.Clamp(pageSize, 1, 100);
            return Results.Ok(await service.GetDetailedMovementsAsync(
                productId,
                warehouseId,
                locationId,
                movementType,
                fromUtc,
                toUtc,
                normalizedPage,
                normalizedPageSize,
                ct));
        })
        .RequirePermission(InventoryPermissions.StockRead);

        group.MapGet("/stock/reconciliation/detailed", async (
            InventoryMovementQueryService service,
            Guid? productId,
            CancellationToken ct = default) =>
            Results.Ok(await service.GetDetailedReconciliationAsync(productId, ct)))
            .RequirePermission(InventoryPermissions.StockRead);
    }
}
