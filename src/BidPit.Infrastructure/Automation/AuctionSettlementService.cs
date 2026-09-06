using BidPit.Domain.Entities;
using BidPit.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BidPit.Infrastructure.Automation;

/// <summary>
/// Closes auctions whose time is up and decides the outcome. Nothing about ending an
/// auction depends on a user being on the page, which is the whole point: the site
/// keeps working correctly when nobody is watching.
/// </summary>
public class AuctionSettlementService(
    IDbContextFactory<BidPitDbContext> dbFactory,
    TimeProvider clock,
    IOptions<AutomationOptions> options,
    ILogger<AuctionSettlementService> logger) : BackgroundService
{
    private readonly AutomationOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!_options.RunSettlement)
        {
            logger.LogInformation("Settlement worker disabled by configuration");
            return;
        }

        using var timer = new PeriodicTimer(_options.SettlementInterval, clock);

        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await CloseExpiredAsync(ct);
                await SettleClosedAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // One bad tick must not take the worker down for the life of the process.
                logger.LogError(ex, "Settlement tick failed");
            }
        }
    }

    private async Task CloseExpiredAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();

        var due = await db.Auctions
            .Where(a => a.Status == AuctionStatus.Live && a.EndsAt <= now)
            .ToListAsync(ct);

        if (due.Count == 0)
        {
            return;
        }

        foreach (var auction in due)
        {
            auction.Status = AuctionStatus.Ended;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A bid landed on one of these in the same instant, very likely tripping
            // anti-snipe and pushing the close out. The bid wins; we retry next tick.
            logger.LogInformation("Close skipped: auction changed mid-tick");
        }
    }

    private async Task SettleClosedAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var ended = await db.Auctions
            .Where(a => a.Status == AuctionStatus.Ended)
            .ToListAsync(ct);

        if (ended.Count == 0)
        {
            return;
        }

        foreach (var auction in ended)
        {
            var sold = auction.WinningBidderId is not null && auction.HasMetReserve;

            if (!sold)
            {
                // Either nobody bid, or the reserve was never met. Clear the provisional
                // leader so the UI does not imply a sale that did not happen.
                auction.WinningBidderId = null;
                auction.WinningBidderName = null;
            }

            auction.Status = AuctionStatus.Settled;

            logger.LogInformation(
                "Settled {Slug}: {Outcome} at {Price}",
                auction.Slug,
                sold ? $"sold to {auction.WinningBidderName}" : "unsold",
                auction.CurrentPrice);
        }

        await db.SaveChangesAsync(ct);
    }
}
