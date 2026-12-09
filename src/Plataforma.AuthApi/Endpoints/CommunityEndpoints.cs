using Plataforma.AuthApi.Services;

namespace Plataforma.AuthApi.Endpoints;

/// <summary>Maps the public community feed.</summary>
public static class CommunityEndpoints
{
    public static IEndpointRouteBuilder MapCommunityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/community/feed", GetFeedAsync)
            .WithTags("Community")
            .WithName("GetCommunityFeed")
            .WithSummary("Platform news: update notes, releases, upcoming launches, promotions and new items (filter: game)")
            .AllowAnonymous()
            .RequireRateLimiting("standard");
        return endpoints;
    }

    private static async Task<IResult> GetFeedAsync(
        ICommunityFeedService feed,
        CancellationToken cancellationToken,
        string? game = null,
        int limit = 40) =>
        TypedResults.Ok(await feed.GetFeedAsync(string.IsNullOrWhiteSpace(game) ? null : game.Trim(), limit, cancellationToken));
}
