using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Accounting.Application;
using OpenFlowErp.Modules.Accounting.Domain;

namespace OpenFlowErp.Modules.Accounting.Endpoints;

internal static class AccountingEndpoints
{
    public static void MapAccountingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/accounting")
            .WithTags("Accounting")
            .RequireAuthorization();

        MapAccountEndpoints(group);
        MapJournalEndpoints(group);
    }

    private static void MapAccountEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/accounts", (
            AccountService service,
            string? search = null,
            string? type = null,
            bool? isActive = null,
            int page = 1,
            int pageSize = 50,
            CancellationToken ct = default) =>
            ExecuteAsync(async () =>
            {
                var (p, ps) = NormalizePaging(page, pageSize);
                return Results.Ok(await service.GetAccountsAsync(search, type, isActive, p, ps, ct));
            }))
            .RequirePermission(AccountingPermissions.AccountsRead);

        group.MapGet("/accounts/tree", async (AccountService service, CancellationToken ct) =>
                Results.Ok(await service.GetTreeAsync(ct)))
            .RequirePermission(AccountingPermissions.AccountsRead);

        group.MapGet("/accounts/{id:guid}", async (Guid id, AccountService service, CancellationToken ct) =>
            {
                var account = await service.GetAccountByIdAsync(id, ct);
                return account is null ? Results.NotFound() : Results.Ok(account);
            })
            .RequirePermission(AccountingPermissions.AccountsRead);

        group.MapPost("/accounts", (CreateAccountRequest request, AccountService service, CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await service.CreateAccountAsync(request, ct);
                return Results.Created($"/api/accounting/accounts/{created.Id}", created);
            }))
            .RequirePermission(AccountingPermissions.AccountsManage);

        group.MapPut("/accounts/{id:guid}", (
            Guid id,
            UpdateAccountRequest request,
            AccountService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.UpdateAccountAsync(id, request, ct))))
            .RequirePermission(AccountingPermissions.AccountsManage);

        group.MapPost("/accounts/{id:guid}/activate", (Guid id, AccountService service, CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                await service.SetActiveAsync(id, true, ct);
                return Results.NoContent();
            }))
            .RequirePermission(AccountingPermissions.AccountsManage);

        group.MapPost("/accounts/{id:guid}/deactivate", (Guid id, AccountService service, CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                await service.SetActiveAsync(id, false, ct);
                return Results.NoContent();
            }))
            .RequirePermission(AccountingPermissions.AccountsManage);
    }

    private static void MapJournalEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/journals", (
            JournalService service,
            string? search = null,
            string? status = null,
            DateOnly? fromDate = null,
            DateOnly? toDate = null,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default) =>
            ExecuteAsync(async () =>
            {
                var (p, ps) = NormalizePaging(page, pageSize);
                return Results.Ok(await service.GetJournalsAsync(search, status, fromDate, toDate, p, ps, ct));
            }))
            .RequirePermission(AccountingPermissions.JournalsRead);

        group.MapGet("/journals/{id:guid}", async (Guid id, JournalService service, CancellationToken ct) =>
            {
                var journal = await service.GetJournalByIdAsync(id, ct);
                return journal is null ? Results.NotFound() : Results.Ok(journal);
            })
            .RequirePermission(AccountingPermissions.JournalsRead);

        group.MapPost("/journals", (SaveJournalRequest request, JournalService service, CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var created = await service.CreateJournalAsync(request, ct);
                return Results.Created($"/api/accounting/journals/{created.Id}", created);
            }))
            .RequirePermission(AccountingPermissions.JournalsManage);

        group.MapPut("/journals/{id:guid}", (
            Guid id,
            SaveJournalRequest request,
            JournalService service,
            CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.UpdateJournalAsync(id, request, ct))))
            .RequirePermission(AccountingPermissions.JournalsManage);

        group.MapDelete("/journals/{id:guid}", (Guid id, JournalService service, CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                await service.DeleteJournalAsync(id, ct);
                return Results.NoContent();
            }))
            .RequirePermission(AccountingPermissions.JournalsManage);

        group.MapPost("/journals/{id:guid}/submit", (Guid id, JournalService service, CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.SubmitAsync(id, ct))))
            .RequirePermission(AccountingPermissions.JournalsPost);

        group.MapPost("/journals/{id:guid}/revert-to-draft", (Guid id, JournalService service, CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.RevertToDraftAsync(id, ct))))
            .RequirePermission(AccountingPermissions.JournalsPost);

        group.MapPost("/journals/{id:guid}/post", (Guid id, JournalService service, CancellationToken ct) =>
            ExecuteAsync(async () => Results.Ok(await service.PostAsync(id, ct))))
            .RequirePermission(AccountingPermissions.JournalsPost);

        group.MapPost("/journals/{id:guid}/reverse", (
            Guid id,
            ReverseJournalRequest? request,
            JournalService service,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var reversal = await service.ReverseAsync(id, request ?? new ReverseJournalRequest(null, null), ct);
                return Results.Ok(reversal);
            }))
            .RequirePermission(AccountingPermissions.JournalsReverse);
    }

    private static (int Page, int PageSize) NormalizePaging(int page, int pageSize) =>
        (Math.Max(1, page), Math.Clamp(pageSize, 1, 200));

    private static async Task<IResult> ExecuteAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (AccountingDomainException ex)
        {
            var statusCode = ex.Kind switch
            {
                AccountingErrorKind.NotFound => StatusCodes.Status404NotFound,
                AccountingErrorKind.Conflict => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status400BadRequest
            };

            return Results.Problem(detail: ex.Message, statusCode: statusCode, title: ex.Kind.ToString());
        }
    }
}
