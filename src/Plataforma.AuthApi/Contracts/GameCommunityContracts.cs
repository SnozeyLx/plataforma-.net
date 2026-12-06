namespace Plataforma.AuthApi.Contracts;

/// <summary>Steam-style aggregate of a game's recommendations.</summary>
public sealed record GameReviewSummaryResponse(
    int TotalReviews,
    int PositiveReviews,
    int PositivePercent,
    string Label);

/// <summary>A review shown on the game page.</summary>
public sealed record GameReviewResponse(
    Guid ReviewId,
    string PlayerName,
    int ProfileIconId,
    bool IsRecommended,
    string Body,
    long PlaytimeSeconds,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    bool IsOwn,
    string? PlayedOn = null,
    int AuthorReviewCount = 0,
    int HelpfulCount = 0,
    int FunnyCount = 0,
    bool? ViewerHelpful = null,
    bool ViewerFunny = false);

/// <summary>A page of reviews plus the summary and the viewer's own review.</summary>
public sealed record GameReviewPageResponse(
    GameReviewSummaryResponse Summary,
    bool CanReview,
    GameReviewResponse? ViewerReview,
    IReadOnlyList<GameReviewResponse> Items,
    string? NextCursor,
    GameReviewSummaryResponse? RecentSummary = null,
    GameReviewSummaryResponse? WebGlSummary = null,
    GameReviewSummaryResponse? WindowsSummary = null);

/// <summary>
/// The viewer's reaction to a review: <c>Helpful</c> true/false/null (Útil? Sim/Não/sem voto) and <c>Funny</c>.
/// </summary>
public sealed record VoteGameReviewRequest(bool? Helpful, bool Funny);

/// <summary>Creates or replaces the viewer's review.</summary>
public sealed record UpsertGameReviewRequest(bool IsRecommended, string? Body);

/// <summary>A comment on the game page discussion.</summary>
public sealed record GameCommentResponse(
    Guid CommentId,
    string PlayerName,
    int ProfileIconId,
    string Body,
    bool AuthorOwnsGame,
    DateTimeOffset CreatedAtUtc,
    bool CanDelete,
    bool IsStudioPost = false);

/// <summary>A page of comments, newest first.</summary>
public sealed record GameCommentPageResponse(
    int TotalComments,
    IReadOnlyList<GameCommentResponse> Items,
    string? NextCursor);

/// <summary>Posts a new comment.</summary>
public sealed record CreateGameCommentRequest(string? Body);
