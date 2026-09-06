namespace BidPit.Infrastructure.Automation;

/// <summary>
/// Every piece of background automation is switchable, because integration tests
/// need a still world and production needs a moving one.
/// </summary>
public class AutomationOptions
{
    public const string SectionName = "Automation";

    /// <summary>Apply pending EF Core migrations at startup. On for container deploys
    /// where there is no separate migration step.</summary>
    public bool MigrateOnStartup { get; set; } = true;

    /// <summary>Seed categories and the demo catalogue if the database is empty.</summary>
    public bool SeedDemoData { get; set; } = true;

    /// <summary>Close and settle auctions whose end time has passed.</summary>
    public bool RunSettlement { get; set; } = true;

    /// <summary>Place automated bids so the site is never a wall of dead lots.</summary>
    public bool RunMarketMaker { get; set; } = true;

    /// <summary>Relist settled demo lots so there is always something live.</summary>
    public bool RunRecycler { get; set; } = true;

    public TimeSpan SettlementInterval { get; set; } = TimeSpan.FromSeconds(5);
    public TimeSpan MarketMakerInterval { get; set; } = TimeSpan.FromSeconds(9);
    public TimeSpan RecyclerInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The recycler tops the board back up to this many live lots.</summary>
    public int TargetLiveAuctions { get; set; } = 12;

    /// <summary>There must always be a lot closing inside this window, so a visitor
    /// arriving at any hour sees a countdown in its final minutes.</summary>
    public TimeSpan AlwaysClosingWithin { get; set; } = TimeSpan.FromMinutes(3);
}
