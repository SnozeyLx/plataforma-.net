namespace Plataforma.Database.Entities;

/// <summary>
/// Audit trail of every price or promotion change made to a game (who, when and the new values).
/// </summary>
public sealed class GamePriceChange
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GameId { get; set; }

    public Guid ChangedByUserId { get; set; }

    public int PriceCents { get; set; }

    public int DiscountPercent { get; set; }

    public DateTime? DiscountStartsAtUtc { get; set; }

    public DateTime? DiscountEndsAtUtc { get; set; }

    public DateTime ChangedAtUtc { get; set; }
}
