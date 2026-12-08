using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Sales.Application;
using OpenFlowErp.Modules.Sales.Domain;

namespace OpenFlowErp.Modules.Sales.Endpoints;

internal static class CustomerPaymentEndpoints
{
    public static void MapCustomerPaymentEndpoints(
        this RouteGroupBuilder group,
        Func<int, int, (int Page, int PageSize)> normalizePaging,
        Func<Func<Task<IResult>>, Task<IResult>> executeAsync)
    {
        group.MapGet("/payments", async (
            CustomerPaymentService service,
            Guid? customerId = null,
            CustomerPaymentStatus? status = null,
            string? search = null,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var (p, ps) = normalizePaging(page, pageSize);
            return Results.Ok(await service.GetPaymentsAsync(customerId, status, search, p, ps, ct));
        })
        .RequirePermission(SalesPermissions.PaymentsRead);

        group.MapGet("/payments/{id:guid}", async (
            Guid id,
            CustomerPaymentService service,
            CancellationToken ct) =>
        {
            var payment = await service.GetPaymentByIdAsync(id, ct);
            return payment is null ? Results.NotFound() : Results.Ok(payment);
        })
        .RequirePermission(SalesPermissions.PaymentsRead);

        group.MapPost("/payments", (
            CreateCustomerPaymentRequest request,
            CustomerPaymentService service,
            HttpContext http,
            CancellationToken ct) =>
            executeAsync(async () =>
            {
                var idempotencyKey = http.Request.Headers["Idempotency-Key"].ToString();
                var created = await service.CreatePaymentAsync(
                    request,
                    string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey,
                    ct);
                return Results.Created($"/api/sales/payments/{created.Id}", created);
            }))
            .RequirePermission(SalesPermissions.PaymentsManage);

        group.MapPost("/payments/{id:guid}/allocate", (
            Guid id,
            AllocateCustomerPaymentRequest request,
            CustomerPaymentService service,
            CancellationToken ct) =>
            executeAsync(async () =>
                Results.Ok(await service.AllocateAsync(id, request, ct))))
            .RequirePermission(SalesPermissions.PaymentsManage);

        group.MapPost("/payments/{id:guid}/cancel", (
            Guid id,
            CustomerPaymentService service,
            CancellationToken ct) =>
            executeAsync(async () =>
                Results.Ok(await service.CancelPaymentAsync(id, ct))))
            .RequirePermission(SalesPermissions.PaymentsManage);

        group.MapPost("/payments/{id:guid}/post", (
            Guid id,
            CustomerPaymentService service,
            HttpContext http,
            CancellationToken ct) =>
            executeAsync(async () =>
            {
                var idempotencyKey = http.Request.Headers["Idempotency-Key"].ToString();
                return Results.Ok(await service.PostPaymentAsync(
                    id,
                    string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey,
                    ct));
            }))
            .RequirePermission(SalesPermissions.PaymentsPost);

        group.MapPost("/payments/{id:guid}/reverse", (
            Guid id,
            ReverseCustomerPaymentRequest request,
            CustomerPaymentService service,
            CancellationToken ct) =>
            executeAsync(async () =>
                Results.Ok(await service.ReversePaymentAsync(id, request, ct))))
            .RequirePermission(SalesPermissions.PaymentsPost);
    }
}
