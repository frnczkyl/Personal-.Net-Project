namespace BidPit.Web.Identity;

/// <summary>
/// Zero-friction identity for the demo: a visitor gets a stable bidder handle from a
/// cookie on first request and can bid immediately. A reviewer who has to create an
/// account to see the interesting part of the site will simply not see it.
/// </summary>
public static class DemoBidder
{
    private const string CookieName = "bidpit_bidder";

    private static readonly string[] Adjectives =
    [
        "quiet", "brass", "amber", "north", "salt", "iron", "pale", "long",
        "still", "quick", "grey", "warm", "low", "high", "dry", "fair",
    ];

    private static readonly string[] Nouns =
    [
        "harbour", "lantern", "meadow", "pillar", "anchor", "thistle", "beacon",
        "furrow", "shutter", "gantry", "willow", "cinder", "quarry", "ledger",
    ];

    public static string Resolve(HttpContext http)
    {
        if (http.Request.Cookies.TryGetValue(CookieName, out var existing)
            && !string.IsNullOrWhiteSpace(existing)
            && existing.Length <= 40)
        {
            return existing;
        }

        var handle = Generate();

        http.Response.Cookies.Append(CookieName, handle, new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddDays(30),
        });

        // Make it readable in the same request that created it, not only the next one.
        http.Items[CookieName] = handle;

        return handle;
    }

    private static string Generate()
    {
        var adjective = Adjectives[Random.Shared.Next(Adjectives.Length)];
        var noun = Nouns[Random.Shared.Next(Nouns.Length)];

        return $"{adjective}_{noun}{Random.Shared.Next(10, 99)}";
    }
}
