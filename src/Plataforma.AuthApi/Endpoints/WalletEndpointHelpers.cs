using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database;

namespace Plataforma.AuthApi.Endpoints;

/// <summary>
/// Shared helpers for wallet, market and admin endpoints.
/// </summary>
internal static class WalletEndpointHelpers
{
    /// <summary>Normalized name of the administrator role.</summary>
    public const string AdminRoleNormalizedName = "ADMIN";

    public static Guid? TryGetUserId(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId) ? userId : null;

    /// <summary>
    /// Checks the Admin role in the database on every call, so revoking the role takes effect immediately
    /// (access tokens carry no roles).
    /// </summary>
    public static Task<bool> IsAdminAsync(PlatformDbContext database, Guid userId, CancellationToken cancellationToken) =>
        (from userRole in database.UserRoles
         join role in database.Roles on userRole.RoleId equals role.Id
         where userRole.UserId == userId && role.NormalizedName == AdminRoleNormalizedName
         select userRole).AnyAsync(cancellationToken);

    public static IResult ToHttpResult<T>(ServiceResult<T> result) =>
        result.Status switch
        {
            ServiceResultStatus.Ok => TypedResults.Ok(result.Value),
            ServiceResultStatus.Created => TypedResults.Json(result.Value, statusCode: StatusCodes.Status201Created),
            ServiceResultStatus.NotFound => Problem(result, StatusCodes.Status404NotFound),
            ServiceResultStatus.ValidationFailed => Problem(result, StatusCodes.Status400BadRequest),
            ServiceResultStatus.InsufficientFunds => Problem(result, StatusCodes.Status402PaymentRequired),
            ServiceResultStatus.Conflict => Problem(result, StatusCodes.Status409Conflict),
            ServiceResultStatus.Forbidden => Problem(result, StatusCodes.Status403Forbidden),
            ServiceResultStatus.Unavailable => Problem(result, StatusCodes.Status503ServiceUnavailable),
            _ => Problem(result, StatusCodes.Status502BadGateway)
        };

    private static IResult Problem<T>(ServiceResult<T> result, int statusCode) =>
        TypedResults.Problem(detail: result.Error, statusCode: statusCode);
}
