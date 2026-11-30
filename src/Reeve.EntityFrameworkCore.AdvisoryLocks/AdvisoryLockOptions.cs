namespace Reeve.EntityFrameworkCore.AdvisoryLocks;

/// <summary>Process-wide switches for the advisory-lock methods.</summary>
public static class AdvisoryLockOptions
{
    private static volatile bool _requirePrimary = true;

    /// <summary>Whether taking a lock first checks that the server is a primary and throws <see cref="InvalidOperationException"/> on a hot standby;
    /// <see langword="true"/> by default.</summary>
    /// <remarks>A lock taken on a standby succeeds there but excludes nothing on the primary, where the writes it should protect happen.
    /// The check reads the <c>in_hot_standby</c> parameter the server reports (PostgreSQL 14 and later) and otherwise asks <c>pg_is_in_recovery()</c>
    /// once per server session. Set this to <see langword="false"/> only when locks on a standby are meant to coordinate readers of that standby alone.</remarks>
    public static bool RequirePrimary
    {
        get => _requirePrimary;
        set => _requirePrimary = value;
    }
}
