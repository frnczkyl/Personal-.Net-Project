using BidPit.Domain.Entities;
using BidPit.Infrastructure.Bidding;
using BidPit.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Testcontainers.PostgreSql;

namespace BidPit.Tests;

/// <summary>
/// The test this project exists to be able to write. Fifty bidders hit one lot at the
/// same instant against a real PostgreSQL server; the auction must end up in exactly
/// one self-consistent state.
///
/// SQLite is not used here on purpose: it serialises writers, so it would pass this
/// test without ever exercising the concurrency handling.
/// </summary>
public class ConcurrentBiddingTests : IAsyncLifetime, IDbContextFactory<BidPitDbContext>
{
    private const int Bidders = 50;

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .Build();

    private DbContextOptions<BidPitDbContext>? _options;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        _options = new DbContextOptionsBuilder<BidPitDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    public BidPitDbContext CreateDbContext() => new(_options!);

    [DockerRequiredFact]
    public async Task Fifty_simultaneous_bids_leave_one_consistent_winner()
    {
        var auctionId = await SeedLotAsync(startingPrice: 100m);
        var service = new BidService(this, TimeProvider.System, NullLogger<BidService>.Instance);

        // Distinct, ascending ceilings so the expected winner is unambiguous.
        var ceilings = Enumerable.Range(0, Bidders)
            .Select(i => 200m + (i * 10m))
            .ToArray();

        // Continuations must not run inline on the thread that opens the gate, or the
        // bids would be released one after another instead of together.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var attempts = await Task.WhenAll(ceilings.Select(async (ceiling, index) =>
        {
            // Every task blocks here, so they are released into the bid path together
            // rather than trickling in as they are scheduled.
            await gate.Task;

            return await service.PlaceBidAsync(
                auctionId,
                $"bidder-{index}",
                $"bidder-{index}",
                ceiling);
        }).ToArray().Also(_ => gate.SetResult()));

        await using var db = CreateDbContext();

        var auction = await db.Auctions.AsNoTracking().SingleAsync(a => a.Id == auctionId);
        var storedBids = await db.Bids.AsNoTracking().Where(b => b.AuctionId == auctionId).ToListAsync();

        // 1. No bid failed *because of concurrency*. Bids refused as BelowMinimum are the
        //    auction working correctly: fifty ceilings arriving together push the price
        //    past the lower ones while they queue, and a 300 ceiling should lose to a
        //    price of 670. Only Contention means the system dropped a bid it should have
        //    taken, and that is what must never happen.
        var dropped = attempts.Where(r => r.RejectionReason == BidRejectionReason.Contention).ToList();
        Assert.True(
            dropped.Count == 0,
            $"{dropped.Count} bids were dropped under contention rather than placed.");

        // Every rejection that did happen must be an honest one.
        Assert.All(
            attempts.Where(r => !r.Accepted),
            r => Assert.Equal(BidRejectionReason.BelowMinimum, r.RejectionReason));

        // 2. Some bids did land. A run where everything was refused would satisfy every
        //    assertion below while proving nothing.
        Assert.NotEmpty(storedBids);

        // 3. The lot's recorded leader really is the highest ceiling among the bids that
        //    were accepted. Note this is *not* the same as "bidder-49 wins": arriving
        //    concurrently, a high bidder can find the price already driven past what the
        //    increment rule will let them bid, and is then correctly turned away. What
        //    must hold is that the stored state agrees with itself.
        var trueLeader = storedBids
            .OrderByDescending(b => b.MaxAmount)
            .ThenBy(b => b.PlacedAt)
            .First();

        Assert.Equal(trueLeader.BidderName, auction.WinningBidderName);

        // 4. Nobody is charged above their own ceiling.
        Assert.True(
            auction.CurrentPrice <= trueLeader.MaxAmount,
            $"Leader charged {auction.CurrentPrice} above their maximum of {trueLeader.MaxAmount}.");

        // 5. The denormalised counter matches reality. This is the assertion that catches
        //    a lost update: BidCount is computed from a value read before the write, so
        //    it is the first thing to drift when one writer clobbers another.
        Assert.Equal(storedBids.Count, auction.BidCount);

        // 6. Every bid acknowledged to a caller is actually in the history. Each accepted
        //    call inserts exactly one bid for the bidder themselves, so the counts must
        //    match exactly; a bid that was confirmed and then lost shows up here.
        var accepted = attempts.Count(r => r.Accepted);
        var ownBids = storedBids.Count(b => !b.IsProxyBid);

        Assert.Equal(accepted, ownBids);
    }

    /// <summary>
    /// The lock has to be per-row, not a queue across the whole table. Bidding on twelve
    /// different lots at once must not serialise into one line, and each lot must still
    /// come out self-consistent.
    /// </summary>
    [DockerRequiredFact]
    public async Task Bids_on_different_lots_do_not_interfere()
    {
        const int Lots = 12;
        const int PerLot = 5;

        var service = new BidService(this, TimeProvider.System, NullLogger<BidService>.Instance);

        var auctionIds = new List<int>();
        for (var i = 0; i < Lots; i++)
        {
            auctionIds.Add(await SeedLotAsync(startingPrice: 100m));
        }

        var results = await Task.WhenAll(
            auctionIds.SelectMany((id, lot) =>
                Enumerable.Range(0, PerLot).Select(i =>
                    service.PlaceBidAsync(id, $"lot{lot}-bidder{i}", $"lot{lot}-bidder{i}", 200m + (i * 50m)))));

        Assert.DoesNotContain(results, r => r.RejectionReason == BidRejectionReason.Contention);

        await using var db = CreateDbContext();

        foreach (var id in auctionIds)
        {
            var auction = await db.Auctions.AsNoTracking().SingleAsync(a => a.Id == id);
            var bids = await db.Bids.AsNoTracking().Where(b => b.AuctionId == id).ToListAsync();

            Assert.Equal(bids.Count, auction.BidCount);

            var leader = bids
                .OrderByDescending(b => b.MaxAmount)
                .ThenBy(b => b.PlacedAt)
                .First();

            Assert.Equal(leader.BidderName, auction.WinningBidderName);
            Assert.True(auction.CurrentPrice <= leader.MaxAmount);
        }
    }

    private async Task<int> SeedLotAsync(decimal startingPrice)
    {
        await using var db = CreateDbContext();

        var category = new Category { Name = "Test", Slug = $"test-{Guid.NewGuid():N}" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var auction = new Auction
        {
            Title = "Contended lot",
            Slug = $"contended-{Guid.NewGuid():N}",
            Description = "Test",
            ImageUrl = "https://example.invalid/lot.jpg",
            SellerName = "Test seller",
            CategoryId = category.Id,
            StartingPrice = startingPrice,
            CurrentPrice = startingPrice,
            StartsAt = DateTimeOffset.UtcNow,

            // Comfortably outside the anti-snipe window, so extensions do not muddy
            // what this test is measuring.
            EndsAt = DateTimeOffset.UtcNow.AddHours(2),
            Status = AuctionStatus.Live,
            IsDemoData = true,
        };

        db.Auctions.Add(auction);
        await db.SaveChangesAsync();

        return auction.Id;
    }
}

internal static class TaskArrayExtensions
{
    /// <summary>Runs a side effect once the tasks have been created but before they are awaited.</summary>
    public static T Also<T>(this T value, Action<T> action)
    {
        action(value);
        return value;
    }
}
