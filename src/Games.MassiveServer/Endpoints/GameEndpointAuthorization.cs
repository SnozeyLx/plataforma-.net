using System.Net.Http.Headers;
using Games.MassiveServer.Services;

namespace Games.MassiveServer.Endpoints;

internal static class GameEndpointAuthorization
{
    public static async Task<AuthenticatedGamePlayer?> AuthenticateAsync(
        HttpContext context,
        IPlatformTokenValidator tokenValidator,
        CancellationToken cancellationToken)
    {
        if (!AuthenticationHeaderValue.TryParse(
                context.Request.Headers.Authorization.ToString(),
                out var authorization)
            || !string.Equals(authorization.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(authorization.Parameter))
        {
            return null;
        }

        var player = await tokenValidator.ValidateAsync(authorization.Parameter, cancellationToken);
        return player is null
            ? null
            : new AuthenticatedGamePlayer(player, authorization.Parameter);
    }
}

internal sealed record AuthenticatedGamePlayer(
    ValidatedPlayer Player,
    string AccessToken);
