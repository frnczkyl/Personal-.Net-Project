namespace BidPit.Domain.Entities;

public enum AuctionStatus
{
    /// <summary>Created but not yet open for bids.</summary>
    Scheduled = 0,

    /// <summary>Open for bids. <see cref="Auction.EndsAt"/> is in the future.</summary>
    Live = 1,

    /// <summary>Past <see cref="Auction.EndsAt"/>, awaiting settlement by the background worker.</summary>
    Ended = 2,

    /// <summary>Settled: winner (or lack of one) recorded. Terminal state.</summary>
    Settled = 3,
}
