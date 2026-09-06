using BidPit.Domain.Entities;
using BidPit.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BidPit.Infrastructure.Automation;

/// <summary>
/// Keeps the board stocked. Relists settled demo lots with fresh close times and
/// guarantees there is always one in its final minutes, so the live demo works for
/// whoever opens the link, whenever they open it.
///
/// Only ever touches rows flagged <see cref="Auction.IsDemoData"/>. Anything a real
/// user listed is left alone permanently.
/// </summary>
public class AuctionRecyclerService(
    IDbContextFactory<BidPitDbContext> dbFactory,
    TimeProvider clock,
    IOptions<AutomationOptions> options,
    ILogger<AuctionRecyclerService> logger) : BackgroundService
{
    private readonly AutomationOptions _options = options.Value;
    private readonly Random _random = new();

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!_options.RunRecycler)
        {
            logger.LogInformation("Recycler disabled by configuration");
            return;
        }

        using var timer = new PeriodicTimer(_options.RecyclerInterval, clock);

        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await TopUpAsync(ct);
                await EnsureSomethingClosingSoonAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Recycler tick failed");
            }
        }
    }

    private async Task TopUpAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();

        var liveCount = await db.Auctions
            .CountAsync(a => a.Status == AuctionStatus.Live && a.EndsAt > now, ct);

        var shortfall = _options.TargetLiveAuctions - liveCount;

        if (shortfall <= 0)
        {
            return;
        }

        var relistable = await db.Auctions
            .Where(a => a.IsDemoData && a.Status == AuctionStatus.Settled)
            .OrderBy(a => a.EndsAt)
            .Take(shortfall)
            .ToListAsync(ct);

        if (relistable.Count == 0)
        {
            return;
        }

        foreach (var auction in relistable)
        {
            await RelistAsync(db, auction, RandomDuration(), now, ct);
        }

        await db.SaveChangesAsync(ct);

        logger.LogInformation("Recycler relisted {Count} lots", relistable.Count);
    }

    private async Task EnsureSomethingClosingSoonAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();
        var horizon = now + _options.AlwaysClosingWithin;

        var closingSoon = await db.Auctions
            .AnyAsync(
                a => a.Status == AuctionStatus.Live && a.EndsAt > now && a.EndsAt <= horizon,
                ct);

        if (closingSoon)
        {
            return;
        }

        // Pull the furthest-out demo lot forward rather than creating a new one, so the
        // catalogue stays a fixed size however long the site runs.
        var candidate = await db.Auctions
            .Where(a => a.IsDemoData && a.Status == AuctionStatus.Live)
            .OrderByDescending(a => a.EndsAt)
            .FirstOrDefaultAsync(ct);

        if (candidate is null)
        {
            return;
        }

        candidate.EndsAt = now + TimeSpan.FromSeconds(_random.Next(90, 170));
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Recycler pulled {Slug} forward to close shortly", candidate.Slug);
    }

    /// <summary>
    /// Resets a settled lot back to a clean live listing. Bid history is cleared rather
    /// than carried over, so prices do not ratchet upward every cycle.
    /// </summary>
    private static async Task RelistAsync(
        BidPitDbContext db,
        Auction auction,
        TimeSpan duration,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var oldBids = await db.Bids.Where(b => b.AuctionId == auction.Id).ToListAsync(ct);
        db.Bids.RemoveRange(oldBids);

        auction.CurrentPrice = auction.StartingPrice;
        auction.BidCount = 0;
        auction.WinningBidderId = null;
        auction.WinningBidderName = null;
        auction.StartsAt = now;
        auction.EndsAt = now + duration;
        auction.Status = AuctionStatus.Live;
    }

    private TimeSpan RandomDuration() =>
        TimeSpan.FromMinutes(_random.Next(3, 240));
}
