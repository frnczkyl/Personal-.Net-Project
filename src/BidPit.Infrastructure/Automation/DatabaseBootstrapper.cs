using BidPit.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BidPit.Infrastructure.Automation;

/// <summary>
/// Migrates and seeds before the app serves traffic, so a fresh container or a wiped
/// free-tier database comes back up demo-ready with no manual step.
/// </summary>
public class DatabaseBootstrapper(
    IDbContextFactory<BidPitDbContext> dbFactory,
    TimeProvider clock,
    IOptions<AutomationOptions> options,
    ILogger<DatabaseBootstrapper> logger) : IHostedService
{
    private readonly AutomationOptions _options = options.Value;

    public async Task StartAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        if (_options.MigrateOnStartup)
        {
            // Migrations are generated against PostgreSQL, the production provider.
            // A local or test SQLite database is disposable, so it is built straight
            // from the model rather than replaying a migration history it cannot read.
            if (db.Database.IsSqlite())
            {
                logger.LogInformation("Creating SQLite schema from the model");
                await db.Database.EnsureCreatedAsync(ct);
            }
            else
            {
                logger.LogInformation("Applying pending migrations");
                await db.Database.MigrateAsync(ct);
            }
        }

        if (_options.SeedDemoData)
        {
            var added = await DemoDataSeeder.SeedAsync(db, clock, ct);
            logger.LogInformation("Seeder added {Count} auctions", added);
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
