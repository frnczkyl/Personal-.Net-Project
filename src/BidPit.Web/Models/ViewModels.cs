using BidPit.Domain.Entities;

namespace BidPit.Web.Models;

public record LotSummary(
    int Id,
    string Title,
    string Slug,
    string ImageUrl,
    string CategoryName,
    decimal CurrentPrice,
    int BidCount,
    DateTimeOffset EndsAt,
    string? LeaderName,
    bool HasReserve,
    bool ReserveMet);

public record BrowseViewModel(
    IReadOnlyList<LotSummary> Lots,
    IReadOnlyList<Category> Categories,
    string? ActiveCategory,
    int TotalLive);

public record LotDetailViewModel(
    Auction Auction,
    IReadOnlyList<Bid> RecentBids,
    decimal NextValidBid,
    string BidderName,
    bool ViewerIsLeading);

/// <summary>Shape returned to the jQuery poller. Kept small: it is fetched every couple
/// of seconds by every open tab.</summary>
public record LiveState(
    int Id,
    decimal CurrentPrice,
    decimal NextValidBid,
    int BidCount,
    string? LeaderName,
    long EndsAtUnixMs,
    string Status,
    bool ReserveMet);
