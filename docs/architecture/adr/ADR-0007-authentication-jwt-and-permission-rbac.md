# ADR-0007: JWT Authentication & Fail-Closed Permission RBAC

- **Status**: Accepted
- **Date**: 2026-12-06

## Context
OpenFlow ERP requires stateless-friendly API authentication for the React SPA and fine-grained, module-scoped RBAC across 8 modules.

## Alternatives Considered
1. **Cookie-only ASP.NET Identity sessions**: Works for same-origin SPA, but less flexible for API integrations and diverges from `OpenERPBuilderKit`.
2. **Role-name checks (`[Authorize(Roles = "Admin")]`)**: Brittle when roles are customized by SMBs.
3. **Short-lived JWT (`HS256`) + Rotating Refresh Tokens + Permission-based RBAC (`IPermissionChecker`)**: Already implemented and battle-tested in `OpenERPBuilderKit`.

## Decision
Adopt `OpenERPBuilderKit`'s **JWT Bearer + Rotating Refresh Token + `SecurityStamp` + Fail-Closed `PermissionAuthorizationHandler`** model, with every endpoint requiring a `Permission:*` policy verified by `EndpointAuthorizationTests`.

## Consequences
- **Positive**: Reuses proven security primitives, supports customizable SMB roles, fails closed on missing permissions or weak signing keys.
- **Negative**: Requires `IUserAuthorizationCache` invalidation on role/permission updates (already wired in `IdentityModule`).
