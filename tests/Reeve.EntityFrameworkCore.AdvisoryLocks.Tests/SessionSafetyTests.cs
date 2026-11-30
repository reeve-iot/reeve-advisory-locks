using Npgsql;

namespace Reeve.EntityFrameworkCore.AdvisoryLocks.Tests;

public sealed class SessionSafetyTests
{
    // A session lock is reentrant per server session, so it is only safe while one NpgsqlConnection is one session.
    // Npgsql 11 dropped multiplexing, which shared sessions between connections; if it ever comes back, the session-lock
    // methods must refuse multiplexed connections before this test is changed.
    [Theory]
    [InlineData("Host=localhost;Multiplexing=true")]
    [InlineData("Host=localhost;Multiplexing=false")]
    public void Npgsql_has_no_multiplexing_so_a_connection_is_one_server_session(string connectionString)
    {
        Assert.Throws<ArgumentException>(() => new NpgsqlConnection(connectionString));
        Assert.Throws<ArgumentException>(() => new NpgsqlConnectionStringBuilder(connectionString));
    }

    [Fact]
    public void The_primary_check_is_on_by_default() => Assert.True(AdvisoryLockOptions.RequirePrimary);

    [Theory]
    [InlineData("on", true)]
    [InlineData("off", false)]
    public void The_reported_hot_standby_parameter_decides_when_the_server_sends_it(string value, bool standby) =>
        Assert.Equal(standby, AdvisoryLockPrimaryCheck.ReportedStandby(new Dictionary<string, string> { ["in_hot_standby"] = value }));

    [Fact]
    public void Without_the_reported_parameter_the_server_must_be_asked() =>
        Assert.Null(AdvisoryLockPrimaryCheck.ReportedStandby(new Dictionary<string, string> { ["server_version"] = "13.0" }));
}
