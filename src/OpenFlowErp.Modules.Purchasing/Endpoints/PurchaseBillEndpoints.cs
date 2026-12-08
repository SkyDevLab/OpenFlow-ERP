using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Purchasing.Application;
using OpenFlowErp.Modules.Purchasing.Domain;

namespace OpenFlowErp.Modules.Purchasing.Endpoints;

internal static class PurchaseBillEndpoints
{
    public static void MapPurchaseBillEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/bills", async (
            Guid? supplierId,
            Guid? purchaseOrderId,
            PurchaseBillStatus? status,
            string? search,
            PurchaseBillService service,
            CancellationToken ct,
            int page = 1,
            int pageSize = 20) =>
            Results.Ok(await service.GetBillsAsync(
                supplierId,
                purchaseOrderId,
                status,
                search,
                page <= 0 ? 1 : page,
                pageSize <= 0 ? 20 : pageSize,
                ct)))
            .RequirePermission(PurchasingPermissions.BillsRead);

        group.MapGet("/bills/{id:guid}", async (Guid id, PurchaseBillService service, CancellationToken ct) =>
        {
            var bill = await service.GetBillByIdAsync(id, ct);
            return bill is null ? Results.NotFound() : Results.Ok(bill);
        })
        .RequirePermission(PurchasingPermissions.BillsRead);

        group.MapPost("/orders/{purchaseOrderId:guid}/bills", (
            Guid purchaseOrderId,
            CreatePurchaseBillFromOrderRequest request,
            PurchaseBillService service,
            CancellationToken ct) =>
            PurchasingEndpoints.ExecuteAsync(async () =>
            {
                var created = await service.CreateBillFromOrderAsync(purchaseOrderId, request, ct);
                return Results.Created($"/api/purchasing/bills/{created.Id}", created);
            }))
            .RequirePermission(PurchasingPermissions.BillsManage);

        group.MapPost("/bills", (
            CreatePurchaseBillRequest request,
            PurchaseBillService service,
            CancellationToken ct) =>
            PurchasingEndpoints.ExecuteAsync(async () =>
            {
                var created = await service.CreateBillAsync(request, ct);
                return Results.Created($"/api/purchasing/bills/{created.Id}", created);
            }))
            .RequirePermission(PurchasingPermissions.BillsManage);

        group.MapPost("/bills/{id:guid}/submit", (
            Guid id,
            PurchaseBillService service,
            CancellationToken ct) =>
            PurchasingEndpoints.ExecuteAsync(async () => Results.Ok(await service.SubmitBillAsync(id, ct))))
            .RequirePermission(PurchasingPermissions.BillsManage);

        group.MapPost("/bills/{id:guid}/post", (
            Guid id,
            PurchaseBillService service,
            HttpContext http,
            CancellationToken ct) =>
            PurchasingEndpoints.ExecuteAsync(async () =>
            {
                var headerKey = http.Request.Headers["Idempotency-Key"].ToString();
                var idempotencyKey = string.IsNullOrWhiteSpace(headerKey) ? null : headerKey.Trim();

                PostPurchaseBillRequest? request = null;
                if (http.Request.HasJsonContentType() && (http.Request.ContentLength is null or > 0))
                {
                    request = await http.Request.ReadFromJsonAsync<PostPurchaseBillRequest>(ct);
                }

                return Results.Ok(await service.PostBillAsync(id, idempotencyKey, request, ct));
            }))
            .RequirePermission(PurchasingPermissions.BillsPost);

        group.MapPost("/bills/{id:guid}/cancel", (
            Guid id,
            PurchaseBillService service,
            CancellationToken ct) =>
            PurchasingEndpoints.ExecuteAsync(async () => Results.Ok(await service.CancelBillAsync(id, ct))))
            .RequirePermission(PurchasingPermissions.BillsManage);
    }
}
