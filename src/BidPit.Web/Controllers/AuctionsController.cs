using BidPit.Domain.Bidding;
using BidPit.Domain.Entities;
using BidPit.Infrastructure.Bidding;
using BidPit.Infrastructure.Data;
using BidPit.Web.Identity;
using BidPit.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BidPit.Web.Controllers;

public class AuctionsController(
    IDbContextFactory<BidPitDbContext> dbFactory,
    IBidService bids,
    TimeProvider clock) : Controller
{
    public async Task<IActionResult> Index(string? category, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();

        var query = db.Auctions
            .Include(a => a.Category)
            .Where(a => a.Status == AuctionStatus.Live && a.EndsAt > now);

        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(a => a.Category!.Slug == category);
        }

        var lots = await query
            .OrderBy(a => a.EndsAt)
            .Select(a => new LotSummary(
                a.Id,
                a.Title,
                a.Slug,
                a.ImageUrl,
                a.Category!.Name,
                a.CurrentPrice,
                a.BidCount,
                a.EndsAt,
                a.WinningBidderName,
                a.ReservePrice != null,
                a.ReservePrice == null || a.CurrentPrice >= a.ReservePrice))
            .ToListAsync(ct);

        var categories = await db.Categories.OrderBy(c => c.Name).ToListAsync(ct);
        var totalLive = await db.Auctions
            .CountAsync(a => a.Status == AuctionStatus.Live && a.EndsAt > now, ct);

        DemoBidder.Resolve(HttpContext);

        return View(new BrowseViewModel(lots, categories, category, totalLive));
    }

    public async Task<IActionResult> Details(string slug, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var auction = await db.Auctions
            .Include(a => a.Category)
            .FirstOrDefaultAsync(a => a.Slug == slug, ct);

        if (auction is null)
        {
            return NotFound();
        }

        var bidder = DemoBidder.Resolve(HttpContext);

        return View(await BuildDetailAsync(db, auction, bidder, ct));
    }

    /// <summary>
    /// AJAX target for the bid form. Returns the re-rendered bid panel rather than JSON,
    /// so the server stays the single source of truth for how a bid state looks and
    /// jQuery only has to swap one block of markup.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PlaceBid(int id, decimal maxAmount, CancellationToken ct)
    {
        var bidder = DemoBidder.Resolve(HttpContext);
        var result = await bids.PlaceBidAsync(id, bidder, bidder, maxAmount, isBot: false, ct);

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var auction = await db.Auctions
            .Include(a => a.Category)
            .FirstOrDefaultAsync(a => a.Id == id, ct);

        if (auction is null)
        {
            return NotFound();
        }

        ViewBag.BidResult = result;

        return PartialView("_BidPanel", await BuildDetailAsync(db, auction, bidder, ct));
    }

    /// <summary>Polled by every open tab to keep prices and countdowns honest.</summary>
    [HttpGet]
    public async Task<IActionResult> Live(string ids, CancellationToken ct)
    {
        var wanted = (ids ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => int.TryParse(x, out var n) ? n : 0)
            .Where(x => x > 0)
            .Distinct()
            .Take(60)
            .ToArray();

        if (wanted.Length == 0)
        {
            return Json(Array.Empty<LiveState>());
        }

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var states = await db.Auctions
            .Where(a => wanted.Contains(a.Id))
            .Select(a => new
            {
                a.Id,
                a.CurrentPrice,
                a.BidCount,
                a.WinningBidderName,
                a.EndsAt,
                a.Status,
                a.ReservePrice,
            })
            .ToListAsync(ct);

        return Json(states.Select(a => new LiveState(
            a.Id,
            a.CurrentPrice,
            BidIncrements.NextValidBid(a.CurrentPrice, a.BidCount),
            a.BidCount,
            a.WinningBidderName,
            a.EndsAt.ToUnixTimeMilliseconds(),
            a.Status.ToString(),
            a.ReservePrice is null || a.CurrentPrice >= a.ReservePrice)));
    }

    [Route("/error")]
    public IActionResult Error() => View("Error");

    private static async Task<LotDetailViewModel> BuildDetailAsync(
        BidPitDbContext db,
        Auction auction,
        string bidder,
        CancellationToken ct)
    {
        var recent = await db.Bids
            .Where(b => b.AuctionId == auction.Id)
            .OrderByDescending(b => b.PlacedAt)
            .ThenByDescending(b => b.Id)
            .Take(12)
            .ToListAsync(ct);

        return new LotDetailViewModel(
            auction,
            recent,
            BidIncrements.NextValidBid(auction.CurrentPrice, auction.BidCount),
            bidder,
            auction.WinningBidderId == bidder);
    }
}
