using BidPit.Infrastructure.Automation;
using BidPit.Infrastructure.Bidding;
using BidPit.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BidPit.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBidPit(
        this IServiceCollection services,
        IConfiguration config)
    {
        services.Configure<AutomationOptions>(config.GetSection(AutomationOptions.SectionName));
        services.TryAddSingletonTimeProvider();

        // DATABASE_URL is the variable Railway, Render and Heroku inject when you attach a
        // managed database. It has to OUTRANK appsettings.json rather than fall back to
        // it: appsettings ships SQLite defaults so that a fresh clone runs with no setup,
        // and those defaults are always present, so a "??" chain would silently ignore the
        // platform's database and deploy against a throwaway file instead.
        var platformUrl = Environment.GetEnvironmentVariable("DATABASE_URL");
        var hasPlatformDatabase = !string.IsNullOrWhiteSpace(platformUrl);

        var connectionString = ConnectionStrings.Normalize(
            hasPlatformDatabase
                ? platformUrl!
                : config.GetConnectionString("BidPit") ?? "Data Source=bidpit.db");

        // A platform-supplied database is always Postgres, so it settles the provider too.
        var provider = hasPlatformDatabase
            ? "Postgres"
            : config["Database:Provider"] ?? "Sqlite";

        // A factory rather than a scoped context: the bid service needs a fresh context
        // per retry attempt, and the background workers have no request scope at all.
        services.AddDbContextFactory<BidPitDbContext>(options =>
        {
            if (provider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
            {
                options.UseNpgsql(connectionString);
            }
            else
            {
                options.UseSqlite(connectionString);
            }
        });

        // Singleton: it holds no per-request state and depends only on the context factory,
        // which lets the singleton background workers consume it directly.
        services.AddSingleton<IBidService, BidService>();

        services.AddHostedService<DatabaseBootstrapper>();
        services.AddHostedService<AuctionSettlementService>();
        services.AddHostedService<MarketMakerService>();
        services.AddHostedService<AuctionRecyclerService>();

        return services;
    }

    private static void TryAddSingletonTimeProvider(this IServiceCollection services)
    {
        if (services.All(d => d.ServiceType != typeof(TimeProvider)))
        {
            services.AddSingleton(TimeProvider.System);
        }
    }
}
