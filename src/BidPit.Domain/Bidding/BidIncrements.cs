namespace BidPit.Domain.Bidding;

/// <summary>
/// Minimum step between bids, banded by current price. Mirrors how real auction
/// houses work: a $2 jump is meaningful on a $20 item and noise on a $2,000 one.
/// </summary>
public static class BidIncrements
{
    private static readonly (decimal UpTo, decimal Increment)[] Bands =
    [
        (25m,      1m),
        (100m,     2.50m),
        (250m,     5m),
        (500m,     10m),
        (1_000m,   25m),
        (2_500m,   50m),
        (5_000m,   100m),
        (decimal.MaxValue, 250m),
    ];

    public static decimal For(decimal currentPrice)
    {
        foreach (var (upTo, increment) in Bands)
        {
            if (currentPrice < upTo)
            {
                return increment;
            }
        }

        return Bands[^1].Increment;
    }

    /// <summary>Smallest amount that would be accepted as the next bid.</summary>
    public static decimal NextValidBid(decimal currentPrice, int bidCount) =>
        bidCount == 0 ? currentPrice : currentPrice + For(currentPrice);
}
