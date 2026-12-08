using System.Security.Claims;

namespace OpenFlowErp.Infrastructure.Security;

/// <summary>
/// Evaluates whether the authenticated principal holds a required permission code.
/// Implemented by the Identity module; Infrastructure never depends on Identity internals.
/// </summary>
public interface IPermissionChecker
{
    Task<bool> HasPermissionAsync(
        ClaimsPrincipal user,
        string permissionCode,
        CancellationToken cancellationToken = default);
}
