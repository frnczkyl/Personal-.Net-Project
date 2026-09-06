namespace BidPit.Domain.Bidding;

/// <summary>Tunable house rules, kept in one place so tests and the UI agree with the engine.</summary>
public static class AuctionRules
{
    /// <summary>A bid landing inside this window of the close pushes the end time out.
    /// Stops snipers winning on latency alone and keeps the demo permanently live.</summary>
    public static readonly TimeSpan AntiSnipeWindow = TimeSpan.FromSeconds(30);

    /// <summary>How far the close is pushed out when a bid trips the anti-snipe window.</summary>
    public static readonly TimeSpan AntiSnipeExtension = TimeSpan.FromMinutes(2);

    /// <summary>How many times a concurrency conflict is retried before the bidder is
    /// told to try again. Writers queue on a row lock rather than spinning, so conflicts
    /// are rare and a small budget is enough; see BidService for why.</summary>
    public const int MaxConcurrencyRetries = 8;

    public static bool TripsAntiSnipe(DateTimeOffset endsAt, DateTimeOffset now) =>
        endsAt - now <= AntiSnipeWindow;
}
