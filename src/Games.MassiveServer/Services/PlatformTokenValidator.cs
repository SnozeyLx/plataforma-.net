using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using Games.MassiveServer.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Games.MassiveServer.Services;

/// <summary>Validates platform bearer tokens locally when JWT keys are configured, or via the authentication API.</summary>
public sealed class PlatformTokenValidator : IPlatformTokenValidator
{
    private const string InternalWalletHeader = "X-Internal-Wallet-Key";
    private readonly HttpClient _httpClient;
    private readonly TokenValidationParameters? _localValidationParameters;
    private readonly string? _internalWalletKey;

    /// <summary>Creates a platform token validator.</summary>
    public PlatformTokenValidator(HttpClient httpClient, IOptions<GameAuthOptions> options)
    {
        _httpClient = httpClient;
        var authOptions = options.Value;
        _internalWalletKey = ResolveInternalWalletKey(authOptions.InternalWalletKey, authOptions.JwtSigningKeyBase64);
        if (!string.IsNullOrWhiteSpace(authOptions.JwtSigningKeyBase64))
        {
            var signingKey = new SymmetricSecurityKey(Convert.FromBase64String(authOptions.JwtSigningKeyBase64));
            _localValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = signingKey,
                ValidateIssuer = true,
                ValidIssuer = authOptions.JwtIssuer,
                ValidateAudience = true,
                ValidAudience = authOptions.JwtAudience,
                ValidateLifetime = true,
                RequireExpirationTime = true,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.FromSeconds(30)
            };
        }
    }

    /// <inheritdoc />
    public async Task<ValidatedPlayer?> ValidateAsync(string accessToken, CancellationToken cancellationToken)
    {
        if (_localValidationParameters is not null)
        {
            return ValidateLocally(accessToken);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var profile = await response.Content.ReadFromJsonAsync<CurrentUserResponse>(cancellationToken);
        if (profile is null || profile.UserId == Guid.Empty)
        {
            throw new InvalidDataException("The authentication API returned an invalid player profile.");
        }

        return new ValidatedPlayer(profile.UserId, profile.PlayerName);
    }

    /// <inheritdoc />
    public async Task<bool> HasEntitlementAsync(
        string accessToken,
        string gameSlug,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/games/{Uri.EscapeDataString(gameSlug)}/entitlement");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.Unauthorized)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        return true;
    }

    /// <inheritdoc />
    public async Task<long?> GetPokerWalletBalanceAsync(
        Guid userId,
        string? accessToken,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/games/poker-party/wallet");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var status = await response.Content.ReadFromJsonAsync<WalletCoinsResponse>(cancellationToken);
                if (status is not null)
                {
                    return status.Coins;
                }
            }
        }

        if (string.IsNullOrEmpty(_internalWalletKey))
        {
            return null;
        }

        using var internalRequest = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/internal/games/poker-party/wallets/{userId:D}");
        internalRequest.Headers.Add(InternalWalletHeader, _internalWalletKey);
        using var internalResponse = await _httpClient.SendAsync(internalRequest, cancellationToken);
        if (!internalResponse.IsSuccessStatusCode)
        {
            return null;
        }

        var internalBody = await internalResponse.Content.ReadFromJsonAsync<WalletCoinsResponse>(cancellationToken);
        return internalBody?.Coins;
    }

    /// <inheritdoc />
    public async Task<long?> ApplyPokerWalletDeltaAsync(
        Guid userId,
        long delta,
        Guid settlementId,
        CancellationToken cancellationToken)
    {
        if (delta == 0 || string.IsNullOrEmpty(_internalWalletKey))
        {
            return null;
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/internal/games/poker-party/wallets/{userId:D}/delta");
        request.Headers.Add(InternalWalletHeader, _internalWalletKey);
        request.Content = JsonContent.Create(new ApplyWalletDeltaRequest(delta, settlementId));
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if ((int)response.StatusCode >= 500)
        {
            throw new HttpRequestException($"Platform answered {(int)response.StatusCode} to a wallet delta.");
        }

        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var body = await response.Content.ReadFromJsonAsync<WalletCoinsResponse>(cancellationToken);
        return body?.Coins;
    }

    /// <inheritdoc />
    public async Task<bool> CanHostChipTablesAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return false;
        }

        var profile = await response.Content.ReadFromJsonAsync<CurrentUserResponse>(cancellationToken);
        return profile is not null && (profile.IsAdmin || profile.IsStudioMember);
    }

    /// <summary>Buy-in attempts on network failures, timeouts or 5xx (all with the same request id).</summary>
    private const int MaxBuyInAttempts = 3;

    /// <inheritdoc />
    public async Task<ChipBuyInResult> ChipBuyInAsync(
        string tableKey,
        Guid userId,
        IReadOnlyList<ChipCount> chips,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_internalWalletKey))
        {
            return new ChipBuyInResult(false, Guid.Empty, 0, "Mesas de fichas indisponíveis no momento.");
        }

        // One id for every attempt: if a timeout hides a buy-in that did succeed, the retry gets that same session
        // back instead of being refused ("already at a table") while the chips stay locked.
        var requestId = Guid.NewGuid();
        HttpResponseMessage? received = null;
        for (var attempt = 1; received is null; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/internal/chip-tables/{Uri.EscapeDataString(tableKey)}/sessions");
            request.Headers.Add(InternalWalletHeader, _internalWalletKey);
            request.Content = JsonContent.Create(new ChipBuyInBody(userId, "poker-party", chips, requestId));
            try
            {
                var attemptResponse = await _httpClient.SendAsync(request, cancellationToken);
                if ((int)attemptResponse.StatusCode >= 500 && attempt < MaxBuyInAttempts)
                {
                    attemptResponse.Dispose();
                }
                else
                {
                    received = attemptResponse;
                    break;
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException
                && !cancellationToken.IsCancellationRequested
                && attempt < MaxBuyInAttempts)
            {
                // Network failure or timeout: retry below with the same request id.
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500 * attempt), cancellationToken);
        }

        using var response = received;
        if (response.IsSuccessStatusCode)
        {
            var session = await response.Content.ReadFromJsonAsync<ChipSessionBody>(cancellationToken);
            return session is null
                ? new ChipBuyInResult(false, Guid.Empty, 0, "Resposta inválida da plataforma.")
                : new ChipBuyInResult(true, session.SessionId, session.BuyInUnits, null);
        }

        string? detail = null;
        try
        {
            detail = (await response.Content.ReadFromJsonAsync<ProblemBody>(cancellationToken))?.Detail;
        }
        catch (System.Text.Json.JsonException)
        {
        }

        return new ChipBuyInResult(false, Guid.Empty, 0, detail ?? "Não foi possível levar essas fichas para a mesa.");
    }

    /// <inheritdoc />
    public async Task<bool> ChipSettleHandAsync(
        string tableKey,
        string handKey,
        IReadOnlyList<(Guid SessionId, long StackUnits)> stacks,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_internalWalletKey))
        {
            return false;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/internal/chip-tables/{Uri.EscapeDataString(tableKey)}/hands");
        request.Headers.Add(InternalWalletHeader, _internalWalletKey);
        request.Content = JsonContent.Create(new ChipHandBody(handKey, stacks.Select(stack => new ChipStackBody(stack.SessionId, stack.StackUnits)).ToArray()));
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if ((int)response.StatusCode is >= 400 and < 500)
        {
            // The platform refused the report (e.g. the table total changed): retrying cannot help.
            throw new InvalidOperationException(
                $"Chip hand {handKey} rejected ({(int)response.StatusCode}): {await response.Content.ReadAsStringAsync(cancellationToken)}");
        }

        return response.IsSuccessStatusCode;
    }

    /// <inheritdoc />
    public async Task ChipHeartbeatAsync(string tableKey, IReadOnlyList<Guid> sessionIds, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_internalWalletKey) || sessionIds.Count == 0)
        {
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/internal/chip-tables/{Uri.EscapeDataString(tableKey)}/heartbeat");
        request.Headers.Add(InternalWalletHeader, _internalWalletKey);
        request.Content = JsonContent.Create(new ChipHeartbeatBody(sessionIds));
        using var response = await _httpClient.SendAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> ChipCashOutAsync(Guid sessionId, string reason, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_internalWalletKey))
        {
            return false;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/internal/chip-tables/sessions/{sessionId:D}/cash-out");
        request.Headers.Add(InternalWalletHeader, _internalWalletKey);
        request.Content = JsonContent.Create(new ChipCashOutBody(reason));
        using var response = await _httpClient.SendAsync(request, cancellationToken);

        // 409: already closed (a retry, or the platform sweeper got there first).
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict;
    }

    private static string? ResolveInternalWalletKey(string? configuredKey, string? signingKeyBase64)
    {
        if (!string.IsNullOrWhiteSpace(configuredKey))
        {
            return configuredKey.Trim();
        }

        if (string.IsNullOrWhiteSpace(signingKeyBase64))
        {
            return null;
        }

        try
        {
            var signingBytes = Convert.FromBase64String(signingKeyBase64);
            var tag = HMACSHA256.HashData(signingBytes, "internal-poker-wallet-v1"u8);
            return Convert.ToHexString(tag);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private ValidatedPlayer? ValidateLocally(string accessToken)
    {
        try
        {
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var principal = handler.ValidateToken(accessToken, _localValidationParameters!, out _);
            var subject = principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
            if (!Guid.TryParse(subject, out var userId) || userId == Guid.Empty)
            {
                return null;
            }

            var playerName = principal.FindFirstValue("player_name");
            return new ValidatedPlayer(
                userId,
                string.IsNullOrWhiteSpace(playerName) ? null : playerName);
        }
        catch (SecurityTokenException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private sealed record CurrentUserResponse(Guid UserId, string Email, string? PlayerName, bool IsAdmin = false, bool IsStudioMember = false);

    private sealed record ChipBuyInBody(Guid UserId, string GameSlug, IReadOnlyList<ChipCount> Chips, Guid RequestId);

    private sealed record ChipSessionBody(Guid SessionId, long BuyInUnits);

    private sealed record ChipStackBody(Guid SessionId, long StackUnits);

    private sealed record ChipHandBody(string HandKey, IReadOnlyList<ChipStackBody> Stacks);

    private sealed record ChipHeartbeatBody(IReadOnlyList<Guid> SessionIds);

    private sealed record ChipCashOutBody(string Reason);

    private sealed record ProblemBody(string? Title, string? Detail);

    private sealed record WalletCoinsResponse(long Coins);

    private sealed record ApplyWalletDeltaRequest(long Delta, Guid SettlementId);
}
