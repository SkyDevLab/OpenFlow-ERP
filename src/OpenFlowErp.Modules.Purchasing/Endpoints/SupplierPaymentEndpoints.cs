using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Purchasing.Application;
using OpenFlowErp.Modules.Purchasing.Domain;

namespace OpenFlowErp.Modules.Purchasing.Endpoints;

internal static class SupplierPaymentEndpoints
{
    public static void MapSupplierPaymentEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/payments", async (
            Guid? supplierId,
            SupplierPaymentStatus? status,
            string? search,
            SupplierPaymentService service,
            CancellationToken ct,
            int page = 1,
            int pageSize = 20) =>
            Results.Ok(await service.GetPaymentsAsync(
                supplierId,
                status,
                search,
                page <= 0 ? 1 : page,
                pageSize <= 0 ? 20 : pageSize,
                ct)))
            .RequirePermission(PurchasingPermissions.PaymentsRead);

        group.MapGet("/payments/{id:guid}", async (Guid id, SupplierPaymentService service, CancellationToken ct) =>
        {
            var payment = await service.GetPaymentByIdAsync(id, ct);
            return payment is null ? Results.NotFound() : Results.Ok(payment);
        })
        .RequirePermission(PurchasingPermissions.PaymentsRead);

        group.MapPost("/payments", (
            CreateSupplierPaymentRequest request,
            SupplierPaymentService service,
            HttpContext http,
            CancellationToken ct) =>
            PurchasingEndpoints.ExecuteAsync(async () =>
            {
                var headerKey = http.Request.Headers["Idempotency-Key"].ToString();
                var idempotencyKey = string.IsNullOrWhiteSpace(headerKey) ? null : headerKey.Trim();
                var created = await service.CreatePaymentAsync(request, idempotencyKey, ct);
                return Results.Created($"/api/purchasing/payments/{created.Id}", created);
            }))
            .RequirePermission(PurchasingPermissions.PaymentsManage);

        group.MapPost("/payments/{id:guid}/allocate", (
            Guid id,
            AllocateSupplierPaymentRequest request,
            SupplierPaymentService service,
            CancellationToken ct) =>
            PurchasingEndpoints.ExecuteAsync(async () =>
                Results.Ok(await service.AllocateAsync(id, request, ct))))
            .RequirePermission(PurchasingPermissions.PaymentsManage);

        group.MapPost("/payments/{id:guid}/cancel", (
            Guid id,
            SupplierPaymentService service,
            CancellationToken ct) =>
            PurchasingEndpoints.ExecuteAsync(async () =>
                Results.Ok(await service.CancelPaymentAsync(id, ct))))
            .RequirePermission(PurchasingPermissions.PaymentsManage);

        group.MapPost("/payments/{id:guid}/post", (
            Guid id,
            SupplierPaymentService service,
            HttpContext http,
            CancellationToken ct) =>
            PurchasingEndpoints.ExecuteAsync(async () =>
            {
                var headerKey = http.Request.Headers["Idempotency-Key"].ToString();
                var idempotencyKey = string.IsNullOrWhiteSpace(headerKey) ? null : headerKey.Trim();
                return Results.Ok(await service.PostPaymentAsync(id, idempotencyKey, ct));
            }))
            .RequirePermission(PurchasingPermissions.PaymentsPost);

        group.MapPost("/payments/{id:guid}/reverse", (
            Guid id,
            ReverseSupplierPaymentRequest request,
            SupplierPaymentService service,
            CancellationToken ct) =>
            PurchasingEndpoints.ExecuteAsync(async () =>
                Results.Ok(await service.ReversePaymentAsync(id, request, ct))))
            .RequirePermission(PurchasingPermissions.PaymentsPost);
    }
}
