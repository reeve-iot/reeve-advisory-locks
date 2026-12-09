namespace Reeve.EntityFrameworkCore.AdvisoryLocks.AotConsumer;

internal static class Scenarios
{
    internal static string ConnectionString(string[] args) =>
        args.Length == 1 ? args[0] : throw new ArgumentException("Pass the connection string as the only argument.");

    internal static void Expect(bool condition, string what)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Expected {what}.");
        }
    }

    internal static async Task<int> RunAsync(params (string Name, Func<Task> Run)[] scenarios)
    {
        var failures = 0;
        foreach (var (name, run) in scenarios)
        {
            try
            {
                await run();
                Console.WriteLine($"ok: {name}");
            }
            catch (Exception exception)
            {
                failures++;
                Console.WriteLine($"FAILED: {name}: {exception}");
            }
        }

        return failures == 0 ? 0 : 1;
    }
}
