using Microsoft.EntityFrameworkCore;
using Reeve.EntityFrameworkCore.AdvisoryLocks;

var connectionString = args.Length == 1 ? args[0] : throw new ArgumentException("Pass the connection string as the only argument.");
var failures = new List<string>();
var scenarios = new (string Name, Func<Task> Run)[]
{
    ("session lock on a DatabaseFacade", () => SessionLockAsync(connectionString)),
    ("transaction locks on a DatabaseFacade", () => TransactionLocksAsync(connectionString)),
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

static async Task SessionLockAsync(string connectionString)
{
    var key = AdvisoryLockKey.Of(AdvisoryLockNamespace.Register("aot-consumer", 4242), "leader");
    await using var holder = ConsumerContext.Create(connectionString);
    await using var contender = ConsumerContext.Create(connectionString);
    await holder.Database.OpenConnectionAsync();
    await contender.Database.OpenConnectionAsync();

    await AdvisorySessionLock.LockAsync(holder.Database, key);
    Expect(await AdvisorySessionLock.IsHeldAsync(holder.Database, key), "the holder to hold the lock");
    Expect(!await AdvisorySessionLock.TryLockAsync(contender.Database, key), "the contender to be refused");
    Expect(await AdvisorySessionLock.UnlockAsync(holder.Database, key), "the unlock to release the lock");
    Expect(await AdvisorySessionLock.TryLockAsync(contender.Database, key), "the contender to win after the unlock");
    Expect(await AdvisorySessionLock.UnlockAsync(contender.Database, key), "the contender to release the lock");
}

static async Task TransactionLocksAsync(string connectionString)
{
    var key = AdvisoryLockKey.FromHashedText("aot-consumer-transaction");
    await using var holder = ConsumerContext.Create(connectionString);
    await using var contender = ConsumerContext.Create(connectionString);
    await using var holderTransaction = await holder.Database.BeginTransactionAsync();
    await using var contenderTransaction = await contender.Database.BeginTransactionAsync();

    await holder.Database.AdvisoryXactLockAsync(key);
    Expect(!await contender.Database.TryAdvisoryXactLockAsync(key), "the contender's try to be refused");
    Expect(!await contender.Database.TryAdvisoryXactLockAsync(key, TimeSpan.FromMilliseconds(200)), "the contender's timed try to be refused");

    await holderTransaction.CommitAsync();
    Expect(await contender.Database.TryAdvisoryXactLockAsync(key), "the contender to win after the commit");
    await contenderTransaction.CommitAsync();
}
