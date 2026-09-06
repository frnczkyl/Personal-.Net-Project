using System.Globalization;
using BidPit.Domain.Bidding;
using BidPit.Domain.Entities;
using BidPit.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BidPit.Infrastructure.Bidding;

/// <summary>
/// The heart of the app. Every bid goes through here, including the ones the
/// market-maker places, so there is exactly one implementation of the rules.
/// </summary>
public class BidService(
    IDbContextFactory<BidPitDbContext> dbFactory,
    TimeProvider clock,
    ILogger<BidService> logger) : IBidService
{
    /// <summary>
    /// Prices in service-layer messages are formatted against a fixed culture. A
    /// developer machine set to another locale would otherwise quote bidders a
    /// different currency symbol from the one the rest of the site shows.
    /// </summary>
    private static readonly CultureInfo Money = CultureInfo.GetCultureInfo("en-US");

    public async Task<BidResult> PlaceBidAsync(
        int auctionId,
        string bidderId,
        string bidderName,
        decimal maxAmount,
        bool isBot = false,
        CancellationToken ct = default)
    {
        // Bids on one hot lot are the definition of write contention, so writers take a
        // lock on the auction row and queue. Pure optimistic retrying was tried first and
        // does not survive this: with N writers spinning on one row only one wins per
        // round, so the Nth writer needs O(N) attempts and exhausts any sane budget. See
        // ConcurrentBiddingTests, which is what caught it.
        //
        // The lock is narrow. It covers one row for the length of one bid, and readers -
        // the browse page, the live poll - never take it.
        //
        // The Version token is kept as a backstop rather than removed: it still guards the
        // SQLite path, which has no row locks, and any write that reaches SaveChanges on
        // stale state for a reason the lock does not cover.
        for (var attempt = 1; attempt <= AuctionRules.MaxConcurrencyRetries; attempt++)
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            await LockAuctionRowAsync(db, auctionId, ct);

            var auction = await db.Auctions
                .FirstOrDefaultAsync(a => a.Id == auctionId, ct);

            if (auction is null)
            {
                return Rejected(
                    "That auction no longer exists.",
                    BidRejectionReason.AuctionNotFound,
                    attempt);
            }

            var now = clock.GetUtcNow();

            if (auction.Status != AuctionStatus.Live || now >= auction.EndsAt)
            {
                return Rejected(
                    "Bidding on this lot has closed.",
                    BidRejectionReason.AuctionClosed,
                    attempt,
                    auction);
            }

            var minimum = BidIncrements.NextValidBid(auction.CurrentPrice, auction.BidCount);
            if (maxAmount < minimum)
            {
                return Rejected(
                    $"Your maximum must be at least {minimum.ToString("C0", Money)} to bid on this lot.",
                    BidRejectionReason.BelowMinimum,
                    attempt,
                    auction);
            }

            // Only the standing leader matters, so ask the database for that one row
            // rather than pulling the whole bid history into memory on every bid.
            var standing = await db.Bids
                .Where(b => b.AuctionId == auctionId)
                .OrderByDescending(b => b.MaxAmount)
                .ThenBy(b => b.PlacedAt)
                .FirstOrDefaultAsync(ct);

            if (standing is not null && standing.BidderId == bidderId && maxAmount <= standing.MaxAmount)
            {
                return Rejected(
                    "You are already the highest bidder. Raise your maximum to bid again.",
                    BidRejectionReason.AlreadyLeading,
                    attempt,
                    auction);
            }

            var settlement = Resolve(auction, standing, bidderId, bidderName, maxAmount, isBot, now);

            db.Bids.AddRange(settlement.NewBids);
            auction.CurrentPrice = settlement.Price;
            auction.BidCount += settlement.NewBids.Count;
            auction.WinningBidderId = settlement.LeaderId;
            auction.WinningBidderName = settlement.LeaderName;

            // Anti-snipe: a late bid pushes the close out, so winning is about price
            // rather than who has the shortest network round-trip.
            var extended = AuctionRules.TripsAntiSnipe(auction.EndsAt, now);
            if (extended)
            {
                auction.EndsAt = now + AuctionRules.AntiSnipeExtension;
            }

            try
            {
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Someone else bid on this auction between our read and our write.
                // Their bid is now part of the state; re-read and re-apply ours against it.
                logger.LogInformation(
                    "Concurrency conflict on auction {AuctionId}, attempt {Attempt}",
                    auctionId,
                    attempt);

                // Backoff with jitter, so conflicting writers do not re-collide in step.
                await Task.Delay(BackoffFor(attempt), clock, ct);
                continue;
            }

            var leading = settlement.LeaderId == bidderId;

            return new BidResult(
                leading ? BidOutcome.Leading : BidOutcome.Outbid,
                leading
                    ? "You are the highest bidder."
                    : $"{settlement.LeaderName} holds a higher maximum, so you have been outbid.",
                auction.CurrentPrice,
                BidIncrements.NextValidBid(auction.CurrentPrice, auction.BidCount),
                settlement.LeaderName,
                auction.BidCount,
                auction.EndsAt,
                extended,
                attempt);
        }

        logger.LogWarning(
            "Gave up on auction {AuctionId} after {Retries} concurrency retries",
            auctionId,
            AuctionRules.MaxConcurrencyRetries);

        return Rejected(
            "This lot is moving fast right now. Please try again.",
            BidRejectionReason.Contention,
            AuctionRules.MaxConcurrencyRetries);
    }

    /// <summary>
    /// Takes a row-level write lock on the auction for the rest of the transaction, so
    /// concurrent bidders on the same lot queue rather than colliding and retrying.
    /// Only writers block; the browse page and the live poll never take this lock.
    ///
    /// SQLite has no row locks and serialises writers on its own, so there this is a
    /// no-op and the Version token carries the correctness.
    /// </summary>
    private static async Task LockAuctionRowAsync(
        BidPitDbContext db,
        int auctionId,
        CancellationToken ct)
    {
        if (db.Database.IsSqlite())
        {
            return;
        }

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"Auctions\" WHERE \"Id\" = {auctionId} FOR UPDATE",
            ct);
    }

    /// <summary>
    /// Exponential backoff with jitter. Without the jitter, writers that collided once
    /// wake together and collide again in lockstep.
    /// </summary>
    private static TimeSpan BackoffFor(int attempt)
    {
        var baseDelay = 4 * Math.Pow(2, Math.Min(attempt - 1, 5));

        return TimeSpan.FromMilliseconds(baseDelay + (Random.Shared.NextDouble() * baseDelay));
    }

    private sealed record Settlement(decimal Price, string LeaderId, string LeaderName, List<Bid> NewBids);

    /// <summary>
    /// Proxy-bid resolution. The challenger's ceiling is never revealed and never fully
    /// charged: the price settles one increment above whichever ceiling loses, capped by
    /// the ceiling that wins.
    /// </summary>
    private static Settlement Resolve(
        Auction auction,
        Bid? standing,
        string bidderId,
        string bidderName,
        decimal maxAmount,
        bool isBot,
        DateTimeOffset now)
    {
        var challenger = new Bid
        {
            AuctionId = auction.Id,
            BidderId = bidderId,
            BidderName = bidderName,
            MaxAmount = maxAmount,
            IsBot = isBot,
            PlacedAt = now,
        };

        // First bid on the lot: it opens at the starting price, not at the bidder's ceiling.
        if (standing is null)
        {
            challenger.Amount = auction.StartingPrice;
            return new Settlement(auction.StartingPrice, bidderId, bidderName, [challenger]);
        }

        var increment = BidIncrements.For(auction.CurrentPrice);
        var newBids = new List<Bid> { challenger };

        if (maxAmount > standing.MaxAmount)
        {
            // Challenger takes the lead. They pay one increment over the old ceiling,
            // never more than their own ceiling.
            var price = Math.Min(maxAmount, standing.MaxAmount + increment);
            challenger.Amount = price;

            // Record the beaten proxy at its ceiling so the history explains the jump
            // rather than showing an unexplained leap in price.
            if (standing.Amount < standing.MaxAmount)
            {
                newBids.Add(new Bid
                {
                    AuctionId = auction.Id,
                    BidderId = standing.BidderId,
                    BidderName = standing.BidderName,
                    Amount = standing.MaxAmount,
                    MaxAmount = standing.MaxAmount,
                    IsProxyBid = true,
                    IsBot = standing.IsBot,
                    PlacedAt = now,
                });
            }

            return new Settlement(price, bidderId, bidderName, newBids);
        }

        // Standing proxy holds. It rises just far enough to stay ahead of the challenger.
        var defended = Math.Min(standing.MaxAmount, maxAmount + increment);
        challenger.Amount = maxAmount;

        newBids.Add(new Bid
        {
            AuctionId = auction.Id,
            BidderId = standing.BidderId,
            BidderName = standing.BidderName,
            Amount = defended,
            MaxAmount = standing.MaxAmount,
            IsProxyBid = true,
            IsBot = standing.IsBot,
            PlacedAt = now,
        });

        return new Settlement(defended, standing.BidderId, standing.BidderName, newBids);
    }

    private static BidResult Rejected(
        string message,
        BidRejectionReason reason,
        int attempt,
        Auction? auction = null) =>
        new(
            BidOutcome.Rejected,
            message,
            auction?.CurrentPrice ?? 0m,
            auction is null ? 0m : BidIncrements.NextValidBid(auction.CurrentPrice, auction.BidCount),
            auction?.WinningBidderName,
            auction?.BidCount ?? 0,
            auction?.EndsAt ?? DateTimeOffset.MinValue,
            false,
            attempt,
            reason);
}
