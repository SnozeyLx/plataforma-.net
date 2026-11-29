using System.ComponentModel.DataAnnotations;
using Plataforma.Database.Identity;

namespace Plataforma.AuthApi.Contracts;

/// <summary>
/// Sets the public gamertag for the authenticated account.
/// </summary>
public sealed record SetPlayerNameRequest
{
    [Required, StringLength(24, MinimumLength = 3), RegularExpression("^[a-zA-Z0-9_]+$")]
    public required string PlayerName { get; init; }
}

/// <summary>
/// Updates editable profile details, privacy scopes, and preferences for the authenticated account.
/// </summary>
public sealed record UpdatePlayerProfileRequest
{
    [Required, StringLength(24, MinimumLength = 3), RegularExpression("^[a-zA-Z0-9_]+$")]
    public required string PlayerName { get; init; }

    [Range(1, 16)]
    public required int ProfileIconId { get; init; }

    [StringLength(280)]
    public string? Bio { get; init; }

    [Range(1, 12)]
    public int? BannerThemeId { get; init; }

    public ProfileVisibilityScope? ProfileVisibility { get; init; }

    public ProfileVisibilityScope? LibraryVisibility { get; init; }

    public ProfileVisibilityScope? InventoryVisibility { get; init; }

    public FriendRequestPolicy? FriendRequestPolicy { get; init; }

    [StringLength(16)]
    public string? PreferredLanguage { get; init; }
}

/// <summary>
/// Identifies the account that should receive a friend request or block.
/// </summary>
public sealed record TargetPlayerRequest
{
    [Required]
    public required Guid TargetUserId { get; init; }
}
