using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Inventory.Application;

namespace OpenFlowErp.Modules.Inventory.Endpoints;

internal static class InventoryDashboardEndpoints
{
    public static void MapInventoryDashboardEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/dashboard", async (
            InventoryDashboardQueryService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetDashboardAsync(ct)))
            .RequirePermission(InventoryPermissions.StockRead);

        group.MapGet("/stock/valued", async (
            InventoryDashboardQueryService service,
            string? search,
            Guid? warehouseId,
            Guid? locationId,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var normalizedPage = page < 1 ? 1 : page;
            var normalizedPageSize = Math.Clamp(pageSize, 1, 100);
            return Results.Ok(await service.GetValuedStockAsync(
                search,
                warehouseId,
                locationId,
                normalizedPage,
                normalizedPageSize,
                ct));
        })
        .RequirePermission(InventoryPermissions.StockRead);
    }
}
