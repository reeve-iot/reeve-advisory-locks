using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace Reeve.EntityFrameworkCore.AdvisoryLocks;

/// <summary>Session-scoped advisory locks, for leader election and start-up steps that outlive a transaction: held by one open connection until unlocked or the session ends.</summary>
/// <remarks>A pooled connection is only returned to the pool on close, so it keeps the lock; use an unpooled one. After a cancelled or failed lock call the hold is unknown.
/// The lock is reentrant per server session, not per caller: every caller that issues commands on the same session already holds it,
/// so a connection must not be shared between owners. Npgsql 11, which this package needs, has no multiplexing, so a connection is one session.
/// Taking a lock on a hot standby is refused unless <see cref="AdvisoryLockOptions.RequirePrimary"/> is turned off.</remarks>
public static class AdvisorySessionLock
{
    /// <summary>Takes the lock, waiting while another session holds a conflicting one, until the command timeout (null: ambient, infinite: none) or any other end of a statement.</summary>
    public static async Task LockAsync(
        NpgsqlConnection connection,
        AdvisoryLockKey key,
        AdvisoryLockMode mode = AdvisoryLockMode.Exclusive,
        TimeSpan? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        using var command = await PrepareAcquireAsync(
            connection, key, AdvisoryLockSql.Operation.SessionLock, mode, AdvisoryLockSql.CommandTimeoutSeconds(commandTimeout), cancellationToken).ConfigureAwait(false);
        await AdvisoryLockActivity.LockAsync(command, key, mode, session: true, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc cref="LockAsync(NpgsqlConnection, AdvisoryLockKey, AdvisoryLockMode, TimeSpan?, CancellationToken)"/>
    /// <remarks>The context's connection must already be open, as EF otherwise closes it after each operation and the server ends the session.
    /// It is refused while the context has a transaction: EF may have opened the connection for that transaction and then closes it at its end, dropping the lock;
    /// take the lock before beginning the transaction.</remarks>
    public static async Task LockAsync(
        DatabaseFacade database,
        AdvisoryLockKey key,
        AdvisoryLockMode mode = AdvisoryLockMode.Exclusive,
        TimeSpan? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        using var command = await PrepareAcquireAsync(database, key, AdvisoryLockSql.Operation.SessionLock, mode, commandTimeout, cancellationToken).ConfigureAwait(false);
        await AdvisoryLockActivity.LockAsync(command, key, mode, session: true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Takes the lock when it is free right now and answers <see langword="false"/> when it is not; never waits.</summary>
    public static async Task<bool> TryLockAsync(
        NpgsqlConnection connection,
        AdvisoryLockKey key,
        AdvisoryLockMode mode = AdvisoryLockMode.Exclusive,
        TimeSpan? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        using var command = await PrepareAcquireAsync(
            connection, key, AdvisoryLockSql.Operation.TrySessionLock, mode, AdvisoryLockSql.CommandTimeoutSeconds(commandTimeout), cancellationToken).ConfigureAwait(false);
        return await AdvisoryLockActivity.TryAsync(command, key, mode, session: true, timeout: null, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc cref="TryLockAsync(NpgsqlConnection, AdvisoryLockKey, AdvisoryLockMode, TimeSpan?, CancellationToken)"/>
    /// <remarks>The context's connection must already be open, as EF otherwise closes it after each operation and the server ends the session.
    /// It is refused while the context has a transaction: EF may have opened the connection for that transaction and then closes it at its end, dropping the lock;
    /// take the lock before beginning the transaction.</remarks>
    public static async Task<bool> TryLockAsync(
        DatabaseFacade database,
        AdvisoryLockKey key,
        AdvisoryLockMode mode = AdvisoryLockMode.Exclusive,
        TimeSpan? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        using var command = await PrepareAcquireAsync(database, key, AdvisoryLockSql.Operation.TrySessionLock, mode, commandTimeout, cancellationToken).ConfigureAwait(false);
        return await AdvisoryLockActivity.TryAsync(command, key, mode, session: true, timeout: null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Releases one hold of the lock; answers <see langword="false"/> when this session did not hold it.</summary>
    public static async Task<bool> UnlockAsync(
        NpgsqlConnection connection,
        AdvisoryLockKey key,
        AdvisoryLockMode mode = AdvisoryLockMode.Exclusive,
        TimeSpan? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        using var command = Prepare(connection, key, AdvisoryLockSql.Operation.SessionUnlock, mode, AdvisoryLockSql.CommandTimeoutSeconds(commandTimeout));
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
    }

    /// <inheritdoc cref="UnlockAsync(NpgsqlConnection, AdvisoryLockKey, AdvisoryLockMode, TimeSpan?, CancellationToken)"/>
    /// <remarks>The context's connection must already be open, as EF otherwise closes it after each operation and the server ends the session.</remarks>
    public static async Task<bool> UnlockAsync(
        DatabaseFacade database,
        AdvisoryLockKey key,
        AdvisoryLockMode mode = AdvisoryLockMode.Exclusive,
        TimeSpan? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        using var command = Prepare(database, key, AdvisoryLockSql.Operation.SessionUnlock, mode, commandTimeout);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
    }

    /// <summary>Whether this connection's session holds the lock in this mode; a transaction lock on the same key answers true too.</summary>
    public static async Task<bool> IsHeldAsync(
        NpgsqlConnection connection,
        AdvisoryLockKey key,
        AdvisoryLockMode mode = AdvisoryLockMode.Exclusive,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(key);
        AdvisoryLockSql.RequireOpen(connection);
        using var command = AdvisoryLockSql.HeldCommand(connection, mode, key);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
    }

    /// <inheritdoc cref="IsHeldAsync(NpgsqlConnection, AdvisoryLockKey, AdvisoryLockMode, CancellationToken)"/>
    /// <remarks>The context's connection must already be open, as EF otherwise closes it after each operation and the server ends the session.</remarks>
    public static Task<bool> IsHeldAsync(
        DatabaseFacade database,
        AdvisoryLockKey key,
        AdvisoryLockMode mode = AdvisoryLockMode.Exclusive,
        CancellationToken cancellationToken = default) =>
        IsHeldAsync(OpenConnection(database), key, mode, cancellationToken);

    private static async Task<NpgsqlCommand> PrepareAcquireAsync(
        NpgsqlConnection connection, AdvisoryLockKey key, AdvisoryLockSql.Operation operation, AdvisoryLockMode mode, int? commandTimeout, CancellationToken cancellationToken)
    {
        var command = Prepare(connection, key, operation, mode, commandTimeout);
        return await RequirePrimaryAsync(command, connection, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<NpgsqlCommand> PrepareAcquireAsync(
        DatabaseFacade database, AdvisoryLockKey key, AdvisoryLockSql.Operation operation, AdvisoryLockMode mode, TimeSpan? commandTimeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        AdvisoryLockSql.CommandTimeoutSeconds(commandTimeout);
        ArgumentNullException.ThrowIfNull(database);
        if (database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "A session advisory lock taken through the context while it has a transaction can be dropped when the transaction ends, " +
                "as EF closes a connection it opened for the transaction; take the lock before beginning the transaction, on a connection opened with OpenConnectionAsync.");
        }

        var command = Prepare(database, key, operation, mode, commandTimeout);
        return await RequirePrimaryAsync(command, command.Connection!, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<NpgsqlCommand> RequirePrimaryAsync(NpgsqlCommand command, NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            await AdvisoryLockPrimaryCheck.RequirePrimaryAsync(connection, null, cancellationToken).ConfigureAwait(false);
            return command;
        }
        catch
        {
            await command.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static NpgsqlCommand Prepare(
        NpgsqlConnection connection, AdvisoryLockKey key, AdvisoryLockSql.Operation operation, AdvisoryLockMode mode, int? commandTimeout)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(key);
        AdvisoryLockSql.RequireOpen(connection);
        return AdvisoryLockSql.Command(connection, null, operation, mode, key, commandTimeout);
    }

    private static NpgsqlCommand Prepare(
        DatabaseFacade database, AdvisoryLockKey key, AdvisoryLockSql.Operation operation, AdvisoryLockMode mode, TimeSpan? commandTimeout)
    {
        ArgumentNullException.ThrowIfNull(key);
        var seconds = AdvisoryLockSql.CommandTimeoutSeconds(commandTimeout);
        var connection = OpenConnection(database);
        return AdvisoryLockSql.Command(connection, null, operation, mode, key, seconds ?? database.GetCommandTimeout());
    }

    private static NpgsqlConnection OpenConnection(DatabaseFacade database)
    {
        ArgumentNullException.ThrowIfNull(database);
        if (database.GetDbConnection() is not NpgsqlConnection connection)
        {
            throw new InvalidOperationException("Advisory locks need the Npgsql provider; this context's connection is not an Npgsql connection.");
        }

        AdvisoryLockSql.RequireOpen(connection);
        return connection;
    }
}
