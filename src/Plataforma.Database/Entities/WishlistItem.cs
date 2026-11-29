namespace Plataforma.Database.Entities;

/// <summary>
/// Records a game saved on a player's wishlist with discount alert preference.
/// </summary>
public sealed class WishlistItem
{
    public Guid UserId { get; set; }

    public Guid GameId { get; set; }

    public bool NotifyOnDiscount { get; set; } = true;

    public DateTime AddedAtUtc { get; set; }
}
