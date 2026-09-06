namespace BidPit.Domain.Entities;

public class Bid
{
    public int Id { get; set; }

    public int AuctionId { get; set; }
    public Auction? Auction { get; set; }

    public string BidderId { get; set; } = string.Empty;
    public string BidderName { get; set; } = string.Empty;

    /// <summary>The amount actually committed to the auction right now.</summary>
    public decimal Amount { get; set; }

    /// <summary>The bidder's secret ceiling. The proxy engine raises <see cref="Amount"/>
    /// up to this value automatically when someone outbids them.</summary>
    public decimal MaxAmount { get; set; }

    /// <summary>True when the proxy engine placed this on the bidder's behalf,
    /// rather than the bidder submitting it directly.</summary>
    public bool IsProxyBid { get; set; }

    /// <summary>True for bids placed by the demo market-maker, so they can be
    /// labelled honestly in the UI rather than passed off as real activity.</summary>
    public bool IsBot { get; set; }

    public DateTimeOffset PlacedAt { get; set; } = DateTimeOffset.UtcNow;
}
