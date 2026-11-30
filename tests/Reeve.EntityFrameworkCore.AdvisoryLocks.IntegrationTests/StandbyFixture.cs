using Npgsql;
using Testcontainers.PostgreSql;

namespace Reeve.EntityFrameworkCore.AdvisoryLocks.IntegrationTests;

/// <summary>A primary and a hot standby streaming from it, the standby a second server in the same container.</summary>
public sealed class StandbyFixture : IAsyncLifetime
{
    private const int StandbyPort = 5433;

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18").WithPortBinding(StandbyPort, true).Build();

    public string PrimaryConnectionString { get; private set; } = string.Empty;

    public string StandbyConnectionString { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        var result = await _container.ExecAsync(
        [
            "gosu", "postgres", "bash", "-c",
            "pg_basebackup -D /tmp/standby -R -X stream && " +
            $"pg_ctl -D /tmp/standby -o '-p {StandbyPort}' -l /tmp/standby.log -w -t 60 start",
        ]);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"The standby did not start: {result.Stdout}{result.Stderr}");
        }

        var primary = new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Pooling = false };
        PrimaryConnectionString = primary.ConnectionString;
        StandbyConnectionString = new NpgsqlConnectionStringBuilder(PrimaryConnectionString)
        {
            Port = _container.GetMappedPublicPort(StandbyPort),
        }.ConnectionString;
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    public Task<NpgsqlConnection> OpenPrimaryAsync() => OpenAsync(PrimaryConnectionString);

    public Task<NpgsqlConnection> OpenStandbyAsync() => OpenAsync(StandbyConnectionString);

    private static async Task<NpgsqlConnection> OpenAsync(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        return connection;
    }
}

[CollectionDefinition(Name)]
public sealed class StandbyCollection : ICollectionFixture<StandbyFixture>
{
    public const string Name = "standby";
}
