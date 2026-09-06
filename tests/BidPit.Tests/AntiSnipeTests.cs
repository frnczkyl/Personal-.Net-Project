using BidPit.Domain.Bidding;

namespace BidPit.Tests;

public class AntiSnipeTests
{
    [Fact]
    public async Task Bid_inside_the_final_window_pushes_the_close_out()
    {
        using var h = new SqliteHarness();
        var lot = h.AddLot(startingPrice: 100m, endsIn: TimeSpan.FromSeconds(20));
        var originalEnd = h.GetLot(lot).EndsAt;

        var result = await h.NewBidService().PlaceBidAsync(lot, "ada", "ada", 150m);

        Assert.True(result.WasExtended);
        Assert.Equal(h.Clock.GetUtcNow() + AuctionRules.AntiSnipeExtension, result.EndsAt);
        Assert.True(result.EndsAt > originalEnd);
    }

    [Fact]
    public async Task Bid_outside_the_final_window_leaves_the_close_alone()
    {
        using var h = new SqliteHarness();
        var lot = h.AddLot(startingPrice: 100m, endsIn: TimeSpan.FromMinutes(10));
        var originalEnd = h.GetLot(lot).EndsAt;

        var result = await h.NewBidService().PlaceBidAsync(lot, "ada", "ada", 150m);

        Assert.False(result.WasExtended);
        Assert.Equal(originalEnd, result.EndsAt);
    }

    [Fact]
    public async Task Repeated_late_bids_keep_extending_so_a_sniper_cannot_win_on_timing()
    {
        using var h = new SqliteHarness();
        var svc = h.NewBidService();
        var lot = h.AddLot(startingPrice: 100m, endsIn: TimeSpan.FromSeconds(10));

        await svc.PlaceBidAsync(lot, "ada", "ada", 150m);

        // Jump to ten seconds before the new close and bid again.
        h.Clock.Advance(AuctionRules.AntiSnipeExtension - TimeSpan.FromSeconds(10));
        var second = await svc.PlaceBidAsync(lot, "bo", "bo", 400m);

        Assert.True(second.WasExtended);
        Assert.Equal(h.Clock.GetUtcNow() + AuctionRules.AntiSnipeExtension, second.EndsAt);
    }

    [Fact]
    public async Task Bidding_after_the_close_is_rejected()
    {
        using var h = new SqliteHarness();
        var lot = h.AddLot(startingPrice: 100m, endsIn: TimeSpan.FromMinutes(1));

        h.Clock.Advance(TimeSpan.FromMinutes(2));

        var result = await h.NewBidService().PlaceBidAsync(lot, "ada", "ada", 150m);

        Assert.False(result.Accepted);
    }
}
