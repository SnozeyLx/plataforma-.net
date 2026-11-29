namespace Plataforma.Database.Entities;

/// <summary>
/// Represents a game producer or studio with a dedicated creator page.
/// </summary>
public sealed class Studio
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public string Slug { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? LogoUrl { get; set; }

    public string? BannerUrl { get; set; }

    public string? WebsiteUrl { get; set; }

    public bool IsVerified { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
