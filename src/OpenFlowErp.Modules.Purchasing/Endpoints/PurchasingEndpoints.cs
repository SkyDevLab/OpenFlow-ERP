using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Purchasing.Application;
using OpenFlowErp.Modules.Purchasing.Domain;

namespace OpenFlowErp.Modules.Purchasing.Endpoints;

internal static class PurchasingEndpoints
{
    public static void MapPurchasingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/purchasing")
            .WithTags("Purchasing")
            .RequireAuthorization();

        MapSupplierEndpoints(group);
        MapPurchaseOrderEndpoints(group);
        group.MapPurchaseBillEndpoints();
        group.MapSupplierPaymentEndpoints();
    }

    private static void MapSupplierEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/suppliers", async (
            string? search,
            bool? isActive,
            SupplierService service,
            CancellationToken ct,
            int page = 1,
            int pageSize = 20) =>
            Results.Ok(await service.GetSuppliersAsync(
                search,
                isActive,
                page <= 0 ? 1 : page,
                pageSize <= 0 ? 20 : pageSize,
                ct)))
            .RequirePermission(PurchasingPermissions.SuppliersRead);

        group.MapGet("/suppliers/{id:guid}", async (Guid id, SupplierService service, CancellationToken ct) =>
        {
            var supplier = await service.GetSupplierByIdAsync(id, ct);
            return supplier is null ? Results.NotFound() : Results.Ok(supplier);
        })
        .RequirePermission(PurchasingPermissions.SuppliersRead);

        group.MapPost("/suppliers", (
            CreateSupplierRequest request,
            SupplierService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await service.CreateSupplierAsync(request, ct);
                return Results.Created($"/api/purchasing/suppliers/{created.Id}", created);
            }))
            .RequirePermission(PurchasingPermissions.SuppliersManage);

        group.MapPut("/suppliers/{id:guid}", (
            Guid id,
            UpdateSupplierRequest request,
            SupplierService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.UpdateSupplierAsync(id, request, ct))))
            .RequirePermission(PurchasingPermissions.SuppliersManage);

        group.MapPost("/suppliers/{id:guid}/deactivate", (
            Guid id,
            SupplierService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.DeactivateSupplierAsync(id, ct))))
            .RequirePermission(PurchasingPermissions.SuppliersManage);

        group.MapPost("/suppliers/{id:guid}/activate", (
            Guid id,
            SupplierService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.ActivateSupplierAsync(id, ct))))
            .RequirePermission(PurchasingPermissions.SuppliersManage);
    }

    private static void MapPurchaseOrderEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/orders", async (
            string? search,
            PurchaseOrderStatus? status,
            Guid? supplierId,
            PurchaseOrderService service,
            CancellationToken ct,
            int page = 1,
            int pageSize = 20) =>
            Results.Ok(await service.GetOrdersAsync(
                search,
                status,
                supplierId,
                page <= 0 ? 1 : page,
                pageSize <= 0 ? 20 : pageSize,
                ct)))
            .RequirePermission(PurchasingPermissions.OrdersRead);

        group.MapGet("/orders/{id:guid}", async (Guid id, PurchaseOrderService service, CancellationToken ct) =>
        {
            var order = await service.GetOrderByIdAsync(id, ct);
            return order is null ? Results.NotFound() : Results.Ok(order);
        })
        .RequirePermission(PurchasingPermissions.OrdersRead);

        group.MapPost("/orders", (
            CreatePurchaseOrderRequest request,
            PurchaseOrderService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await service.CreateOrderAsync(request, ct);
                return Results.Created($"/api/purchasing/orders/{created.Id}", created);
            }))
            .RequirePermission(PurchasingPermissions.OrdersManage);

        group.MapPut("/orders/{id:guid}", (
            Guid id,
            UpdatePurchaseOrderRequest request,
            PurchaseOrderService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.UpdateOrderAsync(id, request, ct))))
            .RequirePermission(PurchasingPermissions.OrdersManage);

        group.MapPost("/orders/{id:guid}/submit", (
            Guid id,
            PurchaseOrderService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.SubmitOrderAsync(id, ct))))
            .RequirePermission(PurchasingPermissions.OrdersSubmit);

        group.MapPost("/orders/{id:guid}/cancel", (
            Guid id,
            PurchaseOrderService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.CancelOrderAsync(id, ct))))
            .RequirePermission(PurchasingPermissions.OrdersManage);

        group.MapPost("/orders/{id:guid}/receive", (
            Guid id,
            ReceivePurchaseOrderRequest request,
            GoodsReceiptService service,
            HttpContext http,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var headerKey = http.Request.Headers["Idempotency-Key"].ToString();
                if (!string.IsNullOrWhiteSpace(headerKey))
                {
                    request = request with { IdempotencyKey = headerKey };
                }

                var receipt = await service.ReceiveAsync(id, request, ct);
                return Results.Created($"/api/purchasing/orders/{id}", receipt);
            }))
            .RequirePermission(PurchasingPermissions.OrdersReceive);
    }

    internal static async Task<IResult> ExecuteAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (PurchasingDomainException ex)
        {
            var statusCode = ex.Kind switch
            {
                PurchasingErrorKind.NotFound => StatusCodes.Status404NotFound,
                PurchasingErrorKind.Conflict => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status400BadRequest
            };

            return Results.Problem(
                title: ex.Kind.ToString(),
                detail: ex.Message,
                statusCode: statusCode);
        }
    }
}
