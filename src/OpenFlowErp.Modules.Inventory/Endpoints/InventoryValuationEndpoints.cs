using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Inventory.Application;

namespace OpenFlowErp.Modules.Inventory.Endpoints;

internal static class InventoryValuationEndpoints
{
    public static void MapInventoryValuationEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/products/{productId:guid}/valuation", async (
            Guid productId,
            InventoryValuationQueryService service,
            CancellationToken ct) =>
        {
            var detail = await service.GetProductValuationAsync(productId, ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        })
        .RequirePermission(InventoryPermissions.StockRead);

        group.MapGet("/products/{productId:guid}/valuation-entries", async (
            Guid productId,
            InventoryValuationQueryService service,
            Guid? warehouseId,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var (p, ps) = NormalizePaging(page, pageSize);
            return Results.Ok(await service.GetValuationEntriesAsync(productId, warehouseId, p, ps, ct));
        })
        .RequirePermission(InventoryPermissions.StockRead);
    }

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
}
