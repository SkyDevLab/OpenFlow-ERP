using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Catalog.Application;
using OpenFlowErp.Modules.Catalog.Domain;

namespace OpenFlowErp.Modules.Catalog.Endpoints;

internal static class CatalogEndpoints
{
    public static void MapCatalogEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/catalog")
            .WithTags("Catalog")
            .RequireAuthorization();

        MapCategoryEndpoints(group);
        MapUnitEndpoints(group);
        MapProductEndpoints(group);
    }

    private static void MapCategoryEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/categories", async (
            CatalogService catalog,
            bool? isActive,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var (p, ps) = NormalizePaging(page, pageSize);
            return Results.Ok(await catalog.GetCategoriesAsync(isActive, p, ps, ct));
        })
        .RequirePermission(CatalogPermissions.CategoriesRead);

        group.MapGet("/categories/{id:guid}", async (
            Guid id,
            CatalogService catalog,
            CancellationToken ct) =>
        {
            var item = await catalog.GetCategoryByIdAsync(id, ct);
            return item is null ? Results.NotFound() : Results.Ok(item);
        })
        .RequirePermission(CatalogPermissions.CategoriesRead);

        group.MapPost("/categories", (
            CreateCategoryRequest request,
            CatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await catalog.CreateCategoryAsync(request, ct);
                return Results.Created($"/api/catalog/categories/{created.Id}", created);
            }))
            .RequirePermission(CatalogPermissions.CategoriesCreate);

        group.MapPut("/categories/{id:guid}", (
            Guid id,
            UpdateCategoryRequest request,
            CatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await catalog.UpdateCategoryAsync(id, request, ct))))
            .RequirePermission(CatalogPermissions.CategoriesUpdate);

        group.MapDelete("/categories/{id:guid}", (
            Guid id,
            CatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                await catalog.DeactivateCategoryAsync(id, ct);
                return Results.NoContent();
            }))
            .RequirePermission(CatalogPermissions.CategoriesDelete);
    }

    private static void MapUnitEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/units", async (
            CatalogService catalog,
            bool? isActive,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var (p, ps) = NormalizePaging(page, pageSize);
            return Results.Ok(await catalog.GetUnitsAsync(isActive, p, ps, ct));
        })
        .RequirePermission(CatalogPermissions.UnitsRead);

        group.MapGet("/units/{id:guid}", async (
            Guid id,
            CatalogService catalog,
            CancellationToken ct) =>
        {
            var item = await catalog.GetUnitByIdAsync(id, ct);
            return item is null ? Results.NotFound() : Results.Ok(item);
        })
        .RequirePermission(CatalogPermissions.UnitsRead);

        group.MapPost("/units", (
            CreateUnitOfMeasureRequest request,
            CatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await catalog.CreateUnitAsync(request, ct);
                return Results.Created($"/api/catalog/units/{created.Id}", created);
            }))
            .RequirePermission(CatalogPermissions.UnitsCreate);

        group.MapPut("/units/{id:guid}", (
            Guid id,
            UpdateUnitOfMeasureRequest request,
            CatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await catalog.UpdateUnitAsync(id, request, ct))))
            .RequirePermission(CatalogPermissions.UnitsUpdate);

        group.MapDelete("/units/{id:guid}", (
            Guid id,
            CatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                await catalog.DeactivateUnitAsync(id, ct);
                return Results.NoContent();
            }))
            .RequirePermission(CatalogPermissions.UnitsDelete);
    }

    private static void MapProductEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/products", async (
            CatalogService catalog,
            string? search,
            Guid? categoryId,
            bool? isActive,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
        {
            var (p, ps) = NormalizePaging(page, pageSize);
            return Results.Ok(await catalog.GetProductsAsync(search, categoryId, isActive, p, ps, ct));
        })
        .RequirePermission(CatalogPermissions.ProductsRead);

        group.MapGet("/products/{id:guid}", async (
            Guid id,
            CatalogService catalog,
            CancellationToken ct) =>
        {
            var item = await catalog.GetProductByIdAsync(id, ct);
            return item is null ? Results.NotFound() : Results.Ok(item);
        })
        .RequirePermission(CatalogPermissions.ProductsRead);

        group.MapPost("/products", (
            CreateProductRequest request,
            CatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await catalog.CreateProductAsync(request, ct);
                return Results.Created($"/api/catalog/products/{created.Id}", created);
            }))
            .RequirePermission(CatalogPermissions.ProductsCreate);

        group.MapPut("/products/{id:guid}", (
            Guid id,
            UpdateProductRequest request,
            CatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await catalog.UpdateProductAsync(id, request, ct))))
            .RequirePermission(CatalogPermissions.ProductsUpdate);

        group.MapDelete("/products/{id:guid}", (
            Guid id,
            CatalogService catalog,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                await catalog.DeactivateProductAsync(id, ct);
                return Results.NoContent();
            }))
            .RequirePermission(CatalogPermissions.ProductsDelete);
    }

    private static (int Page, int PageSize) NormalizePaging(int page, int pageSize) =>
        (page < 1 ? 1 : page, pageSize switch { < 1 => 20, > 200 => 200, _ => pageSize });

    private static async Task<IResult> ExecuteAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (CatalogDomainException ex)
        {
            var statusCode = ex.Kind switch
            {
                CatalogErrorKind.NotFound => StatusCodes.Status404NotFound,
                CatalogErrorKind.Conflict => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status400BadRequest
            };

            return Results.Problem(
                title: ex.Kind.ToString(),
                detail: ex.Message,
                statusCode: statusCode);
        }
    }
}
