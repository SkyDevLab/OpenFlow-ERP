using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Modules.Accounting.Domain;
using OpenFlowErp.Modules.Catalog.Domain;
using OpenFlowErp.Modules.Inventory.Domain;
using OpenFlowErp.Modules.Organization.Domain;
using OpenFlowErp.Modules.Purchasing.Domain;
using OpenFlowErp.Modules.Sales.Domain;

namespace OpenFlowErp.Api.Infrastructure;

/// <summary>
/// Global exception handler that logs unhandled exceptions and returns RFC 7807 ProblemDetails.
/// Also translates cross-module domain and concurrency exceptions into proper HTTP 4xx responses.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionHandler(
        ILogger<GlobalExceptionHandler> logger,
        IHostEnvironment environment)
    {
        _logger = logger;
        _environment = environment;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var mapped = MapKnownException(exception);
        if (mapped is not null)
        {
            var (statusCode, title, detail) = mapped.Value;
            _logger.LogWarning(
                exception,
                "Domain or concurrency exception ({StatusCode}) while processing {Method} {Path}: {Detail}",
                statusCode,
                httpContext.Request.Method,
                httpContext.Request.Path,
                detail);

            var domainProblem = new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = detail,
                Instance = httpContext.Request.Path
            };
            domainProblem.Extensions["traceId"] = httpContext.TraceIdentifier;

            httpContext.Response.StatusCode = statusCode;
            await httpContext.Response.WriteAsJsonAsync(domainProblem, cancellationToken);
            return true;
        }

        _logger.LogError(
            exception,
            "Unhandled exception occurred while processing {Method} {Path}",
            httpContext.Request.Method,
            httpContext.Request.Path);

        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "An unexpected error occurred.",
            Detail = _environment.IsDevelopment() ? exception.Message : null,
            Instance = httpContext.Request.Path
        };

        problemDetails.Extensions["traceId"] = httpContext.TraceIdentifier;

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);

        return true;
    }

    private static (int StatusCode, string Title, string Detail)? MapKnownException(Exception exception) =>
        exception switch
        {
            AccountingDomainException ex => (
                ex.Kind switch
                {
                    AccountingErrorKind.NotFound => StatusCodes.Status404NotFound,
                    AccountingErrorKind.Conflict => StatusCodes.Status409Conflict,
                    _ => StatusCodes.Status400BadRequest
                },
                ex.Kind.ToString(),
                ex.Message),
            InventoryDomainException ex => (
                ex.Kind switch
                {
                    InventoryErrorKind.NotFound => StatusCodes.Status404NotFound,
                    InventoryErrorKind.Conflict => StatusCodes.Status409Conflict,
                    InventoryErrorKind.InsufficientStock => StatusCodes.Status422UnprocessableEntity,
                    _ => StatusCodes.Status400BadRequest
                },
                ex.Kind.ToString(),
                ex.Message),
            CatalogDomainException ex => (
                ex.Kind switch
                {
                    CatalogErrorKind.NotFound => StatusCodes.Status404NotFound,
                    CatalogErrorKind.Conflict => StatusCodes.Status409Conflict,
                    _ => StatusCodes.Status400BadRequest
                },
                ex.Kind.ToString(),
                ex.Message),
            OrganizationDomainException ex => (
                ex.Kind switch
                {
                    OrganizationErrorKind.NotFound => StatusCodes.Status404NotFound,
                    OrganizationErrorKind.Conflict => StatusCodes.Status409Conflict,
                    _ => StatusCodes.Status400BadRequest
                },
                ex.Kind.ToString(),
                ex.Message),
            PurchasingDomainException ex => (
                ex.Kind switch
                {
                    PurchasingErrorKind.NotFound => StatusCodes.Status404NotFound,
                    PurchasingErrorKind.Conflict => StatusCodes.Status409Conflict,
                    _ => StatusCodes.Status400BadRequest
                },
                ex.Kind.ToString(),
                ex.Message),
            SalesDomainException ex => (
                ex.Kind switch
                {
                    SalesErrorKind.NotFound => StatusCodes.Status404NotFound,
                    SalesErrorKind.Conflict => StatusCodes.Status409Conflict,
                    _ => StatusCodes.Status400BadRequest
                },
                ex.Kind.ToString(),
                ex.Message),
            DbUpdateConcurrencyException => (
                StatusCodes.Status409Conflict,
                "ConcurrencyConflict",
                "The record was modified concurrently. Please refresh and retry."),
            _ => null
        };
}
