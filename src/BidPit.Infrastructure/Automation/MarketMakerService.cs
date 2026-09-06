using BidPit.Domain.Bidding;
using BidPit.Domain.Entities;
using BidPit.Infrastructure.Bidding;
using BidPit.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BidPit.Infrastructure.Automation;

/// <summary>
/// Places automated bids so the board is always moving. A portfolio site gets visited
/// at odd hours by people who will not create an account, and an auction site with no
/// bidding on it demonstrates nothing.
///
/// These bids go through <see cref="IBidService"/> like any other, so the automation
/// exercises the real proxy and concurrency paths rather than writing rows behind them.
/// </summary>
public class MarketMakerService(
    IDbContextFactory<BidPitDbContext> dbFactory,
    IBidService bids,
    TimeProvider clock,
    IOptions<AutomationOptions> options,
    ILogger<MarketMakerService> logger) : BackgroundService
{
    private readonly AutomationOptions _options = options.Value;
    private readonly Random _random = new();

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!_options.RunMarketMaker)
        {
            logger.LogInformation("Market maker disabled by configuration");
            return;
        }

        using var timer = new PeriodicTimer(_options.MarketMakerInterval, clock);

        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await BidOnceAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Market maker tick failed");
            }
        }
    }

    private async Task BidOnceAsync(CancellationToken ct)
    {
        var target = await PickTargetAsync(ct);

        if (target is null)
        {
            return;
        }

        var bidder = DemoCatalog.BotBidders[_random.Next(DemoCatalog.BotBidders.Length)];

        // Never chase a lot the same bot already leads, or the board turns into one
        // name bidding against itself.
        if (target.WinningBidderName == bidder)
        {
            return;
        }

        var ceiling = CeilingFor(target);
        var result = await bids.PlaceBidAsync(target.Id, bidder, bidder, ceiling, isBot: true, ct);

        if (result.Accepted)
        {
            logger.LogInformation(
                "Market maker bid {Ceiling} on {Slug}, now {Price} to {Leader}",
                ceiling,
                target.Slug,
                result.CurrentPrice,
                result.LeaderName);
        }
    }

    /// <summary>
    /// Weighted toward lots closing soonest, so activity clusters where a visitor is
    /// most likely to be looking, the way real auction traffic does.
    /// </summary>
    private async Task<Auction?> PickTargetAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();

        var candidates = await db.Auctions
            .Where(a => a.Status == AuctionStatus.Live && a.EndsAt > now)
            .OrderBy(a => a.EndsAt)
            .Take(6)
            .ToListAsync(ct);

        if (candidates.Count == 0)
        {
            return null;
        }

        // Triangular weighting: index 0 is the most likely pick, the tail is rare.
        var pick = Math.Min(
            candidates.Count - 1,
            (int)Math.Floor(Math.Abs(_random.NextDouble() - _random.NextDouble()) * candidates.Count));

        return candidates[pick];
    }

    /// <summary>
    /// A ceiling that reads like a real bidder: usually a modest step, occasionally an
    /// aggressive one that triggers a visible proxy jump. Capped so the automation
    /// cannot run a lot to an absurd price overnight.
    /// </summary>
    private decimal CeilingFor(Auction auction)
    {
        var minimum = BidIncrements.NextValidBid(auction.CurrentPrice, auction.BidCount);
        var aggressive = _random.NextDouble() < 0.25;

        var steps = aggressive ? _random.Next(4, 12) : _random.Next(1, 4);
        var ceiling = minimum + (BidIncrements.For(auction.CurrentPrice) * steps);

        var cap = auction.StartingPrice * 4m;

        return Math.Max(minimum, Math.Min(ceiling, cap));
    }
}
