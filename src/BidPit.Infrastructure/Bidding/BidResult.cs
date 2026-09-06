namespace BidPit.Infrastructure.Bidding;

public enum BidOutcome
{
    /// <summary>Bid accepted and the bidder is now the standing leader.</summary>
    Leading,

    /// <summary>Bid accepted, but an existing proxy bid with a higher ceiling still leads.</summary>
    Outbid,

    /// <summary>Bid not recorded. <see cref="BidResult.Message"/> says why.</summary>
    Rejected,
}

/// <summary>
/// Why a bid was turned away. Worth distinguishing: a bid refused because the price
/// moved past the bidder's ceiling is the auction working correctly, whereas
/// <see cref="Contention"/> means the system failed to place a bid it should have
/// placed. Only the second is a defect, and tests assert on exactly that difference.
/// </summary>
public enum BidRejectionReason
{
    None,
    AuctionNotFound,
    AuctionClosed,

    /// <summary>The bidder's maximum was below the next valid bid.</summary>
    BelowMinimum,

    /// <summary>The bidder already holds the lead with an equal or higher ceiling.</summary>
    AlreadyLeading,

    /// <summary>The write kept losing to other writers until the retry budget ran out.</summary>
    Contention,
}

public record BidResult(
    BidOutcome Outcome,
    string Message,
    decimal CurrentPrice,
    decimal NextValidBid,
    string? LeaderName,
    int BidCount,
    DateTimeOffset EndsAt,
    bool WasExtended,
    int Attempts,
    BidRejectionReason RejectionReason = BidRejectionReason.None)
{
    public bool Accepted => Outcome is BidOutcome.Leading or BidOutcome.Outbid;
}
