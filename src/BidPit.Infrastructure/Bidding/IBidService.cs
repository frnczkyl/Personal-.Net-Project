namespace BidPit.Infrastructure.Bidding;

public interface IBidService
{
    /// <param name="maxAmount">The bidder's ceiling, not the amount charged. The engine
    /// commits the smallest amount that takes the lead, exactly like eBay proxy bidding.</param>
    Task<BidResult> PlaceBidAsync(
        int auctionId,
        string bidderId,
        string bidderName,
        decimal maxAmount,
        bool isBot = false,
        CancellationToken ct = default);
}
