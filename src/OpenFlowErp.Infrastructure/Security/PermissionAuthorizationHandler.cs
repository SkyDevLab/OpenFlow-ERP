using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace OpenFlowErp.Infrastructure.Security;

/// <summary>
/// Evaluates <see cref="PermissionAuthorizationRequirement"/> via <see cref="IPermissionChecker"/>.
/// Fails closed if the user is unauthenticated, no checker is registered, or the permission is missing.
/// </summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionAuthorizationRequirement>
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PermissionAuthorizationHandler(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionAuthorizationRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var checker = scope.ServiceProvider.GetService<IPermissionChecker>();
        if (checker is null)
        {
            context.Fail(new AuthorizationFailureReason(this, "No IPermissionChecker implementation is registered."));
            return;
        }

        var cancellationToken = context.Resource is HttpContext httpContext
            ? httpContext.RequestAborted
            : CancellationToken.None;

        var granted = await checker.HasPermissionAsync(context.User, requirement.Permission, cancellationToken);
        if (granted)
        {
            context.Succeed(requirement);
        }
        else
        {
            context.Fail(new AuthorizationFailureReason(this, $"Missing required permission '{requirement.Permission}'."));
        }
    }
}
