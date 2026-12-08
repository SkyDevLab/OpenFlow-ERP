namespace OpenFlowErp.Core.Persistence;

/// <summary>
/// Coordinates a single PostgreSQL database connection and transaction across multiple module-owned DbContexts
/// within the same DI scope. Not a distributed (2PC) transaction coordinator.
/// </summary>
public interface IModuleTransactionCoordinator
{
    /// <summary>
    /// Gets whether a shared module transaction is currently active in the current scope.
    /// </summary>
    bool HasActiveTransaction { get; }

    /// <summary>
    /// Begins a new shared PostgreSQL transaction across participating module DbContexts in this scope.
    /// </summary>
    Task<IModuleTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes <paramref name="action"/> inside a shared PostgreSQL transaction, joining an active one if present.
    /// </summary>
    Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes <paramref name="action"/> inside a shared PostgreSQL transaction, joining an active one if present.
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Represents an active shared PostgreSQL transaction owned by <see cref="IModuleTransactionCoordinator"/>.
/// </summary>
public interface IModuleTransaction : IAsyncDisposable
{
    Guid TransactionId { get; }

    Task CommitAsync(CancellationToken cancellationToken = default);

    Task RollbackAsync(CancellationToken cancellationToken = default);
}
