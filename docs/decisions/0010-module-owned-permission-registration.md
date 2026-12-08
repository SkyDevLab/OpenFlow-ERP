# ADR-0010: Module-Owned Permission Registration and Authorization

- **Status:** Accepted (Architecture Baseline — Implementation in Phase 4.2/4.3)
- **Date:** 2026-12-05

## Context

In the OpenFlowErp modular monolith, business modules (Inventory, and future Sales, Purchasing, and CRM) must enforce fine-grained authorization without depending on `OpenFlowErp.Modules.Identity` internals or introducing circular dependencies.

## Decision

1. **Module-Owned Permission Definitions (`Core`)**:
   - `OpenFlowErp.Core` defines immutable `PermissionDefinition` (`Code`, `ModuleName`, `DisplayName`, `Description`) and `IPermissionProvider`.
   - Permission codes follow `module.resource.action` (lowercase) and must be prefixed with their declaring `ModuleName.` (ownership enforcement). Duplicate codes across or within providers fail fast at startup/validation.
2. **Decoupled Authorization Infrastructure (`Infrastructure`)**:
   - `OpenFlowErp.Infrastructure` defines `IPermissionChecker`, `PermissionAuthorizationPolicyProvider` (handling `Permission:<code>` policies), `PermissionAuthorizationHandler`, and `RouteHandlerBuilder.RequirePermission(string permission)`.
   - Unknown or malformed policies and missing `IPermissionChecker` registrations **fail closed** (deny access).
   - Business modules reference only `Core` and `Infrastructure`—never `Identity`.
3. **Permission-Based Authorization (No Hardcoded Role Checks)**:
   - Endpoints and services authorize against permissions (`inventory.products.read`, `inventory.stock.issue`), never hardcoded role names like `"Admin"`.
4. **Permission Synchronization & Obsolete Cleanup (Phase 4.2/4.3)**:
   - During `IdentityModule.InitializeAsync`, `Identity` will synchronize all registered `IPermissionProvider` definitions into `identity.permissions`:
     - **New codes:** Inserted.
     - **Changed `DisplayName`/`Description`:** Updated in place.
     - **Removed codes:** Marked obsolete/inactive (or removed only when unreferenced) rather than silently breaking historical role assignments or audit trails; exact cleanup policy is governed by `Identity` synchronization.

## Consequences

### Positive
- Zero circular dependencies between `Identity` and business modules.
- Modules can be added or removed independently without modifying `Identity` internals.
- Fail-closed dynamic policies prevent accidental open endpoints.

### Negative / Risks
- Permission code renames require explicit migration or obsolete-permission handling so existing roles do not lose intended access unexpectedly.
