using BidPit.Domain.Entities;
using BidPit.Infrastructure.Bidding;
using BidPit.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace BidPit.Tests;

/// <summary>
/// An in-memory SQLite database behind a real <see cref="IDbContextFactory{TContext}"/>,
/// so the bid service exercises the same context-per-attempt path it uses in production.
/// The connection is held open for the lifetime of the harness because closing the last
/// connection to an in-memory SQLite database destroys it.
/// </summary>
public sealed class SqliteHarness : IDbContextFactory<BidPitDbContext>, IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<BidPitDbContext> _options;

    public SqliteHarness(DateTimeOffset? startAt = null)
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<BidPitDbContext>()
            .UseSqlite(_connection)
            .Options;

        Clock = new FakeTimeProvider(startAt ?? new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero));

        using var db = CreateDbContext();
        db.Database.EnsureCreated();
    }

    public FakeTimeProvider Clock { get; }

    public BidService NewBidService() => new(this, Clock, NullLogger<BidService>.Instance);

    public BidPitDbContext CreateDbContext() => new(_options);

    /// <summary>Adds a live lot and returns its id.</summary>
    public int AddLot(
        decimal startingPrice = 100m,
        decimal? reservePrice = null,
        TimeSpan? endsIn = null)
    {
        using var db = CreateDbContext();

        var category = db.Categories.FirstOrDefault();

        if (category is null)
        {
            category = new Category { Name = "Test", Slug = "test" };
            db.Categories.Add(category);
            db.SaveChanges();
        }

        var auction = new Auction
        {
            Title = "Test lot",
            Slug = $"test-lot-{Guid.NewGuid():N}",
            Description = "Test",
            ImageUrl = "https://example.invalid/lot.jpg",
            SellerName = "Test seller",
            CategoryId = category.Id,
            StartingPrice = startingPrice,
            CurrentPrice = startingPrice,
            ReservePrice = reservePrice,
            StartsAt = Clock.GetUtcNow(),
            EndsAt = Clock.GetUtcNow() + (endsIn ?? TimeSpan.FromHours(1)),
            Status = AuctionStatus.Live,
            IsDemoData = true,
        };

        db.Auctions.Add(auction);
        db.SaveChanges();

        return auction.Id;
    }

    public Auction GetLot(int id)
    {
        using var db = CreateDbContext();
        return db.Auctions.AsNoTracking().Single(a => a.Id == id);
    }

    public List<Bid> GetBids(int auctionId)
    {
        using var db = CreateDbContext();
        return db.Bids.AsNoTracking()
            .Where(b => b.AuctionId == auctionId)
            .OrderBy(b => b.Id)
            .ToList();
    }

    public void Dispose() => _connection.Dispose();
}
