using Microsoft.AspNetCore.Identity;

namespace Plataforma.Database.Identity;

/// <summary>
/// Controls who can view a player's profile, library, or inventory details.
/// </summary>
public enum ProfileVisibilityScope
{
    Public = 0,
    FriendsOnly = 1,
    Private = 2
}

/// <summary>
/// Controls who can send friend requests to a player.
/// </summary>
public enum FriendRequestPolicy
{
    Everyone = 0,
    Nobody = 1
}

/// <summary>
/// Represents a platform account managed by ASP.NET Core Identity.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string? PlayerName { get; set; }

    public string? NormalizedPlayerName { get; set; }

    public int ProfileIconId { get; set; } = 1;

    public string? Bio { get; set; }

    public int BannerThemeId { get; set; } = 1;

    public int PlatformLevel { get; set; } = 1;

    public long PlatformExperience { get; set; }

    public ProfileVisibilityScope ProfileVisibility { get; set; } = ProfileVisibilityScope.Public;

    public ProfileVisibilityScope LibraryVisibility { get; set; } = ProfileVisibilityScope.FriendsOnly;

    public ProfileVisibilityScope InventoryVisibility { get; set; } = ProfileVisibilityScope.FriendsOnly;

    public FriendRequestPolicy FriendRequestPolicy { get; set; } = FriendRequestPolicy.Everyone;

    public string PreferredLanguage { get; set; } = "pt-BR";

    public DateTime? AcceptedTermsAtUtc { get; set; }

    public DateTime? DeactivatedAtUtc { get; set; }
}
