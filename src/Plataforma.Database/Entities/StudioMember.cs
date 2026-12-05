namespace Plataforma.Database.Entities;

/// <summary>
/// Grants a player access to a studio's dashboard (prices, promotions and update notes of its games).
/// </summary>
public sealed class StudioMember
{
    public const string OwnerRole = "Owner";
    public const string EditorRole = "Editor";

    public Guid StudioId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Gets or sets <see cref="OwnerRole"/> (also manages members) or <see cref="EditorRole"/>.</summary>
    public string Role { get; set; } = EditorRole;

    public DateTime AddedAtUtc { get; set; }
}
