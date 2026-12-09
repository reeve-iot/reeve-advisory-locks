using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;

namespace Reeve.EntityFrameworkCore.AdvisoryLocks.AotConsumer;

public sealed class ConsumerContext : DbContext
{
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "EF Core annotates every DbContext constructor; this context has a compiled model and no entity types.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "EF Core annotates every DbContext constructor; this context has a compiled model and no entity types.")]
    private ConsumerContext(DbContextOptions<ConsumerContext> options)
        : base(options)
    {
    }

    public static ConsumerContext Create(string connectionString) =>
        new(new DbContextOptionsBuilder<ConsumerContext>().UseNpgsql(connectionString).UseModel(CompiledModels.ConsumerContextModel.Instance).Options);
}
