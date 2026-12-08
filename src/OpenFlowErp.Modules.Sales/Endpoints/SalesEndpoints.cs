using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Sales.Application;
using OpenFlowErp.Modules.Sales.Domain;

namespace OpenFlowErp.Modules.Sales.Endpoints;

internal static class SalesEndpoints
{
    public static void MapSalesEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/sales")
            .WithTags("Sales")
            .RequireAuthorization();

        MapCustomerEndpoints(group);
        MapQuotationEndpoints(group);
        MapSalesOrderEndpoints(group);
        group.MapSalesInvoiceEndpoints(NormalizePaging, ExecuteAsync);
        group.MapCustomerPaymentEndpoints(NormalizePaging, ExecuteAsync);
    }

    private static void MapCustomerEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/customers", async (
            CustomerService service,
            string? search = null,
            bool? isActive = null,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var (p, ps) = NormalizePaging(page, pageSize);
            return Results.Ok(await service.GetCustomersAsync(search, isActive, p, ps, ct));
        })
        .RequirePermission(SalesPermissions.CustomersRead);

        group.MapGet("/customers/{id:guid}", async (
            Guid id,
            CustomerService service,
            CancellationToken ct) =>
        {
            var customer = await service.GetCustomerByIdAsync(id, ct);
            return customer is null ? Results.NotFound() : Results.Ok(customer);
        })
        .RequirePermission(SalesPermissions.CustomersRead);

        group.MapPost("/customers", (
            CreateCustomerRequest request,
            CustomerService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await service.CreateCustomerAsync(request, ct);
                return Results.Created($"/api/sales/customers/{created.Id}", created);
            }))
            .RequirePermission(SalesPermissions.CustomersManage);

        group.MapPut("/customers/{id:guid}", (
            Guid id,
            UpdateCustomerRequest request,
            CustomerService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
                Results.Ok(await service.UpdateCustomerAsync(id, request, ct))))
            .RequirePermission(SalesPermissions.CustomersManage);

        group.MapPost("/customers/{id:guid}/deactivate", (
            Guid id,
            CustomerService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                await service.DeactivateCustomerAsync(id, ct);
                return Results.NoContent();
            }))
            .RequirePermission(SalesPermissions.CustomersManage);

        group.MapPost("/customers/{id:guid}/activate", (
            Guid id,
            CustomerService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                await service.ActivateCustomerAsync(id, ct);
                return Results.NoContent();
            }))
            .RequirePermission(SalesPermissions.CustomersManage);
    }

    private static void MapQuotationEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/quotations", async (
            QuotationService service,
            Guid? customerId = null,
            QuotationStatus? status = null,
            string? search = null,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var (p, ps) = NormalizePaging(page, pageSize);
            return Results.Ok(await service.GetQuotationsAsync(customerId, status, search, p, ps, ct));
        })
        .RequirePermission(SalesPermissions.QuotationsRead);

        group.MapGet("/quotations/{id:guid}", async (
            Guid id,
            QuotationService service,
            CancellationToken ct) =>
        {
            var quotation = await service.GetQuotationByIdAsync(id, ct);
            return quotation is null ? Results.NotFound() : Results.Ok(quotation);
        })
        .RequirePermission(SalesPermissions.QuotationsRead);

        group.MapPost("/quotations", (
            CreateQuotationRequest request,
            QuotationService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await service.CreateQuotationAsync(request, ct);
                return Results.Created($"/api/sales/quotations/{created.Id}", created);
            }))
            .RequirePermission(SalesPermissions.QuotationsManage);

        group.MapPut("/quotations/{id:guid}", (
            Guid id,
            UpdateQuotationRequest request,
            QuotationService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
                Results.Ok(await service.UpdateQuotationAsync(id, request, ct))))
            .RequirePermission(SalesPermissions.QuotationsManage);

        group.MapPost("/quotations/{id:guid}/send", (
            Guid id,
            QuotationService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
                Results.Ok(await service.SendQuotationAsync(id, ct))))
            .RequirePermission(SalesPermissions.QuotationsManage);

        group.MapPost("/quotations/{id:guid}/cancel", (
            Guid id,
            QuotationService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
                Results.Ok(await service.CancelQuotationAsync(id, ct))))
            .RequirePermission(SalesPermissions.QuotationsManage);

        group.MapPost("/quotations/{id:guid}/convert", (
            Guid id,
            QuotationService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var order = await service.ConvertToSalesOrderAsync(id, ct);
                return Results.Created($"/api/sales/orders/{order.Id}", order);
            }))
            .RequirePermission(SalesPermissions.QuotationsConvert);
    }

    private static void MapSalesOrderEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/orders", async (
            SalesOrderService service,
            Guid? customerId = null,
            SalesOrderStatus? status = null,
            string? search = null,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var (p, ps) = NormalizePaging(page, pageSize);
            return Results.Ok(await service.GetSalesOrdersAsync(customerId, status, search, p, ps, ct));
        })
        .RequirePermission(SalesPermissions.OrdersRead);

        group.MapGet("/orders/{id:guid}", async (
            Guid id,
            SalesOrderService service,
            CancellationToken ct) =>
        {
            var order = await service.GetSalesOrderByIdAsync(id, ct);
            return order is null ? Results.NotFound() : Results.Ok(order);
        })
        .RequirePermission(SalesPermissions.OrdersRead);

        group.MapPost("/orders", (
            CreateSalesOrderRequest request,
            SalesOrderService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await service.CreateSalesOrderAsync(request, ct);
                return Results.Created($"/api/sales/orders/{created.Id}", created);
            }))
            .RequirePermission(SalesPermissions.OrdersManage);

        group.MapPut("/orders/{id:guid}", (
            Guid id,
            UpdateSalesOrderRequest request,
            SalesOrderService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
                Results.Ok(await service.UpdateSalesOrderAsync(id, request, ct))))
            .RequirePermission(SalesPermissions.OrdersManage);

        group.MapPost("/orders/{id:guid}/confirm", (
            Guid id,
            SalesOrderService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
                Results.Ok(await service.ConfirmSalesOrderAsync(id, ct))))
            .RequirePermission(SalesPermissions.OrdersManage);

        group.MapPost("/orders/{id:guid}/cancel", (
            Guid id,
            SalesOrderService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
                Results.Ok(await service.CancelSalesOrderAsync(id, ct))))
            .RequirePermission(SalesPermissions.OrdersManage);

        group.MapPost("/orders/{id:guid}/deliver", (
            Guid id,
            RecordDeliveryRequest request,
            SalesOrderService service,
            HttpContext http,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var headerKey = http.Request.Headers["Idempotency-Key"].ToString();
                if (!string.IsNullOrWhiteSpace(headerKey))
                {
                    request = request with { IdempotencyKey = headerKey };
                }

                return Results.Ok(await service.RecordDeliveryAsync(id, request, ct));
            }))
            .RequirePermission(SalesPermissions.OrdersDeliver);
    }

    private static (int Page, int PageSize) NormalizePaging(int page, int pageSize) =>
        (Math.Max(1, page), Math.Clamp(pageSize, 1, 200));

    private static async Task<IResult> ExecuteAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (SalesDomainException ex)
        {
            var statusCode = ex.Kind switch
            {
                SalesErrorKind.NotFound => StatusCodes.Status404NotFound,
                SalesErrorKind.Conflict => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status400BadRequest
            };

            return Results.Problem(
                detail: ex.Message,
                statusCode: statusCode,
                title: ex.Kind.ToString());
        }
    }
}
