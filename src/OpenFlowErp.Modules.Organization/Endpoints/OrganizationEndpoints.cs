using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Organization.Application;
using OpenFlowErp.Modules.Organization.Domain;

namespace OpenFlowErp.Modules.Organization.Endpoints;

internal static class OrganizationEndpoints
{
    public static void MapOrganizationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/organization")
            .WithTags("Organization")
            .RequireAuthorization();

        MapCompanyEndpoints(group);
        MapFiscalCalendarEndpoints(group);
        MapNumberSequenceEndpoints(group);
    }

    private static void MapCompanyEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/profile", async (OrganizationCompanyService service, CancellationToken ct) =>
        {
            var profile = await service.GetProfileAsync(ct);
            return profile is null ? Results.NotFound() : Results.Ok(profile);
        })
        .RequirePermission(OrganizationPermissions.CompanyRead);

        group.MapPut("/profile", (
            UpsertCompanyProfileRequest request,
            OrganizationCompanyService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.UpsertProfileAsync(request, ct))))
            .RequirePermission(OrganizationPermissions.CompanyManage);

        group.MapGet("/settings", async (OrganizationCompanyService service, CancellationToken ct) =>
        {
            var settings = await service.GetSettingsAsync(ct);
            return settings is null ? Results.NotFound() : Results.Ok(settings);
        })
        .RequirePermission(OrganizationPermissions.CompanyRead);

        group.MapPut("/settings", (
            UpsertCompanySettingsRequest request,
            OrganizationCompanyService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.UpsertSettingsAsync(request, ct))))
            .RequirePermission(OrganizationPermissions.CompanyManage);
    }

    private static void MapFiscalCalendarEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/fiscal-years", async (FiscalCalendarService service, CancellationToken ct) =>
            Results.Ok(await service.GetFiscalYearsAsync(ct)))
            .RequirePermission(OrganizationPermissions.FiscalCalendarRead);

        group.MapGet("/fiscal-years/{id:guid}", async (Guid id, FiscalCalendarService service, CancellationToken ct) =>
        {
            var year = await service.GetFiscalYearByIdAsync(id, ct);
            return year is null ? Results.NotFound() : Results.Ok(year);
        })
        .RequirePermission(OrganizationPermissions.FiscalCalendarRead);

        group.MapPost("/fiscal-years", (
            CreateFiscalYearRequest request,
            FiscalCalendarService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await service.CreateFiscalYearAsync(request, ct);
                return Results.Created($"/api/organization/fiscal-years/{created.Id}", created);
            }))
            .RequirePermission(OrganizationPermissions.FiscalCalendarManage);

        group.MapPost("/fiscal-years/{id:guid}/close", (
            Guid id,
            FiscalCalendarService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.CloseFiscalYearAsync(id, ct))))
            .RequirePermission(OrganizationPermissions.FiscalCalendarManage);

        group.MapGet("/fiscal-periods/by-date", async (
            DateOnly date,
            FiscalCalendarService service,
            CancellationToken ct) =>
        {
            var period = await service.GetPeriodForDateAsync(date, ct);
            return period is null ? Results.NotFound() : Results.Ok(period);
        })
        .RequirePermission(OrganizationPermissions.FiscalCalendarRead);

        group.MapPost("/fiscal-periods/{id:guid}/soft-close", (
            Guid id,
            FiscalCalendarService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.SoftClosePeriodAsync(id, ct))))
            .RequirePermission(OrganizationPermissions.FiscalCalendarManage);

        group.MapPost("/fiscal-periods/{id:guid}/hard-close", (
            Guid id,
            FiscalCalendarService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.HardClosePeriodAsync(id, ct))))
            .RequirePermission(OrganizationPermissions.FiscalCalendarManage);

        group.MapPost("/fiscal-periods/{id:guid}/reopen", (
            Guid id,
            FiscalCalendarService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.ReopenPeriodAsync(id, ct))))
            .RequirePermission(OrganizationPermissions.FiscalCalendarManage);
    }

    private static void MapNumberSequenceEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/number-sequences", async (NumberSequenceService service, CancellationToken ct) =>
            Results.Ok(await service.GetSequencesAsync(ct)))
            .RequirePermission(OrganizationPermissions.SequencesRead);

        group.MapPost("/number-sequences", (
            CreateNumberSequenceRequest request,
            NumberSequenceService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await service.CreateSequenceAsync(request, ct);
                return Results.Created($"/api/organization/number-sequences/{created.DocumentType}", created);
            }))
            .RequirePermission(OrganizationPermissions.SequencesManage);

        group.MapPut("/number-sequences/{documentType}", (
            string documentType,
            UpdateNumberSequenceRequest request,
            NumberSequenceService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
                Results.Ok(await service.UpdateSequenceAsync(documentType, request, ct))))
            .RequirePermission(OrganizationPermissions.SequencesManage);

        group.MapPost("/number-sequences/{documentType}/allocate", (
            string documentType,
            AllocateNumberRequest? request,
            NumberSequenceService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
                Results.Ok(await service.AllocateNextAsync(documentType, request?.DocumentDate, ct))))
            .RequirePermission(OrganizationPermissions.SequencesAllocate);
    }

    private static async Task<IResult> ExecuteAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (OrganizationDomainException ex)
        {
            var statusCode = ex.Kind switch
            {
                OrganizationErrorKind.NotFound => StatusCodes.Status404NotFound,
                OrganizationErrorKind.Conflict => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status400BadRequest
            };

            return Results.Problem(
                title: ex.Kind.ToString(),
                detail: ex.Message,
                statusCode: statusCode);
        }
    }
}
