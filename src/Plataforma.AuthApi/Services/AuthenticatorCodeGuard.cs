using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Plataforma.Database;
using Plataforma.Database.Entities;
using Plataforma.Database.Identity;

namespace Plataforma.AuthApi.Services;

/// <summary>Outcome of checking an authenticator code.</summary>
public enum AuthenticatorCodeCheck
{
    /// <summary>Correct and not used before: it is now consumed.</summary>
    Valid,

    /// <summary>Wrong or expired code.</summary>
    Invalid,

    /// <summary>Correct, but already accepted once (a replay, or the same code sent twice).</summary>
    AlreadyUsed
}

/// <summary>
/// Verifies authenticator (TOTP) codes and makes each one single-use.
/// </summary>
/// <remarks>
/// ASP.NET Identity accepts the same code for its whole validity window (about 90 seconds). Recording each accepted
/// code under a unique (user, code) key closes that window: two requests with one code, even at the same instant,
/// get exactly one success.
/// </remarks>
public sealed class AuthenticatorCodeGuard(
    PlatformDbContext database,
    UserManager<ApplicationUser> userManager,
    TimeProvider timeProvider)
{
    /// <summary>How long an accepted code is remembered; longer than any window in which Identity accepts it.</summary>
    public static readonly TimeSpan Memory = TimeSpan.FromMinutes(10);

    /// <summary>Checks a 6-digit code (spaces and dashes tolerated) and consumes it when valid.</summary>
    public async Task<AuthenticatorCodeCheck> VerifyAndConsumeAsync(ApplicationUser user, string? code)
    {
        var normalized = (code ?? string.Empty)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);
        if (normalized.Length != 6
            || !normalized.All(char.IsAsciiDigit)
            || !await userManager.VerifyTwoFactorTokenAsync(user, userManager.Options.Tokens.AuthenticatorTokenProvider, normalized))
        {
            return AuthenticatorCodeCheck.Invalid;
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var forgetBeforeUtc = nowUtc - Memory;
        await database.UserAuthenticatorCodeUses
            .Where(use => use.UserId == user.Id && use.UsedAtUtc < forgetBeforeUtc)
            .ExecuteDeleteAsync();

        var use = new UserAuthenticatorCodeUse
        {
            UserId = user.Id,
            CodeHash = Hash(user.Id, normalized),
            UsedAtUtc = nowUtc
        };
        database.UserAuthenticatorCodeUses.Add(use);
        try
        {
            await database.SaveChangesAsync();
            return AuthenticatorCodeCheck.Valid;
        }
        catch (DbUpdateException)
        {
            // Unique (user, code): this code was already accepted. Only this entry is dropped; the user stays tracked
            // for the UserManager calls that follow.
            database.Entry(use).State = EntityState.Detached;
            return AuthenticatorCodeCheck.AlreadyUsed;
        }
    }

    private static string Hash(Guid userId, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{userId:N}:{code}")));
}
