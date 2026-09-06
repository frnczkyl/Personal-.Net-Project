using BidPit.Domain.Entities;
using BidPit.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BidPit.Infrastructure.Automation;

public static class DemoDataSeeder
{
    /// <summary>
    /// Idempotent. Safe to run on every boot: it fills in what is missing and
    /// leaves anything that already exists alone.
    /// </summary>
    public static async Task<int> SeedAsync(
        BidPitDbContext db,
        TimeProvider clock,
        CancellationToken ct = default)
    {
        await EnsureCategoriesAsync(db, ct);

        if (await db.Auctions.AnyAsync(ct))
        {
            return 0;
        }

        var categories = await db.Categories.ToDictionaryAsync(c => c.Slug, ct);
        var now = clock.GetUtcNow();
        var added = 0;

        foreach (var (lot, index) in DemoCatalog.Lots.Select((lot, i) => (lot, i)))
        {
            db.Auctions.Add(new Auction
            {
                Title = lot.Title,
                Slug = Slugify(lot.Title),
                Description = lot.Description,
                ImageUrl = ImageUrlFor(lot.ImageSeed),
                SellerName = lot.SellerName,
                CategoryId = categories[lot.CategorySlug].Id,
                StartingPrice = lot.StartingPrice,
                CurrentPrice = lot.StartingPrice,
                ReservePrice = lot.ReservePrice,
                BidCount = 0,
                StartsAt = now,
                EndsAt = now + StaggeredDuration(index),
                Status = AuctionStatus.Live,
                IsDemoData = true,
                CreatedAt = now,
            });

            added++;
        }

        await db.SaveChangesAsync(ct);
        return added;
    }

    private static async Task EnsureCategoriesAsync(BidPitDbContext db, CancellationToken ct)
    {
        var existing = await db.Categories.Select(c => c.Slug).ToListAsync(ct);
        var missing = DemoCatalog.Categories.Where(c => !existing.Contains(c.Slug)).ToList();

        if (missing.Count == 0)
        {
            return;
        }

        db.Categories.AddRange(missing.Select(c => new Category { Slug = c.Slug, Name = c.Name }));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Close times are spread from minutes to days so the board always shows a mix of
    /// urgency, and the first lot is always seconds from closing.
    /// </summary>
    public static TimeSpan StaggeredDuration(int index) => index switch
    {
        0 => TimeSpan.FromMinutes(2),
        1 => TimeSpan.FromMinutes(7),
        2 => TimeSpan.FromMinutes(18),
        3 => TimeSpan.FromMinutes(45),
        4 => TimeSpan.FromHours(2),
        5 => TimeSpan.FromHours(6),
        6 => TimeSpan.FromHours(14),
        _ => TimeSpan.FromHours(24 + (index * 7)),
    };

    public static string ImageUrlFor(string seed) =>
        $"https://picsum.photos/seed/{seed}/800/600";

    public static string Slugify(string value)
    {
        var chars = value
            .ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-')
            .ToArray();

        var slug = new string(chars);

        while (slug.Contains("--"))
        {
            slug = slug.Replace("--", "-");
        }

        return slug.Trim('-');
    }
}
