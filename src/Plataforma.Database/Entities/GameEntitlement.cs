namespace Plataforma.Database.Entities;

/// <summary>
/// Records a player's persistent ownership of a game.
/// </summary>
public sealed class GameEntitlement
{
    /// <summary>
    /// Gets or sets the owning player identifier.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets the owned game identifier.
    /// </summary>
    public Guid GameId { get; set; }

    /// <summary>
    /// Gets or sets how the entitlement was granted.
    /// </summary>
    public string GrantType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets when the entitlement was granted in UTC.
    /// </summary>
    public DateTime GrantedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets whether the player marked this game as a library favorite.
    /// </summary>
    public bool IsFavorite { get; set; }

    /// <summary>
    /// Gets or sets the last platform used to launch this game (e.g. webgl, windows, mobile).
    /// </summary>
    public string? LastLaunchedPlatform { get; set; }

    /// <summary>
    /// Gets or sets when the player last requested a build of this game (browser or PC) in UTC.
    /// </summary>
    public DateTime? LastLaunchedAtUtc { get; set; }
}
