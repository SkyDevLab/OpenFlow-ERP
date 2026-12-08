using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using OpenFlowErp.Core.Persistence;

namespace OpenFlowErp.Infrastructure.Persistence;

internal sealed class ModuleTransactionCoordinator : IModuleTransactionCoordinator, IDisposable, IAsyncDisposable
{
    private readonly DatabaseOptions _options;
    private readonly List<WeakReference<ModuleDbContext>> _enlistedContexts = [];
    private NpgsqlConnection? _connection;
    private NpgsqlTransaction? _currentTransaction;
    private bool _disposed;

    public ModuleTransactionCoordinator(IOptions<DatabaseOptions> options)
    {
        _options = options.Value;
    }

    public bool HasActiveTransaction => _currentTransaction is not null;

    internal DbTransaction? CurrentTransaction => _currentTransaction;

    internal NpgsqlConnection GetOrCreateConnection()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_options.Provider != DatabaseProvider.PostgreSQL)
        {
            throw new NotSupportedException(
                $"Shared module connections are only supported for PostgreSQL, not '{_options.Provider}'.");
        }

        _connection ??= new NpgsqlConnection(_options.ConnectionString);
        return _connection;
    }

    internal void RegisterContext(ModuleDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        PruneDisposedContexts();

        if (!_enlistedContexts.Any(r => r.TryGetTarget(out var target) && ReferenceEquals(target, context)))
        {
            _enlistedContexts.Add(new WeakReference<ModuleDbContext>(context));
        }

        if (_currentTransaction is not null && context.Database.CurrentTransaction is null)
        {
            context.Database.UseTransaction(_currentTransaction);
        }
    }

    public async Task<IModuleTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_options.Provider != DatabaseProvider.PostgreSQL)
        {
            throw new NotSupportedException(
                $"Shared module transactions require PostgreSQL; configured provider is '{_options.Provider}'.");
        }

        if (_currentTransaction is not null)
        {
            throw new InvalidOperationException(
                "A shared module transaction is already active in this scope. Use ExecuteInTransactionAsync to join an ambient transaction.");
        }

        var connection = GetOrCreateConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        var transaction = await connection.BeginTransactionAsync(cancellationToken);
        _currentTransaction = transaction;

        try
        {
            foreach (var context in GetLiveContexts())
            {
                if (context.Database.CurrentTransaction is null)
                {
                    await context.Database.UseTransactionAsync(transaction, cancellationToken);
                }
            }
        }
        catch
        {
            _currentTransaction = null;
            await transaction.DisposeAsync();
            throw;
        }

        return new SharedModuleTransaction(this, transaction);
    }

    public async Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (HasActiveTransaction)
        {
            await action(cancellationToken);
            return;
        }

        await using var transaction = await BeginTransactionAsync(cancellationToken);
        try
        {
            await action(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (HasActiveTransaction)
        {
            return await action(cancellationToken);
        }

        await using var transaction = await BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await action(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private async Task ClearTransactionAsync(NpgsqlTransaction transaction)
    {
        if (ReferenceEquals(_currentTransaction, transaction))
        {
            _currentTransaction = null;

            foreach (var context in GetLiveContexts())
            {
                try
                {
                    if (context.Database.CurrentTransaction is not null)
                    {
                        await context.Database.UseTransactionAsync(null);
                    }
                }
                catch (ObjectDisposedException)
                {
                    // Context was disposed before transaction completion; ignore safely.
                }
            }
        }
    }

    private List<ModuleDbContext> GetLiveContexts()
    {
        var live = new List<ModuleDbContext>(_enlistedContexts.Count);
        for (var i = _enlistedContexts.Count - 1; i >= 0; i--)
        {
            if (_enlistedContexts[i].TryGetTarget(out var context))
            {
                live.Add(context);
            }
            else
            {
                _enlistedContexts.RemoveAt(i);
            }
        }

        live.Reverse();
        return live;
    }

    private void PruneDisposedContexts()
    {
        _enlistedContexts.RemoveAll(r => !r.TryGetTarget(out _));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _currentTransaction?.Dispose();
        _currentTransaction = null;
        _connection?.Dispose();
        _connection = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_currentTransaction is not null)
        {
            await _currentTransaction.DisposeAsync();
            _currentTransaction = null;
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
    }

    private sealed class SharedModuleTransaction : IModuleTransaction
    {
        private readonly ModuleTransactionCoordinator _coordinator;
        private readonly NpgsqlTransaction _transaction;
        private bool _completed;
        private bool _disposed;

        public SharedModuleTransaction(ModuleTransactionCoordinator coordinator, NpgsqlTransaction transaction)
        {
            _coordinator = coordinator;
            _transaction = transaction;
        }

        public Guid TransactionId { get; } = Guid.NewGuid();

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_completed)
            {
                throw new InvalidOperationException("This shared module transaction has already been completed.");
            }

            await _transaction.CommitAsync(cancellationToken);
            _completed = true;
            await _coordinator.ClearTransactionAsync(_transaction);
        }

        public async Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_completed)
            {
                return;
            }

            await _transaction.RollbackAsync(cancellationToken);
            _completed = true;
            await _coordinator.ClearTransactionAsync(_transaction);
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (!_completed)
            {
                try
                {
                    await _transaction.RollbackAsync();
                }
                catch
                {
                    // Best-effort rollback on dispose if not already completed.
                }
            }

            await _coordinator.ClearTransactionAsync(_transaction);
            await _transaction.DisposeAsync();
        }
    }
}
