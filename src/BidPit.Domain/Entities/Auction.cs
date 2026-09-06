namespace BidPit.Domain.Entities;

public class Auction
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string ImageUrl { get; set; } = string.Empty;
    public string SellerName { get; set; } = string.Empty;

    public int CategoryId { get; set; }
    public Category? Category { get; set; }

    public decimal StartingPrice { get; set; }

    /// <summary>Price a bidder must beat to win. Denormalised from <see cref="Bids"/> so the
    /// browse page never has to aggregate.</summary>
    public decimal CurrentPrice { get; set; }

    /// <summary>Seller's hidden floor. Below this the item does not sell.</summary>
    public decimal? ReservePrice { get; set; }

    public int BidCount { get; set; }

    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public AuctionStatus Status { get; set; } = AuctionStatus.Scheduled;

    public string? WinningBidderId { get; set; }
    public string? WinningBidderName { get; set; }

    /// <summary>Optimistic concurrency token, bumped on every save by the DbContext.
    /// Two bids racing on the same auction: the loser sees a conflict and retries.</summary>
    public int Version { get; set; }

    /// <summary>Marks rows owned by the demo automation, so the recycler only ever
    /// relists its own auctions and never touches something a real user created.</summary>
    public bool IsDemoData { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<Bid> Bids { get; set; } = new List<Bid>();

    public bool HasMetReserve => ReservePrice is null || CurrentPrice >= ReservePrice.Value;

    public TimeSpan TimeRemaining(DateTimeOffset now) =>
        EndsAt > now ? EndsAt - now : TimeSpan.Zero;
}
