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
    bool IsOwn);

/// <summary>A page of reviews plus the summary and the viewer's own review.</summary>
public sealed record GameReviewPageResponse(
    GameReviewSummaryResponse Summary,
    bool CanReview,
    GameReviewResponse? ViewerReview,
    IReadOnlyList<GameReviewResponse> Items,
    string? NextCursor);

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
    bool CanDelete);

/// <summary>A page of comments, newest first.</summary>
public sealed record GameCommentPageResponse(
    int TotalComments,
    IReadOnlyList<GameCommentResponse> Items,
    string? NextCursor);

/// <summary>Posts a new comment.</summary>
public sealed record CreateGameCommentRequest(string? Body);
