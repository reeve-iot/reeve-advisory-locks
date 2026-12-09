using Microsoft.EntityFrameworkCore.Design;

namespace Reeve.EntityFrameworkCore.AdvisoryLocks.AotConsumer;

public sealed class ConsumerContextFactory : IDesignTimeDbContextFactory<ConsumerContext>
{
    public ConsumerContext CreateDbContext(string[] args) => ConsumerContext.Create("Host=localhost");
}
