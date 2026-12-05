namespace Plataforma.AuthApi.Contracts;

/// <summary>Everything a studio member can manage, grouped by studio.</summary>
public sealed record StudioDashboardResponse(bool IsAdmin, IReadOnlyList<StudioDashboardStudioResponse> Studios);

public sealed record StudioDashboardStudioResponse(
    Guid StudioId,
    string Name,
    string Slug,
    string Role,
    bool CanManageMembers,
    IReadOnlyList<StudioDashboardGameResponse> Games,
    IReadOnlyList<StudioMemberResponse> Members);

public sealed record StudioDashboardGameResponse(
    string Slug,
    string Title,
    string? IconUrl,
    string Status,
    int PriceCents,
    int DiscountPercent,
    DateTimeOffset? DiscountStartsAtUtc,
    DateTimeOffset? DiscountEndsAtUtc,
    int ActiveDiscountPercent,
    int EffectivePriceCents,
    string? LatestVersion,
    string? ChangelogJson,
    StudioGameStatsResponse Stats,
    GameReviewSummaryResponse Reviews);

/// <summary>Paid sales come from wallet purchases; owners include free claims.</summary>
public sealed record StudioGameStatsResponse(
    int Sales30Days,
    int SalesTotal,
    int Owners,
    int Wishlists);

public sealed record StudioMemberResponse(Guid UserId, string PlayerName, string Role, DateTimeOffset AddedAtUtc);

/// <summary>New price and promotion. Dates are optional: no start = now, no end = until removed.</summary>
public sealed record UpdateGamePricingRequest(
    int PriceCents,
    int DiscountPercent,
    DateTimeOffset? DiscountStartsAtUtc,
    DateTimeOffset? DiscountEndsAtUtc);

public sealed record GamePriceChangeResponse(
    int PriceCents,
    int DiscountPercent,
    DateTimeOffset? DiscountStartsAtUtc,
    DateTimeOffset? DiscountEndsAtUtc,
    string ChangedBy,
    DateTimeOffset ChangedAtUtc);

/// <summary>Publishes a new version label with its patch notes (one line per highlight).</summary>
public sealed record PublishGameUpdateRequest(string? Version, IReadOnlyList<string>? Highlights, bool NotifyOwners = true);

public sealed record PublishGameUpdateResponse(string Version, string ChangelogJson, int NotifiedPlayers);

public sealed record AddStudioMemberRequest(string? PlayerName, string? Role);
