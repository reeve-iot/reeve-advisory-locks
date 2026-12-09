using System.Diagnostics;

namespace Reeve.EntityFrameworkCore.AdvisoryLocks.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class AotConsumerTests(PostgresFixture postgres)
{
    private const string Switch = "REEVE_AOT_CHECK";

    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);

    [Theory]
    [InlineData("Npgsql", false)]
    [InlineData("EntityFrameworkCore", true)]
    public async Task A_NativeAOT_consumer_takes_and_releases_locks_on_a_real_server_without_warnings_from_the_package(string consumer, bool entityFrameworkOwnWarnings)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(Switch) == "1", $"Publishing a NativeAOT binary takes minutes and needs a native toolchain; set {Switch}=1 to run it.");
        var name = $"Reeve.EntityFrameworkCore.AdvisoryLocks.AotConsumer.{consumer}";
        var project = Path.Combine(RepositoryRoot(), "tests", name, $"{name}.csproj");
        var output = Path.Combine(Path.GetTempPath(), $"{name}-{Guid.NewGuid():N}");
        try
        {
            var publish = await RunAsync("dotnet", ["publish", project, "-c", "Release", "-o", output, "--nologo"]);
            Assert.True(publish.ExitCode == 0, publish.Output);
            var warnings = publish.Output.Split('\n').Where(line => line.Contains("warning ", StringComparison.Ordinal)).ToList();
            if (entityFrameworkOwnWarnings)
            {
                Assert.All(warnings, line => Assert.Matches(@"warning (IL2104|IL3053): Assembly '(?!Reeve\.)", line));
            }
            else
            {
                Assert.Empty(warnings);
            }

            var run = await RunAsync(Path.Combine(output, name), [postgres.ConnectionString]);
            Assert.True(run.ExitCode == 0, run.Output);
            Assert.DoesNotContain("FAILED", run.Output, StringComparison.Ordinal);
            Assert.Contains("ok: ", run.Output, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(output))
            {
                Directory.Delete(output, true);
            }
        }
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Reeve.AdvisoryLocks.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found above the test binaries.");
    }

    private static async Task<(int ExitCode, string Output)> RunAsync(string file, string[] arguments)
    {
        var start = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        start.Environment["VSLANG"] = "1033";
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{file} did not start.");
        using var timeout = new CancellationTokenSource(Limit);
        var standardOutput = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var standardError = process.StandardError.ReadToEndAsync(timeout.Token);
        await process.WaitForExitAsync(timeout.Token);
        return (process.ExitCode, await standardOutput + await standardError);
    }
}
