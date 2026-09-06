using BidPit.Domain.Bidding;
using BidPit.Infrastructure.Bidding;

namespace BidPit.Tests;

public class ProxyBiddingTests
{
    [Theory]
    [InlineData(10, 1)]
    [InlineData(24.99, 1)]
    [InlineData(25, 2.50)]
    [InlineData(99, 2.50)]
    [InlineData(100, 5)]
    [InlineData(4_999, 100)]
    [InlineData(9_000, 250)]
    public void Increment_steps_up_with_price(decimal price, decimal expected)
    {
        Assert.Equal(expected, BidIncrements.For(price));
    }

    [Fact]
    public async Task First_bid_opens_at_the_starting_price_not_the_bidders_ceiling()
    {
        using var h = new SqliteHarness();
        var lot = h.AddLot(startingPrice: 100m);

        var result = await h.NewBidService().PlaceBidAsync(lot, "ada", "ada", 500m);

        Assert.Equal(BidOutcome.Leading, result.Outcome);

        // The whole point of proxy bidding: a lone bidder pays the opening price,
        // never the maximum they were willing to go to.
        Assert.Equal(100m, result.CurrentPrice);
    }

    [Fact]
    public async Task Higher_ceiling_takes_the_lead_one_increment_above_the_beaten_ceiling()
    {
        using var h = new SqliteHarness();
        var svc = h.NewBidService();
        var lot = h.AddLot(startingPrice: 100m);

        await svc.PlaceBidAsync(lot, "ada", "ada", 200m);
        var result = await svc.PlaceBidAsync(lot, "bo", "bo", 400m);

        Assert.Equal(BidOutcome.Leading, result.Outcome);
        Assert.Equal("bo", result.LeaderName);

        // Ada's ceiling was 200 and the increment at that price is 5.
        Assert.Equal(205m, result.CurrentPrice);
    }

    [Fact]
    public async Task Standing_proxy_defends_and_the_challenger_is_outbid()
    {
        using var h = new SqliteHarness();
        var svc = h.NewBidService();
        var lot = h.AddLot(startingPrice: 100m);

        await svc.PlaceBidAsync(lot, "ada", "ada", 400m);
        var result = await svc.PlaceBidAsync(lot, "bo", "bo", 200m);

        Assert.Equal(BidOutcome.Outbid, result.Outcome);
        Assert.Equal("ada", result.LeaderName);

        // Ada's proxy rises only far enough to clear Bo, keeping the rest of her ceiling hidden.
        Assert.Equal(205m, result.CurrentPrice);
    }

    [Fact]
    public async Task Defending_proxy_never_exceeds_its_own_ceiling()
    {
        using var h = new SqliteHarness();
        var svc = h.NewBidService();
        var lot = h.AddLot(startingPrice: 100m);

        await svc.PlaceBidAsync(lot, "ada", "ada", 203m);
        var result = await svc.PlaceBidAsync(lot, "bo", "bo", 200m);

        Assert.Equal("ada", result.LeaderName);

        // One increment over 200 would be 205, above Ada's 203 ceiling, so she stops at 203.
        Assert.Equal(203m, result.CurrentPrice);
    }

    [Fact]
    public async Task Leader_cannot_rebid_below_their_own_standing_ceiling()
    {
        using var h = new SqliteHarness();
        var svc = h.NewBidService();
        var lot = h.AddLot(startingPrice: 100m);

        await svc.PlaceBidAsync(lot, "ada", "ada", 400m);
        var result = await svc.PlaceBidAsync(lot, "ada", "ada", 300m);

        Assert.Equal(BidOutcome.Rejected, result.Outcome);
    }

    [Fact]
    public async Task Bid_below_the_minimum_increment_is_rejected()
    {
        using var h = new SqliteHarness();
        var svc = h.NewBidService();
        var lot = h.AddLot(startingPrice: 100m);

        await svc.PlaceBidAsync(lot, "ada", "ada", 100m);
        var result = await svc.PlaceBidAsync(lot, "bo", "bo", 102m);

        Assert.Equal(BidOutcome.Rejected, result.Outcome);
        Assert.Equal(105m, result.NextValidBid);
    }

    [Fact]
    public async Task Beaten_proxy_is_written_to_history_so_the_price_jump_is_explained()
    {
        using var h = new SqliteHarness();
        var svc = h.NewBidService();
        var lot = h.AddLot(startingPrice: 100m);

        await svc.PlaceBidAsync(lot, "ada", "ada", 200m);
        await svc.PlaceBidAsync(lot, "bo", "bo", 400m);

        var history = h.GetBids(lot);

        Assert.Contains(history, b => b.BidderName == "ada" && b.IsProxyBid && b.Amount == 200m);
    }
}
