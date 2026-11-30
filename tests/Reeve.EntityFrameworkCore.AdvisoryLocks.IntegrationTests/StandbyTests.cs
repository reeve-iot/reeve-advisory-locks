using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Reeve.EntityFrameworkCore.AdvisoryLocks.IntegrationTests;

[Collection(StandbyCollection.Name)]
public sealed class StandbyTests(StandbyFixture servers) : IDisposable
{
    public enum Acquisition
    {
        XactLock,
        XactTry,
        XactTimedTry,
        EfXactLock,
        SessionLock,
        SessionTry,
        EfSessionLock,
    }

    public static TheoryData<Acquisition, bool> AcquisitionsAndSources()
    {
        var data = new TheoryData<Acquisition, bool>();
        foreach (var acquisition in Enum.GetValues<Acquisition>())
        {
            data.Add(acquisition, false);
            data.Add(acquisition, true);
        }

        return data;
    }

    public void Dispose()
    {
        AdvisoryLockOptions.RequirePrimary = true;
        AdvisoryLockPrimaryCheck.IgnoreReportedParameter = false;
    }

    [Fact]
    public async Task The_standby_is_in_recovery_and_the_primary_is_not()
    {
        await using var primary = await servers.OpenPrimaryAsync();
        await using var standby = await servers.OpenStandbyAsync();

        Assert.False(await IsInRecoveryAsync(primary));
        Assert.True(await IsInRecoveryAsync(standby));
    }

    [Theory]
    [MemberData(nameof(AcquisitionsAndSources))]
    public async Task A_lock_on_a_hot_standby_is_refused_before_any_lock_is_taken(Acquisition acquisition, bool ignoreReportedParameter)
    {
        AdvisoryLockPrimaryCheck.IgnoreReportedParameter = ignoreReportedParameter;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => AcquireAsync(servers.StandbyConnectionString, acquisition));

        Assert.Contains("hot standby", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(AcquisitionsAndSources))]
    public async Task A_lock_on_the_primary_is_taken(Acquisition acquisition, bool ignoreReportedParameter)
    {
        AdvisoryLockPrimaryCheck.IgnoreReportedParameter = ignoreReportedParameter;

        await AcquireAsync(servers.PrimaryConnectionString, acquisition);
    }

    [Theory]
    [MemberData(nameof(AcquisitionsAndSources))]
    public async Task With_the_check_turned_off_a_lock_on_a_standby_is_taken(Acquisition acquisition, bool ignoreReportedParameter)
    {
        AdvisoryLockPrimaryCheck.IgnoreReportedParameter = ignoreReportedParameter;
        AdvisoryLockOptions.RequirePrimary = false;

        await AcquireAsync(servers.StandbyConnectionString, acquisition);
    }

    [Fact]
    public async Task Without_the_reported_parameter_the_server_is_asked_once_per_server_session()
    {
        AdvisoryLockPrimaryCheck.IgnoreReportedParameter = true;
        var recoveryChecks = 0;
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Npgsql",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.TagObjects.Any(tag => tag.Value is string text && text.Contains("pg_is_in_recovery", StringComparison.Ordinal)))
                {
                    Interlocked.Increment(ref recoveryChecks);
                }
            },
        };
        ActivitySource.AddActivityListener(listener);
        await using var connection = await servers.OpenPrimaryAsync();

        await AdvisorySessionLock.LockAsync(connection, Keys.Fresh());
        await AdvisorySessionLock.LockAsync(connection, Keys.Fresh());
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await transaction.AdvisoryXactLockAsync(Keys.Fresh());
        }

        Assert.Equal(1, Volatile.Read(ref recoveryChecks));

        await connection.CloseAsync();
        await connection.OpenAsync();
        await AdvisorySessionLock.LockAsync(connection, Keys.Fresh());

        Assert.Equal(2, Volatile.Read(ref recoveryChecks));
    }

    [Fact]
    public async Task Unlock_and_IsHeld_still_work_on_a_standby()
    {
        await using var standby = await servers.OpenStandbyAsync();
        var key = Keys.Fresh();

        Assert.False(await AdvisorySessionLock.IsHeldAsync(standby, key));
        Assert.False(await AdvisorySessionLock.UnlockAsync(standby, key));
    }

    private static async Task<bool> IsInRecoveryAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("SELECT pg_is_in_recovery()", connection);
        return (bool)(await command.ExecuteScalarAsync())!;
    }

    private static async Task AcquireAsync(string connectionString, Acquisition acquisition)
    {
        var key = Keys.Fresh();
        switch (acquisition)
        {
            case Acquisition.XactLock or Acquisition.XactTry or Acquisition.XactTimedTry:
            {
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync();
                await using var transaction = await connection.BeginTransactionAsync();
                if (acquisition == Acquisition.XactLock)
                {
                    await transaction.AdvisoryXactLockAsync(key);
                }
                else
                {
                    Assert.True(acquisition == Acquisition.XactTry
                        ? await transaction.TryAdvisoryXactLockAsync(key)
                        : await transaction.TryAdvisoryXactLockAsync(key, TimeSpan.FromSeconds(1)));
                }

                break;
            }

            case Acquisition.EfXactLock:
            {
                await using var context = new ProbeContext(new DbContextOptionsBuilder<ProbeContext>().UseNpgsql(connectionString).Options);
                await using var transaction = await context.Database.BeginTransactionAsync();
                await context.Database.AdvisoryXactLockAsync(key);
                break;
            }

            case Acquisition.SessionLock or Acquisition.SessionTry:
            {
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync();
                if (acquisition == Acquisition.SessionLock)
                {
                    await AdvisorySessionLock.LockAsync(connection, key);
                }
                else
                {
                    Assert.True(await AdvisorySessionLock.TryLockAsync(connection, key));
                }

                break;
            }

            default:
            {
                await using var context = new ProbeContext(new DbContextOptionsBuilder<ProbeContext>().UseNpgsql(connectionString).Options);
                await context.Database.OpenConnectionAsync();
                await AdvisorySessionLock.LockAsync(context.Database, key);
                break;
            }
        }
    }
}
