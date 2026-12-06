using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Contracts;
using Plataforma.Database;
using Plataforma.Database.Entities;
using Plataforma.Database.Identity;

namespace Plataforma.AuthApi.Services;

/// <summary>
/// Creates signed access tokens and rotates opaque refresh tokens.
/// </summary>
public sealed class TokenService(
    PlatformDbContext dbContext,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider timeProvider,
    ILogger<TokenService> logger) : ITokenService
{
    private readonly JwtOptions _options = jwtOptions.Value;
    private readonly byte[] _signingKey = Convert.FromBase64String(jwtOptions.Value.SigningKeyBase64);

    /// <inheritdoc />
    public async Task<AuthTokensResponse> CreateTokenPairAsync(
        ApplicationUser user,
        CancellationToken cancellationToken,
        string? clientPlatform = null,
        string? deviceName = null)
    {
        var now = timeProvider.GetUtcNow();
        var familyId = Guid.NewGuid();
        var normalizedPlatform = NormalizeClientPlatform(clientPlatform);
        var sanitizedDevice = SanitizeDeviceName(deviceName);
        var (rawToken, refreshToken) = CreateRefreshToken(
            user.Id,
            familyId,
            now,
            normalizedPlatform,
            sanitizedDevice);

        dbContext.RefreshTokens.Add(refreshToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        return CreateResponse(user, rawToken, refreshToken.ExpiresAtUtc, now);
    }

    /// <inheritdoc />
    public async Task<AuthTokensResponse?> RotateRefreshTokenAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        var tokenHash = HashToken(refreshToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var storedToken = await dbContext.RefreshTokens
            .Include(token => token.User)
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

        if (storedToken is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var now = timeProvider.GetUtcNow();
        if (storedToken.RevokedAtUtc is not null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return await HandleReusedTokenAsync(storedToken, now, cancellationToken);
        }

        if (storedToken.ExpiresAtUtc <= now.UtcDateTime)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var (replacementRawToken, replacement) = CreateRefreshToken(
            storedToken.UserId,
            storedToken.FamilyId,
            now,
            storedToken.ClientPlatform,
            storedToken.DeviceName);
        storedToken.RevokedAtUtc = now.UtcDateTime;
        storedToken.ReplacedByTokenHash = replacement.TokenHash;
        storedToken.ConcurrencyStamp = Guid.NewGuid().ToString("N");

        dbContext.RefreshTokens.Add(replacement);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request rotated this token at the same moment: decide with its committed state.
            await transaction.RollbackAsync(CancellationToken.None);
            dbContext.ChangeTracker.Clear();
            var current = await dbContext.RefreshTokens
                .AsNoTracking()
                .Include(token => token.User)
                .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);
            return current is null ? null : await HandleReusedTokenAsync(current, now, cancellationToken);
        }

        return CreateResponse(storedToken.User, replacementRawToken, replacement.ExpiresAtUtc, now);
    }

    /// <summary>
    /// A token that is no longer active was presented. Right after a normal rotation this is a parallel request
    /// of the same client (it gets a sibling pair in the same session); otherwise it is treated as theft.
    /// </summary>
    private async Task<AuthTokensResponse?> HandleReusedTokenAsync(
        RefreshToken presented,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var grace = TimeSpan.FromSeconds(_options.RefreshReuseGraceSeconds);
        var justRotated = presented.RevokedAtUtc is { } revokedAt
            && presented.ReplacedByTokenHash is not null
            && now.UtcDateTime - revokedAt <= grace
            && presented.ExpiresAtUtc > now.UtcDateTime;
        if (justRotated && presented.User is not null)
        {
            // The session must still be alive: a sign-out or a theft response revokes every token of the family.
            var sessionActive = await dbContext.RefreshTokens.AsNoTracking().AnyAsync(
                token => token.FamilyId == presented.FamilyId
                    && token.RevokedAtUtc == null
                    && token.ExpiresAtUtc > now.UtcDateTime,
                cancellationToken);
            if (sessionActive)
            {
                var (siblingRawToken, sibling) = CreateRefreshToken(
                    presented.UserId,
                    presented.FamilyId,
                    now,
                    presented.ClientPlatform,
                    presented.DeviceName);
                dbContext.RefreshTokens.Add(sibling);
                await dbContext.SaveChangesAsync(cancellationToken);
                logger.LogInformation(
                    "Refresh token of user {UserId} presented again {Seconds:0.0}s after rotation; issued a sibling token.",
                    presented.UserId,
                    (now.UtcDateTime - presented.RevokedAtUtc!.Value).TotalSeconds);
                return CreateResponse(presented.User, siblingRawToken, sibling.ExpiresAtUtc, now);
            }
        }

        await RevokeFamilyAsync(presented.FamilyId, now.UtcDateTime, cancellationToken);
        logger.LogWarning(
            "A previously used refresh token was presented for user {UserId}; its token family was revoked.",
            presented.UserId);
        return null;
    }

    /// <inheritdoc />
    public async Task RevokeRefreshTokenAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        var tokenHash = HashToken(refreshToken);
        var storedToken = await dbContext.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

        if (storedToken is not null)
        {
            await RevokeFamilyAsync(storedToken.FamilyId, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task RevokeAllRefreshTokensAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var revokedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        await dbContext.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(token => token.RevokedAtUtc, revokedAtUtc)
                    .SetProperty(token => token.ConcurrencyStamp, Guid.NewGuid().ToString("N")),
                cancellationToken);
    }

    public async Task<IReadOnlyList<SessionInfoResponse>> GetActiveSessionsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var activeTokens = await dbContext.RefreshTokens
            .AsNoTracking()
            .Where(token =>
                token.UserId == userId &&
                token.RevokedAtUtc == null &&
                token.ExpiresAtUtc > nowUtc)
            .OrderByDescending(token => token.LastUsedAtUtc ?? token.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return activeTokens
            .GroupBy(token => token.FamilyId)
            .Select(group => group.First())
            .Select(token => new SessionInfoResponse(
                token.FamilyId,
                token.ClientPlatform,
                token.DeviceName,
                AsUtcOffset(token.CreatedAtUtc),
                token.LastUsedAtUtc.HasValue ? AsUtcOffset(token.LastUsedAtUtc.Value) : null,
                AsUtcOffset(token.ExpiresAtUtc)))
            .ToArray();
    }

    public async Task<bool> RevokeSessionFamilyAsync(
        Guid userId,
        Guid familyId,
        CancellationToken cancellationToken)
    {
        var revokedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        var updated = await dbContext.RefreshTokens
            .Where(token => token.UserId == userId && token.FamilyId == familyId && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(token => token.RevokedAtUtc, revokedAtUtc)
                    .SetProperty(token => token.ConcurrencyStamp, Guid.NewGuid().ToString("N")),
                cancellationToken);
        return updated > 0;
    }

    public async Task RevokeOtherSessionsAsync(
        Guid userId,
        string? keepRefreshToken,
        CancellationToken cancellationToken)
    {
        Guid? keepFamilyId = null;
        if (!string.IsNullOrWhiteSpace(keepRefreshToken))
        {
            var tokenHash = HashToken(keepRefreshToken.Trim());
            keepFamilyId = await dbContext.RefreshTokens
                .AsNoTracking()
                .Where(token => token.UserId == userId && token.TokenHash == tokenHash)
                .Select(token => (Guid?)token.FamilyId)
                .SingleOrDefaultAsync(cancellationToken);
        }

        var revokedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        var query = dbContext.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null);
        if (keepFamilyId.HasValue)
        {
            query = query.Where(token => token.FamilyId != keepFamilyId.Value);
        }

        await query.ExecuteUpdateAsync(
            setters => setters
                .SetProperty(token => token.RevokedAtUtc, revokedAtUtc)
                .SetProperty(token => token.ConcurrencyStamp, Guid.NewGuid().ToString("N")),
            cancellationToken);
    }

    private async Task RevokeFamilyAsync(
        Guid familyId,
        DateTime revokedAtUtc,
        CancellationToken cancellationToken)
    {
        await dbContext.RefreshTokens
            .Where(token => token.FamilyId == familyId && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(token => token.RevokedAtUtc, revokedAtUtc)
                    .SetProperty(token => token.ConcurrencyStamp, Guid.NewGuid().ToString("N")),
                cancellationToken);
    }

    private (string RawToken, RefreshToken Entity) CreateRefreshToken(
        Guid userId,
        Guid familyId,
        DateTimeOffset now,
        string clientPlatform,
        string? deviceName)
    {
        var rawToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(64));
        var entity = new RefreshToken
        {
            UserId = userId,
            FamilyId = familyId,
            TokenHash = HashToken(rawToken),
            CreatedAtUtc = now.UtcDateTime,
            LastUsedAtUtc = now.UtcDateTime,
            ExpiresAtUtc = now.AddDays(_options.RefreshTokenDays).UtcDateTime,
            ClientPlatform = clientPlatform,
            DeviceName = deviceName
        };

        return (rawToken, entity);
    }

    private static string NormalizeClientPlatform(string? clientPlatform) =>
        clientPlatform?.Trim().ToLowerInvariant() switch
        {
            "windowslauncher" or "launcher" or "windows" or "pc" => "WindowsLauncher",
            "mobile" or "android" or "ios" => "Mobile",
            _ => "Web"
        };

    private static string? SanitizeDeviceName(string? deviceName)
    {
        var trimmed = deviceName?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        return trimmed.Length <= 120 ? trimmed : trimmed[..120];
    }

    private static DateTimeOffset AsUtcOffset(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private AuthTokensResponse CreateResponse(
        ApplicationUser user,
        string rawRefreshToken,
        DateTime refreshExpiresAtUtc,
        DateTimeOffset now)
    {
        var accessExpiresAt = now.AddMinutes(_options.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString("D")),
            new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        if (!string.IsNullOrWhiteSpace(user.PlayerName))
        {
            claims.Add(new Claim("player_name", user.PlayerName));
        }
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(_signingKey),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: accessExpiresAt.UtcDateTime,
            signingCredentials: credentials);

        return new AuthTokensResponse(
            "Bearer",
            new JwtSecurityTokenHandler().WriteToken(token),
            accessExpiresAt.UtcDateTime,
            rawRefreshToken,
            refreshExpiresAtUtc);
    }

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
