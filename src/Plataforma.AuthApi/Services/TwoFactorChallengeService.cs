using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Plataforma.Database.Identity;

namespace Plataforma.AuthApi.Services;

/// <summary>
/// Issues and reads the short-lived token that links the password step of a login to its 2FA step.
/// </summary>
public interface ITwoFactorChallengeService
{
    /// <summary>How long a challenge stays valid.</summary>
    TimeSpan Lifetime { get; }

    /// <summary>Creates a challenge for a user whose password was just verified.</summary>
    string Create(ApplicationUser user);

    /// <summary>
    /// Reads a challenge. Returns the user id and the security stamp it was issued with, or <c>null</c> when the
    /// token is forged, tampered with or expired.
    /// </summary>
    (Guid UserId, string SecurityStamp)? Read(string challengeToken);
}

/// <summary>
/// Data Protection (time-limited, authenticated encryption) over <c>userId|securityStamp</c>. The stamp changes on
/// password change/reset and when the authenticator is reset, which invalidates pending challenges.
/// </summary>
public sealed class TwoFactorChallengeService(IDataProtectionProvider dataProtection) : ITwoFactorChallengeService
{
    private readonly ITimeLimitedDataProtector protector = dataProtection
        .CreateProtector("Plataforma.AuthApi.TwoFactorLoginChallenge.v1")
        .ToTimeLimitedDataProtector();

    /// <inheritdoc />
    public TimeSpan Lifetime { get; } = TimeSpan.FromMinutes(5);

    /// <inheritdoc />
    public string Create(ApplicationUser user) =>
        protector.Protect($"{user.Id:D}|{user.SecurityStamp}", Lifetime);

    /// <inheritdoc />
    public (Guid UserId, string SecurityStamp)? Read(string challengeToken)
    {
        string payload;
        try
        {
            payload = protector.Unprotect(challengeToken);
        }
        catch (CryptographicException)
        {
            return null;
        }
        catch (FormatException)
        {
            return null;
        }

        var separator = payload.IndexOf('|');
        return separator > 0 && Guid.TryParse(payload[..separator], out var userId)
            ? (userId, payload[(separator + 1)..])
            : null;
    }
}
