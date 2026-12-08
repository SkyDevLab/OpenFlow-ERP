using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Sales.Application;
using OpenFlowErp.Modules.Sales.Domain;

namespace OpenFlowErp.Modules.Sales.Endpoints;

internal static class SalesInvoiceEndpoints
{
    public static void MapSalesInvoiceEndpoints(
        this RouteGroupBuilder group,
        Func<int, int, (int Page, int PageSize)> normalizePaging,
        Func<Func<Task<IResult>>, Task<IResult>> executeAsync)
    {
        group.MapGet("/invoices", async (
            SalesInvoiceService service,
            Guid? customerId = null,
            Guid? salesOrderId = null,
            SalesInvoiceStatus? status = null,
            string? search = null,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var (p, ps) = normalizePaging(page, pageSize);
            return Results.Ok(await service.GetInvoicesAsync(customerId, salesOrderId, status, search, p, ps, ct));
        })
        .RequirePermission(SalesPermissions.InvoicesRead);

        group.MapGet("/invoices/{id:guid}", async (
            Guid id,
            SalesInvoiceService service,
            CancellationToken ct) =>
        {
            var invoice = await service.GetInvoiceByIdAsync(id, ct);
            return invoice is null ? Results.NotFound() : Results.Ok(invoice);
        })
        .RequirePermission(SalesPermissions.InvoicesRead);

        group.MapPost("/orders/{salesOrderId:guid}/invoices", (
            Guid salesOrderId,
            CreateSalesInvoiceFromOrderRequest request,
            SalesInvoiceService service,
            CancellationToken ct) =>
            executeAsync(async () =>
            {
                var created = await service.CreateInvoiceFromOrderAsync(salesOrderId, request, ct);
                return Results.Created($"/api/sales/invoices/{created.Id}", created);
            }))
            .RequirePermission(SalesPermissions.InvoicesManage);

        group.MapPost("/invoices", (
            CreateSalesInvoiceRequest request,
            SalesInvoiceService service,
            CancellationToken ct) =>
            executeAsync(async () =>
            {
                var created = await service.CreateInvoiceAsync(request, ct);
                return Results.Created($"/api/sales/invoices/{created.Id}", created);
            }))
            .RequirePermission(SalesPermissions.InvoicesManage);

        group.MapPost("/invoices/{id:guid}/submit", (
            Guid id,
            SalesInvoiceService service,
            CancellationToken ct) =>
            executeAsync(async () =>
                Results.Ok(await service.SubmitInvoiceAsync(id, ct))))
            .RequirePermission(SalesPermissions.InvoicesManage);

        group.MapPost("/invoices/{id:guid}/post", (
            Guid id,
            SalesInvoiceService service,
            HttpContext http,
            CancellationToken ct,
            [Microsoft.AspNetCore.Mvc.FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] PostSalesInvoiceRequest? request = null) =>
            executeAsync(async () =>
            {
                var idempotencyKey = http.Request.Headers["Idempotency-Key"].ToString();
                return Results.Ok(await service.PostInvoiceAsync(
                    id,
                    string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey,
                    request,
                    ct));
            }))
            .RequirePermission(SalesPermissions.InvoicesPost);

        group.MapPost("/invoices/{id:guid}/cancel", (
            Guid id,
            SalesInvoiceService service,
            CancellationToken ct) =>
            executeAsync(async () =>
                Results.Ok(await service.CancelInvoiceAsync(id, ct))))
            .RequirePermission(SalesPermissions.InvoicesManage);
    }
}
