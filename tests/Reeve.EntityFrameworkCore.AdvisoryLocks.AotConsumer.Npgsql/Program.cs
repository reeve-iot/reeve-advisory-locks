using Npgsql;
using Reeve.EntityFrameworkCore.AdvisoryLocks;

var connectionString = args.Length == 1 ? args[0] : throw new ArgumentException("Pass the connection string as the only argument.");
var failures = new List<string>();
var scenarios = new (string Name, Func<Task> Run)[]
{
    ("session lock on a connection", () => SessionLockAsync(connectionString)),
    ("transaction locks on a transaction", () => TransactionLocksAsync(connectionString)),
};

foreach (var (name, run) in scenarios)
{
    try
    {
        await run();
        Console.WriteLine($"ok: {name}");
    }
    catch (Exception exception)
    {
        failures.Add(name);
        Console.WriteLine($"FAILED: {name}: {exception}");
    }
}

return failures.Count == 0 ? 0 : 1;

static void Expect(bool condition, string what)
{
    if (!condition)
    {
        throw new InvalidOperationException($"Expected {what}.");
    }
}

static async Task<NpgsqlConnection> OpenAsync(string connectionString)
{
    var connection = new NpgsqlConnection(connectionString);
    await connection.OpenAsync();
    return connection;
}

static async Task SessionLockAsync(string connectionString)
{
    var key = AdvisoryLockKey.Of(AdvisoryLockNamespace.Register("aot-consumer", 4242), "leader");
    await using var holder = await OpenAsync(connectionString);
    await using var contender = await OpenAsync(connectionString);

    await AdvisorySessionLock.LockAsync(holder, key);
    Expect(await AdvisorySessionLock.IsHeldAsync(holder, key), "the holder to hold the lock");
    Expect(!await AdvisorySessionLock.TryLockAsync(contender, key), "the contender to be refused");
    Expect(await AdvisorySessionLock.UnlockAsync(holder, key), "the unlock to release the lock");
    Expect(await AdvisorySessionLock.TryLockAsync(contender, key), "the contender to win after the unlock");
    Expect(await AdvisorySessionLock.UnlockAsync(contender, key), "the contender to release the lock");
}

static async Task TransactionLocksAsync(string connectionString)
{
    var key = AdvisoryLockKey.FromHashedText("aot-consumer-transaction");
    await using var holder = await OpenAsync(connectionString);
    await using var contender = await OpenAsync(connectionString);
    await using var holderTransaction = await holder.BeginTransactionAsync();
    await using var contenderTransaction = await contender.BeginTransactionAsync();

    await holderTransaction.AdvisoryXactLockAsync(key);
    Expect(!await contenderTransaction.TryAdvisoryXactLockAsync(key), "the contender's try to be refused");
    Expect(!await contenderTransaction.TryAdvisoryXactLockAsync(key, TimeSpan.FromMilliseconds(200)), "the contender's timed try to be refused");

    await holderTransaction.CommitAsync();
    Expect(await contenderTransaction.TryAdvisoryXactLockAsync(key), "the contender to win after the commit");
    await contenderTransaction.CommitAsync();
}
