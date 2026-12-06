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

/// <summary>One "Modos de jogo" card on the store page.</summary>
public sealed record StorePageModeContent(string? Icon, string? Title, string? Text);

/// <summary>
/// Editorial content of the public game page (stored as JSON on the game). Every field is optional:
/// the portal falls back to defaults until the studio fills it in.
/// </summary>
public sealed record StorePageContent(
    string? Badge = null,
    string? Headline = null,
    string? MediaLabel = null,
    string? MediaUrl = null,
    IReadOnlyList<StorePageModeContent>? Modes = null,
    IReadOnlyList<string>? Highlights = null,
    IReadOnlyList<string>? Tags = null,
    string? AgeRating = null,
    string? Languages = null,
    string? Players = null,
    string? DownloadSizeWeb = null,
    string? DownloadSizePc = null);
