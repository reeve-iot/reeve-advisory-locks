using Microsoft.EntityFrameworkCore.Design;

public sealed class ConsumerContextFactory : IDesignTimeDbContextFactory<ConsumerContext>
{
    public ConsumerContext CreateDbContext(string[] args) => ConsumerContext.Create("Host=localhost");
}
