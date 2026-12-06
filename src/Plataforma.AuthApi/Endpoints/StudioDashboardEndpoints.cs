using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database.Identity;

namespace Plataforma.AuthApi.Endpoints;

/// <summary>
/// Studio dashboard: prices, promotions, update notes and team of the studios the player belongs to.
/// </summary>
public static class StudioDashboardEndpoints
{
    public static IEndpointRouteBuilder MapStudioDashboardEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/studio-dashboard")
            .WithTags("Studio dashboard")
            .RequireAuthorization()
            .RequireRateLimiting("standard");

        group.MapGet("", GetDashboardAsync)
            .WithName("GetStudioDashboard")
            .WithSummary("Studios the player manages (all studios for admins) with their games and sales numbers")
            .Produces<StudioDashboardResponse>();

        group.MapPut("/games/{slug}/pricing", UpdatePricingAsync)
            .WithName("UpdateStudioGamePricing")
            .WithSummary("Change a game's price and promotion (percent and optional start/end dates)")
            .Accepts<UpdateGamePricingRequest>("application/json")
            .Produces<StudioDashboardGameResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden);

        group.MapGet("/games/{slug}/price-history", GetPriceHistoryAsync)
            .WithName("GetStudioGamePriceHistory")
            .WithSummary("Last 50 price and promotion changes of a game, with who made them")
            .Produces<IReadOnlyList<GamePriceChangeResponse>>();

        group.MapGet("/games/{slug}/store-page", GetStorePageAsync)
            .WithName("GetStudioGameStorePage")
            .WithSummary("Editorial content of the public game page (badge, headline, modes, highlights, tags, info)")
            .Produces<StorePageContent>()
            .Produces(StatusCodes.Status403Forbidden);

        group.MapPut("/games/{slug}/store-page", UpdateStorePageAsync)
            .WithName("UpdateStudioGameStorePage")
            .WithSummary("Replace the editorial content of the public game page; empty fields fall back to defaults")
            .Accepts<StorePageContent>("application/json")
            .Produces<StorePageContent>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden);

        group.MapPost("/games/{slug}/updates", PublishUpdateAsync)
            .WithName("PublishStudioGameUpdate")
            .WithSummary("Publish a new version with patch notes and notify the game's owners")
            .Accepts<PublishGameUpdateRequest>("application/json")
            .Produces<PublishGameUpdateResponse>()
            .Produces(StatusCodes.Status409Conflict);

        group.MapPost("/studios/{slug}/members", AddMemberAsync)
            .WithName("AddStudioMember")
            .WithSummary("Add (or change the role of) a studio member by player name; owners and admins only")
            .Accepts<AddStudioMemberRequest>("application/json")
            .Produces<StudioMemberResponse>();

        group.MapDelete("/studios/{slug}/members/{memberUserId:guid}", RemoveMemberAsync)
            .WithName("RemoveStudioMember")
            .WithSummary("Remove a studio member; owners and admins only");

        return endpoints;
    }

    private static async Task<IResult> GetDashboardAsync(
        ClaimsPrincipal principal,
        IStudioDashboardService service,
        UserManager<ApplicationUser> userManager,
        IOptions<PlatformAdminOptions> adminOptions,
        CancellationToken cancellationToken)
    {
        var caller = await ResolveCallerAsync(principal, userManager, adminOptions);
        return caller is null
            ? TypedResults.Unauthorized()
            : TypedResults.Ok(await service.GetDashboardAsync(caller.Value.UserId, caller.Value.IsAdmin, cancellationToken));
    }

    private static async Task<IResult> UpdatePricingAsync(
        string slug,
        UpdateGamePricingRequest? request,
        ClaimsPrincipal principal,
        IStudioDashboardService service,
        UserManager<ApplicationUser> userManager,
        IOptions<PlatformAdminOptions> adminOptions,
        CancellationToken cancellationToken)
    {
        var caller = await ResolveCallerAsync(principal, userManager, adminOptions);
        if (caller is null)
        {
            return TypedResults.Unauthorized();
        }

        if (request is null)
        {
            return TypedResults.Problem(detail: "Envie o preço e o desconto.", statusCode: StatusCodes.Status400BadRequest);
        }

        return WalletEndpointHelpers.ToHttpResult(
            await service.UpdatePricingAsync(caller.Value.UserId, caller.Value.IsAdmin, slug, request, cancellationToken));
    }

    private static async Task<IResult> GetStorePageAsync(
        string slug,
        ClaimsPrincipal principal,
        IStudioDashboardService service,
        UserManager<ApplicationUser> userManager,
        IOptions<PlatformAdminOptions> adminOptions,
        CancellationToken cancellationToken)
    {
        var caller = await ResolveCallerAsync(principal, userManager, adminOptions);
        return caller is null
            ? TypedResults.Unauthorized()
            : WalletEndpointHelpers.ToHttpResult(
                await service.GetStorePageAsync(caller.Value.UserId, caller.Value.IsAdmin, slug, cancellationToken));
    }

    private static async Task<IResult> UpdateStorePageAsync(
        string slug,
        StorePageContent? request,
        ClaimsPrincipal principal,
        IStudioDashboardService service,
        UserManager<ApplicationUser> userManager,
        IOptions<PlatformAdminOptions> adminOptions,
        CancellationToken cancellationToken)
    {
        var caller = await ResolveCallerAsync(principal, userManager, adminOptions);
        if (caller is null)
        {
            return TypedResults.Unauthorized();
        }

        if (request is null)
        {
            return TypedResults.Problem(detail: "Envie o conteúdo da página.", statusCode: StatusCodes.Status400BadRequest);
        }

        return WalletEndpointHelpers.ToHttpResult(
            await service.UpdateStorePageAsync(caller.Value.UserId, caller.Value.IsAdmin, slug, request, cancellationToken));
    }

    private static async Task<IResult> GetPriceHistoryAsync(
        string slug,
        ClaimsPrincipal principal,
        IStudioDashboardService service,
        UserManager<ApplicationUser> userManager,
        IOptions<PlatformAdminOptions> adminOptions,
        CancellationToken cancellationToken)
    {
        var caller = await ResolveCallerAsync(principal, userManager, adminOptions);
        return caller is null
            ? TypedResults.Unauthorized()
            : WalletEndpointHelpers.ToHttpResult(
                await service.GetPriceHistoryAsync(caller.Value.UserId, caller.Value.IsAdmin, slug, cancellationToken));
    }

    private static async Task<IResult> PublishUpdateAsync(
        string slug,
        PublishGameUpdateRequest? request,
        ClaimsPrincipal principal,
        IStudioDashboardService service,
        UserManager<ApplicationUser> userManager,
        IOptions<PlatformAdminOptions> adminOptions,
        CancellationToken cancellationToken)
    {
        var caller = await ResolveCallerAsync(principal, userManager, adminOptions);
        if (caller is null)
        {
            return TypedResults.Unauthorized();
        }

        return WalletEndpointHelpers.ToHttpResult(await service.PublishUpdateAsync(
            caller.Value.UserId,
            caller.Value.IsAdmin,
            slug,
            request ?? new PublishGameUpdateRequest(null, null),
            cancellationToken));
    }

    private static async Task<IResult> AddMemberAsync(
        string slug,
        AddStudioMemberRequest? request,
        ClaimsPrincipal principal,
        IStudioDashboardService service,
        UserManager<ApplicationUser> userManager,
        IOptions<PlatformAdminOptions> adminOptions,
        CancellationToken cancellationToken)
    {
        var caller = await ResolveCallerAsync(principal, userManager, adminOptions);
        if (caller is null)
        {
            return TypedResults.Unauthorized();
        }

        return WalletEndpointHelpers.ToHttpResult(await service.AddMemberAsync(
            caller.Value.UserId,
            caller.Value.IsAdmin,
            slug,
            request ?? new AddStudioMemberRequest(null, null),
            cancellationToken));
    }

    private static async Task<IResult> RemoveMemberAsync(
        string slug,
        Guid memberUserId,
        ClaimsPrincipal principal,
        IStudioDashboardService service,
        UserManager<ApplicationUser> userManager,
        IOptions<PlatformAdminOptions> adminOptions,
        CancellationToken cancellationToken)
    {
        var caller = await ResolveCallerAsync(principal, userManager, adminOptions);
        if (caller is null)
        {
            return TypedResults.Unauthorized();
        }

        var result = await service.RemoveMemberAsync(caller.Value.UserId, caller.Value.IsAdmin, slug, memberUserId, cancellationToken);
        return result.Status == ServiceResultStatus.Ok ? TypedResults.NoContent() : WalletEndpointHelpers.ToHttpResult(result);
    }

    private static async Task<(Guid UserId, bool IsAdmin)?> ResolveCallerAsync(
        ClaimsPrincipal principal,
        UserManager<ApplicationUser> userManager,
        IOptions<PlatformAdminOptions> adminOptions)
    {
        var userId = WalletEndpointHelpers.TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return null;
        }

        var isAdmin = await AdminAuthorizationHelper.IsAdminAsync(principal, userId.Value, adminOptions.Value, userManager);
        return (userId.Value, isAdmin);
    }
}
