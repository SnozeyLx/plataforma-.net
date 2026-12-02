using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Plataforma.Database.Identity;

namespace Plataforma.AuthApi.Configuration;

/// <summary>
/// Configures platform administrator accounts allowed to manage store featured placements.
/// </summary>
public sealed class PlatformAdminOptions
{
    public const string SectionName = "PlatformAdmin";

    /// <summary>
    /// Comma- or semicolon-separated list of administrator email addresses.
    /// </summary>
    public string Emails { get; set; } = string.Empty;

    public bool IsAdminEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(Emails))
        {
            return false;
        }

        var normalized = email.Trim();
        foreach (var entry in Emails.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (string.Equals(entry, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}

internal static class AdminAuthorizationHelper
{
    public static async Task<bool> IsAdminAsync(
        ClaimsPrincipal principal,
        Guid userId,
        PlatformAdminOptions options,
        UserManager<ApplicationUser> userManager)
    {
        if (principal.IsInRole("Admin"))
        {
            return true;
        }

        var email = principal.FindFirstValue(JwtRegisteredClaimNames.Email)
            ?? principal.FindFirstValue(ClaimTypes.Email);
        if (options.IsAdminEmail(email))
        {
            return true;
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return false;
        }

        return options.IsAdminEmail(user.Email)
            || await userManager.IsInRoleAsync(user, "Admin");
    }
}
