# ADR-0002: OpenERPBuilderKit Foundation & Template Strategy

- **Status**: Accepted
- **Date**: 2026-12-06

## Context
`OpenERPBuilderKit` is an MIT-licensed .NET 10 modular monolith template package (`OpenERPBuilderKit.Templates`) providing `Core`, `Infrastructure`, `Identity`, `Inventory` (including `Product`/`ProductCategory`/`UnitOfMeasure`), `Api`, React+TS frontend shell, and architecture/integration tests.

## Alternatives Considered
1. **Build from scratch**: Duplicates solved infrastructure (`ModuleDbContext`, `PermissionAuthorizationHandler`, `JwtTokenService`, `DependencyRulesTests`).
2. **Hard-depend on `OpenERPBuilderKit` as an external NuGet runtime dependency**: `OpenERPBuilderKit` is distributed as a `dotnet new` project template, not a versioned runtime framework package.
3. **Instantiate via `dotnet new openerp` and evolve independently**: Bootstrap Phase 1 from the template, rename to `OpenFlowErp.*`, extract `Catalog` from `Inventory`, and maintain MIT licensing with proper attribution.

## Decision
Instantiate the Phase 1 solution from `OpenERPBuilderKit` (`dotnet new openerp`), retain its `Core`, `Infrastructure`, `Identity`, `Inventory` stock ledger, architecture tests, and React shell, and evolve OpenFlow ERP independently—extracting `Catalog` from `Inventory` in Sprint 1.

## Consequences
- **Positive**: Eliminates weeks of boilerplate while preserving proven `.NET 10` / `EF Core 10` / `PostgreSQL` patterns.
- **Negative**: Upstream improvements to `OpenERPBuilderKit` will not arrive automatically via NuGet; they must be cherry-picked if desired.
