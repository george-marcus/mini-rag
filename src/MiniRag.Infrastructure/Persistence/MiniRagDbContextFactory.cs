using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MiniRag.Infrastructure.Persistence;

public sealed class MiniRagDbContextFactory : IDesignTimeDbContextFactory<MiniRagDbContext>
{
    public MiniRagDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("MINIRAG_PG_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=minirag;Username=postgres;Password=minirag2222";

        var options = new DbContextOptionsBuilder<MiniRagDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new MiniRagDbContext(options);
    }
}
