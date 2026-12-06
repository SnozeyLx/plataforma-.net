using Microsoft.EntityFrameworkCore;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Services;

/// <summary>
/// Reviews (recommendations by owners) and the public comment thread of a game's store page.
/// </summary>
public interface IGameCommunityService
{
    Task<ServiceResult<GameReviewPageResponse>> GetReviewsAsync(
        Guid? viewerUserId,
        string slug,
        string? filter,
        string? cursor,
        int limit,
        CancellationToken cancellationToken,
        string? sort = null,
        string? platform = null);

    Task<ServiceResult<GameReviewResponse>> VoteReviewAsync(
        Guid userId,
        string slug,
        Guid reviewId,
        VoteGameReviewRequest request,
        CancellationToken cancellationToken);

    Task<ServiceResult<GameReviewResponse>> UpsertReviewAsync(
        Guid userId,
        string slug,
        UpsertGameReviewRequest request,
        CancellationToken cancellationToken);

    Task<ServiceResult<bool>> DeleteReviewAsync(Guid userId, string slug, CancellationToken cancellationToken);

    Task<ServiceResult<GameCommentPageResponse>> GetCommentsAsync(
        Guid? viewerUserId,
        bool viewerIsAdmin,
        string slug,
        string? cursor,
        int limit,
        CancellationToken cancellationToken);

    Task<ServiceResult<GameCommentResponse>> CreateCommentAsync(
        Guid userId,
        string slug,
        CreateGameCommentRequest request,
        CancellationToken cancellationToken);

    Task<ServiceResult<bool>> DeleteCommentAsync(
        Guid userId,
        bool isAdmin,
        string slug,
        Guid commentId,
        CancellationToken cancellationToken);
}

/// <inheritdoc />
public sealed class GameCommunityService(PlatformDbContext database, TimeProvider timeProvider) : IGameCommunityService
{
    public const int ReviewMinLength = 10;
    public const int ReviewMaxLength = 4000;
    public const int CommentMaxLength = 1000;
    public static readonly TimeSpan CommentCooldown = TimeSpan.FromSeconds(20);
    public const int CommentsPerDayLimit = 30;
    public const int RecentReviewDays = 30;
    private const int MaxPageSize = 50;

    public async Task<ServiceResult<GameReviewPageResponse>> GetReviewsAsync(
        Guid? viewerUserId,
        string slug,
        string? filter,
        string? cursor,
        int limit,
        CancellationToken cancellationToken,
        string? sort = null,
        string? platform = null)
    {
        var gameId = await FindPublishedGameIdAsync(slug, cancellationToken);
        if (gameId is null)
        {
            return ServiceResult<GameReviewPageResponse>.Fail(ServiceResultStatus.NotFound, "Jogo não encontrado.");
        }

        var visibleReviews =
            from review in database.GameReviews.AsNoTracking()
            join user in database.Users.AsNoTracking() on review.UserId equals user.Id
            where review.GameId == gameId.Value && user.DeactivatedAtUtc == null
            select review;

        var counts = await visibleReviews
            .GroupBy(review => review.IsRecommended)
            .Select(group => new { Recommended = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var positive = counts.Where(c => c.Recommended).Sum(c => c.Count);
        var total = counts.Sum(c => c.Count);

        // Recentes (30 dias) e divisão pela plataforma onde o autor jogou por último (selo "Jogou no navegador/PC").
        var recentSince = timeProvider.GetUtcNow().UtcDateTime.AddDays(-RecentReviewDays);
        var recentCounts = await visibleReviews
            .Where(review => review.CreatedAtUtc >= recentSince)
            .GroupBy(review => review.IsRecommended)
            .Select(group => new { Recommended = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var platformCounts = await (
                from review in visibleReviews
                join entitlement in database.GameEntitlements.AsNoTracking()
                    on new { review.UserId, review.GameId } equals new { entitlement.UserId, entitlement.GameId }
                where entitlement.LastLaunchedPlatform != null
                group review by new { entitlement.LastLaunchedPlatform, review.IsRecommended } into grouped
                select new { grouped.Key.LastLaunchedPlatform, grouped.Key.IsRecommended, Count = grouped.Count() })
            .ToListAsync(cancellationToken);
        GameReviewSummaryResponse PlatformSummary(string name) => BuildSummary(
            platformCounts.Where(c => c.LastLaunchedPlatform == name).Sum(c => c.Count),
            platformCounts.Where(c => c.LastLaunchedPlatform == name && c.IsRecommended).Sum(c => c.Count));

        var filtered = filter?.Trim().ToLowerInvariant() switch
        {
            "positive" => visibleReviews.Where(review => review.IsRecommended),
            "negative" => visibleReviews.Where(review => !review.IsRecommended),
            _ => visibleReviews
        };
        if (viewerUserId.HasValue)
        {
            filtered = filtered.Where(review => review.UserId != viewerUserId.Value);
        }

        var platformFilter = platform?.Trim().ToLowerInvariant() switch
        {
            "webgl" => "webgl",
            "windows" => "windows",
            _ => null
        };
        if (platformFilter is not null)
        {
            filtered = filtered.Where(review => database.GameEntitlements.Any(e =>
                e.UserId == review.UserId && e.GameId == review.GameId && e.LastLaunchedPlatform == platformFilter));
        }

        // "Mais úteis" (padrão): mais votos "Útil? Sim" primeiro; "recent": mais novas primeiro.
        var ordered = string.Equals(sort?.Trim(), "recent", StringComparison.OrdinalIgnoreCase)
            ? filtered.OrderByDescending(review => review.UpdatedAtUtc).ThenBy(review => review.Id)
            : filtered
                .OrderByDescending(review => database.GameReviewVotes.Count(v => v.ReviewId == review.Id && v.IsHelpful == true))
                .ThenByDescending(review => review.UpdatedAtUtc)
                .ThenBy(review => review.Id);

        var offset = ParseOffset(cursor);
        var pageSize = Math.Clamp(limit <= 0 ? 10 : limit, 1, MaxPageSize);
        var page = await ProjectReviews(ordered
                .Skip(offset)
                .Take(pageSize + 1), gameId.Value, viewerUserId)
            .ToListAsync(cancellationToken);

        GameReviewResponse? viewerReview = null;
        var canReview = false;
        if (viewerUserId.HasValue)
        {
            canReview = await database.GameEntitlements
                .AnyAsync(e => e.UserId == viewerUserId.Value && e.GameId == gameId.Value, cancellationToken);
            var own = await ProjectReviews(
                    database.GameReviews.AsNoTracking()
                        .Where(review => review.GameId == gameId.Value && review.UserId == viewerUserId.Value),
                    gameId.Value,
                    viewerUserId)
                .FirstOrDefaultAsync(cancellationToken);
            viewerReview = own is null ? null : ToReviewResponse(own, isOwn: true);
        }

        var items = page.Take(pageSize).Select(row => ToReviewResponse(row, isOwn: false)).ToArray();
        return ServiceResult<GameReviewPageResponse>.Ok(new GameReviewPageResponse(
            BuildSummary(total, positive),
            canReview,
            viewerReview,
            items,
            page.Count > pageSize ? (offset + pageSize).ToString() : null,
            BuildSummary(recentCounts.Sum(c => c.Count), recentCounts.Where(c => c.Recommended).Sum(c => c.Count)),
            PlatformSummary("webgl"),
            PlatformSummary("windows")));
    }

    public async Task<ServiceResult<GameReviewResponse>> VoteReviewAsync(
        Guid userId,
        string slug,
        Guid reviewId,
        VoteGameReviewRequest request,
        CancellationToken cancellationToken)
    {
        var gameId = await FindPublishedGameIdAsync(slug, cancellationToken);
        if (gameId is null)
        {
            return ServiceResult<GameReviewResponse>.Fail(ServiceResultStatus.NotFound, "Jogo não encontrado.");
        }

        var review = await database.GameReviews.AsNoTracking()
            .Where(r => r.Id == reviewId && r.GameId == gameId.Value)
            .Select(r => new { r.UserId })
            .FirstOrDefaultAsync(cancellationToken);
        if (review is null)
        {
            return ServiceResult<GameReviewResponse>.Fail(ServiceResultStatus.NotFound, "Avaliação não encontrada.");
        }

        if (review.UserId == userId)
        {
            return ServiceResult<GameReviewResponse>.Fail(ServiceResultStatus.Forbidden, "Você não pode votar na sua própria avaliação.");
        }

        // Two quick clicks may both see "no vote yet" (insert clashes on the unique key) or both remove it
        // (the second delete affects no row). The vote is a state, not an event: retry once on the fresh row.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await ApplyVoteAsync(userId, reviewId, request, cancellationToken);
                break;
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                database.ChangeTracker.Clear();
            }
        }

        var row = await ProjectReviews(
                database.GameReviews.AsNoTracking().Where(r => r.Id == reviewId),
                gameId.Value,
                userId)
            .FirstAsync(cancellationToken);
        return ServiceResult<GameReviewResponse>.Ok(ToReviewResponse(row, isOwn: false));
    }

    private async Task ApplyVoteAsync(Guid userId, Guid reviewId, VoteGameReviewRequest request, CancellationToken cancellationToken)
    {
        var vote = await database.GameReviewVotes
            .FirstOrDefaultAsync(v => v.ReviewId == reviewId && v.UserId == userId, cancellationToken);
        if (request.Helpful is null && !request.Funny)
        {
            if (vote is not null)
            {
                database.GameReviewVotes.Remove(vote);
            }
        }
        else
        {
            if (vote is null)
            {
                vote = new GameReviewVote { ReviewId = reviewId, UserId = userId };
                database.GameReviewVotes.Add(vote);
            }

            vote.IsHelpful = request.Helpful;
            vote.IsFunny = request.Funny;
            vote.UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task<ServiceResult<GameReviewResponse>> UpsertReviewAsync(
        Guid userId,
        string slug,
        UpsertGameReviewRequest request,
        CancellationToken cancellationToken)
    {
        var gameId = await FindPublishedGameIdAsync(slug, cancellationToken);
        if (gameId is null)
        {
            return ServiceResult<GameReviewResponse>.Fail(ServiceResultStatus.NotFound, "Jogo não encontrado.");
        }

        if (!await database.GameEntitlements.AnyAsync(e => e.UserId == userId && e.GameId == gameId.Value, cancellationToken))
        {
            return ServiceResult<GameReviewResponse>.Fail(
                ServiceResultStatus.Forbidden,
                "Só quem tem o jogo na biblioteca pode avaliá-lo.");
        }

        var body = NormalizeText(request.Body);
        if (body.Length < ReviewMinLength || body.Length > ReviewMaxLength)
        {
            return ServiceResult<GameReviewResponse>.Fail(
                ServiceResultStatus.ValidationFailed,
                $"A avaliação precisa ter entre {ReviewMinLength} e {ReviewMaxLength} caracteres.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var review = await database.GameReviews
            .FirstOrDefaultAsync(r => r.GameId == gameId.Value && r.UserId == userId, cancellationToken);
        var created = review is null;
        if (review is null)
        {
            review = new GameReview { GameId = gameId.Value, UserId = userId, CreatedAtUtc = now };
            database.GameReviews.Add(review);
        }

        review.IsRecommended = request.IsRecommended;
        review.Body = body;
        review.UpdatedAtUtc = now;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (created)
        {
            // A concurrent request created the review first (unique game+user); let the client retry as an edit.
            return ServiceResult<GameReviewResponse>.Fail(ServiceResultStatus.Conflict, "Sua avaliação já foi registrada.");
        }

        var row = await ProjectReviews(
                database.GameReviews.AsNoTracking().Where(r => r.Id == review.Id),
                gameId.Value,
                userId)
            .FirstAsync(cancellationToken);
        var response = ToReviewResponse(row, isOwn: true);
        return created ? ServiceResult<GameReviewResponse>.Created(response) : ServiceResult<GameReviewResponse>.Ok(response);
    }

    public async Task<ServiceResult<bool>> DeleteReviewAsync(Guid userId, string slug, CancellationToken cancellationToken)
    {
        var gameId = await FindPublishedGameIdAsync(slug, cancellationToken);
        if (gameId is null)
        {
            return ServiceResult<bool>.Fail(ServiceResultStatus.NotFound, "Jogo não encontrado.");
        }

        var deleted = await database.GameReviews
            .Where(r => r.GameId == gameId.Value && r.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        return deleted > 0
            ? ServiceResult<bool>.Ok(true)
            : ServiceResult<bool>.Fail(ServiceResultStatus.NotFound, "Você ainda não avaliou este jogo.");
    }

    public async Task<ServiceResult<GameCommentPageResponse>> GetCommentsAsync(
        Guid? viewerUserId,
        bool viewerIsAdmin,
        string slug,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var gameId = await FindPublishedGameIdAsync(slug, cancellationToken);
        if (gameId is null)
        {
            return ServiceResult<GameCommentPageResponse>.Fail(ServiceResultStatus.NotFound, "Jogo não encontrado.");
        }

        var comments =
            from comment in database.GameComments.AsNoTracking()
            join user in database.Users.AsNoTracking() on comment.UserId equals user.Id
            where comment.GameId == gameId.Value && user.DeactivatedAtUtc == null
            select new { comment, user };

        if (viewerUserId.HasValue)
        {
            // Hide the thread messages of players the viewer blocked (and of those who blocked the viewer).
            var viewer = viewerUserId.Value;
            comments = comments.Where(row => !database.UserBlocks.Any(block =>
                (block.BlockerUserId == viewer && block.BlockedUserId == row.comment.UserId) ||
                (block.BlockerUserId == row.comment.UserId && block.BlockedUserId == viewer)));
        }

        var total = await comments.CountAsync(cancellationToken);
        var offset = ParseOffset(cursor);
        var pageSize = Math.Clamp(limit <= 0 ? 20 : limit, 1, MaxPageSize);
        var page = await comments
            .OrderByDescending(row => row.comment.CreatedAtUtc)
            .ThenBy(row => row.comment.Id)
            .Skip(offset)
            .Take(pageSize + 1)
            .Select(row => new CommentRow(
                row.comment.Id,
                row.comment.UserId,
                row.user.PlayerName,
                row.user.ProfileIconId,
                row.comment.Body,
                row.comment.CreatedAtUtc,
                database.GameEntitlements.Any(e => e.UserId == row.comment.UserId && e.GameId == gameId.Value),
                database.Games.Any(g => g.Id == gameId.Value && g.StudioId != null
                    && database.StudioMembers.Any(m => m.StudioId == g.StudioId && m.UserId == row.comment.UserId))))
            .ToListAsync(cancellationToken);

        var items = page
            .Take(pageSize)
            .Select(row => ToCommentResponse(row, viewerUserId, viewerIsAdmin))
            .ToArray();
        return ServiceResult<GameCommentPageResponse>.Ok(new GameCommentPageResponse(
            total,
            items,
            page.Count > pageSize ? (offset + pageSize).ToString() : null));
    }

    public async Task<ServiceResult<GameCommentResponse>> CreateCommentAsync(
        Guid userId,
        string slug,
        CreateGameCommentRequest request,
        CancellationToken cancellationToken)
    {
        var gameId = await FindPublishedGameIdAsync(slug, cancellationToken);
        if (gameId is null)
        {
            return ServiceResult<GameCommentResponse>.Fail(ServiceResultStatus.NotFound, "Jogo não encontrado.");
        }

        var body = NormalizeText(request.Body);
        if (body.Length == 0 || body.Length > CommentMaxLength)
        {
            return ServiceResult<GameCommentResponse>.Fail(
                ServiceResultStatus.ValidationFailed,
                $"O comentário precisa ter entre 1 e {CommentMaxLength} caracteres.");
        }

        var author = await database.Users.AsNoTracking()
            .Where(user => user.Id == userId && user.DeactivatedAtUtc == null)
            .Select(user => new { user.PlayerName, user.ProfileIconId })
            .FirstOrDefaultAsync(cancellationToken);
        if (author is null)
        {
            return ServiceResult<GameCommentResponse>.Fail(ServiceResultStatus.Forbidden, "Conta indisponível.");
        }

        if (string.IsNullOrWhiteSpace(author.PlayerName))
        {
            return ServiceResult<GameCommentResponse>.Fail(
                ServiceResultStatus.ValidationFailed,
                "Defina seu nome de jogador antes de comentar.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var dayAgo = now.AddDays(-1);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        // Lock the author's row first, so parallel posts (double click, two tabs) run the cooldown and daily-limit
        // checks one after another instead of all passing on the same snapshot.
        await database.Users
            .Where(user => user.Id == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.ConcurrencyStamp, user => user.ConcurrencyStamp), cancellationToken);
        var recent = await database.GameComments.AsNoTracking()
            .Where(c => c.UserId == userId && c.CreatedAtUtc > dayAgo)
            .OrderByDescending(c => c.CreatedAtUtc)
            .Select(c => new { c.Id, c.GameId, c.Body, c.CreatedAtUtc })
            .ToListAsync(cancellationToken);
        var latest = recent.FirstOrDefault();
        if (latest is not null && latest.GameId == gameId.Value && latest.Body == body && now - latest.CreatedAtUtc < CommentCooldown)
        {
            // The same comment sent twice in a row is a repeat of one post: answer with the one already saved.
            await transaction.CommitAsync(cancellationToken);
            return ServiceResult<GameCommentResponse>.Created(
                await BuildOwnCommentResponseAsync(latest.Id, latest.CreatedAtUtc, userId, gameId.Value, author.PlayerName, author.ProfileIconId, body, cancellationToken));
        }

        if (recent.Count >= CommentsPerDayLimit)
        {
            return ServiceResult<GameCommentResponse>.Fail(
                ServiceResultStatus.Conflict,
                "Você atingiu o limite de comentários de hoje. Tente novamente amanhã.");
        }

        if (latest is not null && now - latest.CreatedAtUtc < CommentCooldown)
        {
            return ServiceResult<GameCommentResponse>.Fail(
                ServiceResultStatus.Conflict,
                "Aguarde alguns segundos antes de comentar de novo.");
        }

        var comment = new GameComment { GameId = gameId.Value, UserId = userId, Body = body, CreatedAtUtc = now };
        database.GameComments.Add(comment);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return ServiceResult<GameCommentResponse>.Created(
            await BuildOwnCommentResponseAsync(comment.Id, now, userId, gameId.Value, author.PlayerName, author.ProfileIconId, body, cancellationToken));
    }

    private async Task<GameCommentResponse> BuildOwnCommentResponseAsync(
        Guid commentId,
        DateTime createdAtUtc,
        Guid userId,
        Guid gameId,
        string? playerName,
        int profileIconId,
        string body,
        CancellationToken cancellationToken)
    {
        var ownsGame = await database.GameEntitlements
            .AnyAsync(e => e.UserId == userId && e.GameId == gameId, cancellationToken);
        var isDeveloper = await database.Games.AnyAsync(g => g.Id == gameId && g.StudioId != null
            && database.StudioMembers.Any(m => m.StudioId == g.StudioId && m.UserId == userId), cancellationToken);
        return ToCommentResponse(
            new CommentRow(commentId, userId, playerName, profileIconId, body, createdAtUtc, ownsGame, isDeveloper),
            userId,
            viewerIsAdmin: false);
    }

    public async Task<ServiceResult<bool>> DeleteCommentAsync(
        Guid userId,
        bool isAdmin,
        string slug,
        Guid commentId,
        CancellationToken cancellationToken)
    {
        var gameId = await FindPublishedGameIdAsync(slug, cancellationToken);
        if (gameId is null)
        {
            return ServiceResult<bool>.Fail(ServiceResultStatus.NotFound, "Jogo não encontrado.");
        }

        var comment = await database.GameComments
            .FirstOrDefaultAsync(c => c.Id == commentId && c.GameId == gameId.Value, cancellationToken);
        if (comment is null)
        {
            return ServiceResult<bool>.Fail(ServiceResultStatus.NotFound, "Comentário não encontrado.");
        }

        if (comment.UserId != userId && !isAdmin)
        {
            return ServiceResult<bool>.Fail(ServiceResultStatus.Forbidden, "Você só pode apagar seus próprios comentários.");
        }

        database.GameComments.Remove(comment);
        await database.SaveChangesAsync(cancellationToken);
        return ServiceResult<bool>.Ok(true);
    }

    /// <summary>Steam-like wording for the share of positive reviews.</summary>
    public static GameReviewSummaryResponse BuildSummary(int total, int positive)
    {
        if (total == 0)
        {
            return new GameReviewSummaryResponse(0, 0, 0, "Sem avaliações");
        }

        var percent = (int)Math.Round(positive * 100.0 / total, MidpointRounding.AwayFromZero);
        var label = percent switch
        {
            >= 95 when total >= 50 => "Extremamente positivas",
            >= 80 when total >= 50 => "Muito positivas",
            >= 80 => "Positivas",
            >= 70 => "Majoritariamente positivas",
            >= 40 => "Neutras",
            >= 20 => "Majoritariamente negativas",
            _ when total >= 50 => "Muito negativas",
            _ => "Negativas"
        };
        return new GameReviewSummaryResponse(total, positive, percent, label);
    }

    private IQueryable<ReviewRow> ProjectReviews(IQueryable<GameReview> reviews, Guid gameId, Guid? viewerUserId) =>
        from review in reviews
        join user in database.Users on review.UserId equals user.Id
        let viewerVote = database.GameReviewVotes
            .FirstOrDefault(v => viewerUserId != null && v.ReviewId == review.Id && v.UserId == viewerUserId)
        select new ReviewRow(
            review.Id,
            user.PlayerName,
            user.ProfileIconId,
            review.IsRecommended,
            review.Body,
            database.GamePlayerProgress
                .Where(p => p.UserId == review.UserId && p.GameId == gameId)
                .Select(p => (long?)p.TotalPlaytimeSeconds)
                .FirstOrDefault() ?? 0,
            review.CreatedAtUtc,
            review.UpdatedAtUtc,
            database.GameEntitlements
                .Where(e => e.UserId == review.UserId && e.GameId == gameId)
                .Select(e => e.LastLaunchedPlatform)
                .FirstOrDefault(),
            database.GameReviews.Count(r => r.UserId == review.UserId),
            database.GameReviewVotes.Count(v => v.ReviewId == review.Id && v.IsHelpful == true),
            database.GameReviewVotes.Count(v => v.ReviewId == review.Id && v.IsFunny),
            viewerVote == null ? null : viewerVote.IsHelpful,
            viewerVote != null && viewerVote.IsFunny);

    private static GameReviewResponse ToReviewResponse(ReviewRow row, bool isOwn) =>
        new(
            row.Id,
            row.PlayerName ?? "Jogador",
            row.ProfileIconId,
            row.IsRecommended,
            row.Body,
            row.PlaytimeSeconds,
            AsUtc(row.CreatedAtUtc),
            AsUtc(row.UpdatedAtUtc),
            isOwn,
            row.PlayedOn,
            row.AuthorReviewCount,
            row.HelpfulCount,
            row.FunnyCount,
            row.ViewerHelpful,
            row.ViewerFunny);

    private static GameCommentResponse ToCommentResponse(CommentRow row, Guid? viewerUserId, bool viewerIsAdmin) =>
        new(
            row.Id,
            row.PlayerName ?? "Jogador",
            row.ProfileIconId,
            row.Body,
            row.AuthorOwnsGame,
            AsUtc(row.CreatedAtUtc),
            viewerIsAdmin || (viewerUserId.HasValue && viewerUserId.Value == row.UserId),
            row.IsStudioPost);

    private async Task<Guid?> FindPublishedGameIdAsync(string slug, CancellationToken cancellationToken)
    {
        var normalized = slug.Trim();
        return await database.Games.AsNoTracking()
            .Where(game => game.Slug == normalized && game.Status == GameStatus.Published)
            .Select(game => (Guid?)game.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>Trims, normalizes line breaks, drops control characters and collapses runs of blank lines.</summary>
    private static string NormalizeText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var cleaned = new string(value
            .Replace("\r\n", "\n")
            .Where(ch => ch == '\n' || !char.IsControl(ch))
            .ToArray());
        while (cleaned.Contains("\n\n\n", StringComparison.Ordinal))
        {
            cleaned = cleaned.Replace("\n\n\n", "\n\n", StringComparison.Ordinal);
        }

        return cleaned.Trim();
    }

    private static int ParseOffset(string? cursor) =>
        int.TryParse(cursor, out var offset) && offset > 0 ? Math.Min(offset, 10_000) : 0;

    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed record ReviewRow(
        Guid Id,
        string? PlayerName,
        int ProfileIconId,
        bool IsRecommended,
        string Body,
        long PlaytimeSeconds,
        DateTime CreatedAtUtc,
        DateTime UpdatedAtUtc,
        string? PlayedOn = null,
        int AuthorReviewCount = 0,
        int HelpfulCount = 0,
        int FunnyCount = 0,
        bool? ViewerHelpful = null,
        bool ViewerFunny = false);

    private sealed record CommentRow(
        Guid Id,
        Guid UserId,
        string? PlayerName,
        int ProfileIconId,
        string Body,
        DateTime CreatedAtUtc,
        bool AuthorOwnsGame,
        bool IsStudioPost = false);
}
