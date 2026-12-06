using System.Security.Claims;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database;
using static Plataforma.AuthApi.Endpoints.WalletEndpointHelpers;

namespace Plataforma.AuthApi.Endpoints;

/// <summary>
/// Maps the item catalog (values and history), inventories, store item purchases and the player market.
/// </summary>
public static class MarketEndpoints
{
    /// <summary>
    /// Adds the item and market endpoints to the application.
    /// </summary>
    public static IEndpointRouteBuilder MapMarketEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var items = endpoints.MapGroup("/api/items")
            .WithTags("Items")
            .RequireAuthorization()
            .RequireRateLimiting("standard");
        items.MapGet("", ListItemsAsync)
            .WithName("ListGameItems")
            .WithSummary("List items with current value, 7-day change, lowest listing and how many the player owns")
            .Produces<IReadOnlyList<GameItemResponse>>();
        items.MapGet("/{slug}/history", GetItemHistoryAsync)
            .WithName("GetGameItemHistory")
            .WithSummary("Get an item's reference value history (days: 1-365)")
            .Produces<GameItemHistoryResponse>();
        items.MapPost("/{slug}/purchase", BuyFromStoreAsync)
            .WithName("BuyGameItem")
            .WithSummary("Buy a new copy from the store with the wallet balance (chips: ?quantity=1-500)")
            .Produces<WalletPurchaseResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status402PaymentRequired);

        endpoints.MapGet("/api/inventory", GetInventoryAsync)
            .WithTags("Items")
            .WithName("GetInventory")
            .WithSummary("Get the player's items and their total current value")
            .RequireAuthorization()
            .RequireRateLimiting("standard")
            .Produces<InventoryResponse>();

        var market = endpoints.MapGroup("/api/market/listings")
            .WithTags("Market")
            .RequireAuthorization()
            .RequireRateLimiting("standard");
        market.MapGet("", ListListingsAsync)
            .WithName("ListMarketListings")
            .WithSummary("List active player listings, cheapest first (filter: item)")
            .Produces<IReadOnlyList<MarketListingResponse>>();
        market.MapPost("", CreateListingAsync)
            .WithName("CreateMarketListing")
            .WithSummary("List an inventory item for sale")
            .Produces<MarketListingResponse>(StatusCodes.Status201Created);
        market.MapPost("/bulk", CreateBulkListingAsync)
            .WithName("CreateBulkMarketListing")
            .WithSummary("List several free copies of the same item (e.g. chips) at the same unit price")
            .Produces<IReadOnlyList<MarketListingResponse>>(StatusCodes.Status201Created);
        market.MapPost("/buy-cheapest", BuyCheapestAsync)
            .WithName("BuyCheapestMarketListings")
            .WithSummary("Buy the cheapest listings of an item, up to a unit price")
            .Produces<BulkMarketPurchaseResponse>()
            .Produces(StatusCodes.Status402PaymentRequired);
        market.MapDelete("/{listingId:guid}", CancelListingAsync)
            .WithName("CancelMarketListing")
            .WithSummary("Cancel one of the player's listings")
            .Produces<MarketListingResponse>();
        market.MapPost("/{listingId:guid}/buy", BuyListingAsync)
            .WithName("BuyMarketListing")
            .WithSummary("Buy a listing with the wallet; the seller receives the price minus the platform fee")
            .Produces<WalletPurchaseResponse>()
            .Produces(StatusCodes.Status402PaymentRequired)
            .Produces(StatusCodes.Status409Conflict);

        endpoints.MapPut("/api/admin/items/{slug}/price", UpdateReferencePriceAsync)
            .WithTags("Admin")
            .WithName("AdminUpdateItemPrice")
            .WithSummary("Change an item's reference value and record it in the history (Admin role)")
            .RequireAuthorization()
            .RequireRateLimiting("standard")
            .Produces<GameItemResponse>();

        return endpoints;
    }

    private static async Task<IResult> ListItemsAsync(ClaimsPrincipal principal, IItemMarketService market, CancellationToken cancellationToken) =>
        TypedResults.Ok(await market.ListItemsAsync(TryGetUserId(principal), cancellationToken));

    private static async Task<IResult> GetItemHistoryAsync(
        string slug,
        ClaimsPrincipal principal,
        IItemMarketService market,
        CancellationToken cancellationToken,
        int days = 30)
    {
        var history = await market.GetItemHistoryAsync(TryGetUserId(principal), slug, days, cancellationToken);
        return history is null
            ? TypedResults.Problem(detail: "Item não encontrado.", statusCode: StatusCodes.Status404NotFound)
            : TypedResults.Ok(history);
    }

    private static async Task<IResult> BuyFromStoreAsync(
        string slug,
        ClaimsPrincipal principal,
        IItemMarketService market,
        HttpRequest request,
        CancellationToken cancellationToken,
        int quantity = 1)
    {
        if (TryGetUserId(principal) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        // Optional: the portal sends one key per confirmation, so a double click or a retry never buys twice.
        var idempotencyKey = request.Headers["Idempotency-Key"].ToString();
        return ToHttpResult(await market.BuyFromStoreAsync(
            userId,
            slug,
            quantity,
            string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim(),
            cancellationToken));
    }

    private static async Task<IResult> CreateBulkListingAsync(
        CreateBulkListingRequest? request,
        ClaimsPrincipal principal,
        IItemMarketService market,
        CancellationToken cancellationToken)
    {
        if (TryGetUserId(principal) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        if (request is null || string.IsNullOrWhiteSpace(request.ItemSlug))
        {
            return TypedResults.Problem(detail: "Informe o item e a quantidade.", statusCode: StatusCodes.Status400BadRequest);
        }

        return ToHttpResult(await market.CreateBulkListingAsync(userId, request.ItemSlug, request.Quantity, request.PriceCents, cancellationToken));
    }

    private static async Task<IResult> BuyCheapestAsync(
        BuyCheapestRequest? request,
        ClaimsPrincipal principal,
        IItemMarketService market,
        CancellationToken cancellationToken)
    {
        if (TryGetUserId(principal) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        if (request is null || string.IsNullOrWhiteSpace(request.ItemSlug))
        {
            return TypedResults.Problem(detail: "Informe o item, a quantidade e o preço máximo.", statusCode: StatusCodes.Status400BadRequest);
        }

        return ToHttpResult(await market.BuyCheapestAsync(userId, request.ItemSlug, request.Quantity, request.MaxUnitPriceCents, cancellationToken));
    }

    private static async Task<IResult> GetInventoryAsync(ClaimsPrincipal principal, IItemMarketService market, CancellationToken cancellationToken) =>
        TryGetUserId(principal) is { } userId
            ? TypedResults.Ok(await market.GetInventoryAsync(userId, cancellationToken))
            : TypedResults.Unauthorized();

    private static async Task<IResult> ListListingsAsync(
        ClaimsPrincipal principal,
        IItemMarketService market,
        CancellationToken cancellationToken,
        string? item = null) =>
        TypedResults.Ok(await market.ListListingsAsync(TryGetUserId(principal), item, cancellationToken));

    private static async Task<IResult> CreateListingAsync(
        CreateListingRequest? request,
        ClaimsPrincipal principal,
        IItemMarketService market,
        CancellationToken cancellationToken)
    {
        if (TryGetUserId(principal) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        if (request is null || request.InventoryItemId == Guid.Empty)
        {
            return TypedResults.Problem(detail: "Informe o item do inventário.", statusCode: StatusCodes.Status400BadRequest);
        }

        return ToHttpResult(await market.CreateListingAsync(userId, request.InventoryItemId, request.PriceCents, cancellationToken));
    }

    private static async Task<IResult> CancelListingAsync(Guid listingId, ClaimsPrincipal principal, IItemMarketService market, CancellationToken cancellationToken) =>
        TryGetUserId(principal) is { } userId
            ? ToHttpResult(await market.CancelListingAsync(userId, listingId, cancellationToken))
            : TypedResults.Unauthorized();

    private static async Task<IResult> BuyListingAsync(Guid listingId, ClaimsPrincipal principal, IItemMarketService market, CancellationToken cancellationToken) =>
        TryGetUserId(principal) is { } userId
            ? ToHttpResult(await market.BuyListingAsync(userId, listingId, cancellationToken))
            : TypedResults.Unauthorized();

    private static async Task<IResult> UpdateReferencePriceAsync(
        string slug,
        UpdateItemPriceRequest? request,
        ClaimsPrincipal principal,
        PlatformDbContext database,
        IItemMarketService market,
        CancellationToken cancellationToken)
    {
        if (TryGetUserId(principal) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        return await IsAdminAsync(database, userId, cancellationToken)
            ? ToHttpResult(await market.UpdateReferencePriceAsync(slug, request?.PriceCents ?? 0, userId, cancellationToken))
            : TypedResults.Forbid();
    }
}
