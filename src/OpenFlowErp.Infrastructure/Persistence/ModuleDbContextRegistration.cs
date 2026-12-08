namespace OpenFlowErp.Infrastructure.Persistence;

/// <summary>
/// Describes a module-owned DbContext registered in the container. Used by the migrator and readiness check
/// to operate on every module database without knowing module types.
/// </summary>
/// <param name="Schema">Module schema (PostgreSQL) or table prefix (SQLite).</param>
/// <param name="ContextType">Module context service type; resolves to the provider-specific context from DI.</param>
public sealed record ModuleDbContextRegistration(string Schema, Type ContextType);
