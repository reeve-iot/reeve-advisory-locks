using System.Runtime.CompilerServices;
using Npgsql;

namespace Reeve.EntityFrameworkCore.AdvisoryLocks;

/// <summary>Refuses locks on a hot standby, where they exclude nothing on the primary.</summary>
internal static class AdvisoryLockPrimaryCheck
{
    internal const string StandbyMessage =
        "The connection is to a hot standby: an advisory lock taken there excludes nothing on the primary. " +
        "Take the lock, and make the writes it protects, on a connection to the primary " +
        "(or set AdvisoryLockOptions.RequirePrimary to false when the lock only coordinates readers of this standby).";

    // The backend process id each connection was last found to be a primary on; a primary never turns into a standby without ending its sessions.
    private static readonly ConditionalWeakTable<NpgsqlConnection, StrongBox<int>> CheckedBackends = new();

    /// <summary>Test hook: ignore the reported <c>in_hot_standby</c> parameter, as a server older than PostgreSQL 14 does not send it.</summary>
    internal static bool IgnoreReportedParameter { get; set; }

    internal static async Task RequirePrimaryAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, CancellationToken cancellationToken)
    {
        if (!AdvisoryLockOptions.RequirePrimary)
        {
            return;
        }

        if (!IgnoreReportedParameter && ReportedStandby(connection) is { } reported)
        {
            if (reported)
            {
                throw new InvalidOperationException(StandbyMessage);
            }

            return;
        }

        var backend = BackendOf(connection);
        if (backend != 0 && CheckedBackends.TryGetValue(connection, out var known) && known.Value == backend)
        {
            return;
        }

        using var command = new NpgsqlCommand("SELECT pg_is_in_recovery()", connection, transaction);
        if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true)
        {
            throw new InvalidOperationException(StandbyMessage);
        }

        if (backend != 0)
        {
            CheckedBackends.AddOrUpdate(connection, new StrongBox<int>(backend));
        }
    }

    /// <summary>The server's own report of <c>in_hot_standby</c>, kept current by the server; null when it does not send one.</summary>
    internal static bool? ReportedStandby(IReadOnlyDictionary<string, string> parameters) =>
        parameters.TryGetValue("in_hot_standby", out var value)
            ? string.Equals(value, "on", StringComparison.OrdinalIgnoreCase)
            : null;

    private static bool? ReportedStandby(NpgsqlConnection connection)
    {
        try
        {
            return ReportedStandby(connection.PostgresParameters);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static int BackendOf(NpgsqlConnection connection)
    {
        try
        {
            return connection.ProcessID;
        }
        catch (InvalidOperationException)
        {
            return 0;
        }
    }
}
