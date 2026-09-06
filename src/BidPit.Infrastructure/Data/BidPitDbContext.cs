using BidPit.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace BidPit.Infrastructure.Data;

public class BidPitDbContext(DbContextOptions<BidPitDbContext> options) : DbContext(options)
{
    public DbSet<Auction> Auctions => Set<Auction>();
    public DbSet<Bid> Bids => Set<Bid>();
    public DbSet<Category> Categories => Set<Category>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Category>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(64).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
        });

        modelBuilder.Entity<Auction>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(160).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(180).IsRequired();
            e.Property(x => x.Description).HasMaxLength(4000);
            e.Property(x => x.ImageUrl).HasMaxLength(500);
            e.Property(x => x.SellerName).HasMaxLength(80);
            e.Property(x => x.WinningBidderId).HasMaxLength(64);
            e.Property(x => x.WinningBidderName).HasMaxLength(80);

            // Portable optimistic concurrency: an int the DbContext bumps on every save.
            // Works identically on SQLite (local/dev) and PostgreSQL (production), unlike
            // provider-specific tokens such as xmin or rowversion.
            e.Property(x => x.Version).IsConcurrencyToken();

            e.HasIndex(x => x.Slug).IsUnique();

            // The browse page's hot path: live auctions ordered by soonest close.
            e.HasIndex(x => new { x.Status, x.EndsAt });

            // Lets the settlement worker find due auctions without a table scan.
            e.HasIndex(x => x.EndsAt);

            e.HasOne(x => x.Category)
                .WithMany(c => c.Auctions)
                .HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Bid>(e =>
        {
            e.Property(x => x.BidderId).HasMaxLength(64).IsRequired();
            e.Property(x => x.BidderName).HasMaxLength(80).IsRequired();

            // Bid history for one auction, newest first.
            e.HasIndex(x => new { x.AuctionId, x.PlacedAt });

            e.HasOne(x => x.Auction)
                .WithMany(a => a.Bids)
                .HasForeignKey(x => x.AuctionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        ConfigureSqliteConversions(modelBuilder);
    }

    /// <summary>
    /// SQLite has no native decimal, date or time types: EF stores them as TEXT, which
    /// silently breaks ORDER BY and comparisons on exactly the columns this app sorts and
    /// filters on. Map money to double and instants to Unix milliseconds there, and leave
    /// PostgreSQL on its real numeric and timestamptz types.
    ///
    /// All instants in this app are UTC, so flattening the offset loses nothing.
    /// </summary>
    private void ConfigureSqliteConversions(ModelBuilder modelBuilder)
    {
        if (!Database.IsSqlite())
        {
            return;
        }

        var decimalToDouble = new ValueConverter<decimal, double>(
            v => (double)v,
            v => (decimal)v);

        var nullableDecimalToDouble = new ValueConverter<decimal?, double?>(
            v => v == null ? null : (double)v.Value,
            v => v == null ? null : (decimal)v.Value);

        var instantToUnixMs = new ValueConverter<DateTimeOffset, long>(
            v => v.ToUnixTimeMilliseconds(),
            v => DateTimeOffset.FromUnixTimeMilliseconds(v));

        var nullableInstantToUnixMs = new ValueConverter<DateTimeOffset?, long?>(
            v => v == null ? null : v.Value.ToUnixTimeMilliseconds(),
            v => v == null ? null : DateTimeOffset.FromUnixTimeMilliseconds(v.Value));

        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var prop in entity.GetProperties())
            {
                if (prop.ClrType == typeof(decimal))
                {
                    prop.SetValueConverter(decimalToDouble);
                }
                else if (prop.ClrType == typeof(decimal?))
                {
                    prop.SetValueConverter(nullableDecimalToDouble);
                }
                else if (prop.ClrType == typeof(DateTimeOffset))
                {
                    prop.SetValueConverter(instantToUnixMs);
                }
                else if (prop.ClrType == typeof(DateTimeOffset?))
                {
                    prop.SetValueConverter(nullableInstantToUnixMs);
                }
            }
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        BumpConcurrencyTokens();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        BumpConcurrencyTokens();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void BumpConcurrencyTokens()
    {
        foreach (var entry in ChangeTracker.Entries<Auction>())
        {
            if (entry.State is EntityState.Modified)
            {
                entry.Entity.Version++;
            }
        }
    }
}
