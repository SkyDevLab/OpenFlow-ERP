using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Accounting.Application;
using OpenFlowErp.Modules.Accounting.Domain;

namespace OpenFlowErp.Modules.Accounting.Endpoints;

internal static class FinancialReportingEndpoints
{
    public static void MapFinancialReportingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/accounting/reports")
            .WithTags("Accounting")
            .RequireAuthorization();

        group.MapGet("/general-ledger", (
            FinancialReportingService service,
            Guid? accountId = null,
            DateOnly? fromDate = null,
            DateOnly? toDate = null,
            Guid? fiscalPeriodId = null,
            int page = 1,
            int pageSize = 50,
            CancellationToken ct = default) =>
            ExecuteAsync(async () =>
            {
                var normalizedPage = Math.Max(1, page);
                var normalizedSize = Math.Clamp(pageSize, 1, 200);
                var report = await service.GetGeneralLedgerAsync(
                    accountId, fromDate, toDate, fiscalPeriodId, normalizedPage, normalizedSize, ct);
                return Results.Ok(report);
            }))
            .RequirePermission(AccountingPermissions.JournalsRead);

        group.MapGet("/trial-balance", (
            FinancialReportingService service,
            DateOnly? fromDate = null,
            DateOnly? toDate = null,
            Guid? fiscalPeriodId = null,
            bool includeZeroBalances = false,
            CancellationToken ct = default) =>
            ExecuteAsync(async () =>
            {
                var report = await service.GetTrialBalanceAsync(
                    fromDate, toDate, fiscalPeriodId, includeZeroBalances, ct);
                return Results.Ok(report);
            }))
            .RequirePermission(AccountingPermissions.AccountsRead);
    }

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
