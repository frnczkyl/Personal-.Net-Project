using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BidPit.Infrastructure.Data;

/// <summary>
/// Used only by "dotnet ef" at design time. Pinned to PostgreSQL because that is the
/// production provider, and migrations are provider-specific: local SQLite databases
/// are created from the model instead.
/// </summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<BidPitDbContext>
{
    public BidPitDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<BidPitDbContext>()
            .UseNpgsql("Host=localhost;Database=bidpit;Username=bidpit;Password=bidpit")
            .Options;

        return new BidPitDbContext(options);
    }
}
