namespace Plataforma.Database.Entities;

/// <summary>
/// Defines the publication state of a game in the platform catalog.
/// </summary>
public enum GameStatus
{
    /// <summary>
    /// The game is being configured and is not visible to players.
    /// </summary>
    Draft,

    /// <summary>
    /// The game is available in the catalog.
    /// </summary>
    Published,

    /// <summary>
    /// The game is no longer available but its historical data is retained.
    /// </summary>
    Archived
}

/// <summary>
/// Represents a game published on the platform.
/// </summary>
public sealed class Game
{
    /// <summary>
    /// Gets or sets the game identifier.
    /// </summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Gets or sets the display name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the unique URL-friendly game identifier.
    /// </summary>
    public string Slug { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional game description.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the optional catalog image URL.
    /// </summary>
    public string? IconUrl { get; set; }

    /// <summary>
    /// Gets or sets the owning studio identifier, if assigned.
    /// </summary>
    public Guid? StudioId { get; set; }

    /// <summary>
    /// Gets or sets a short marketing tagline shown in store cards.
    /// </summary>
    public string? Tagline { get; set; }

    /// <summary>
    /// Gets or sets the primary genre/category name (e.g. Corrida, Ação, Aventura).
    /// </summary>
    public string Category { get; set; } = "Ação";

    /// <summary>
    /// Gets or sets the base price in BRL cents (0 for free-to-play or sandbox games).
    /// </summary>
    public int PriceCents { get; set; }

    /// <summary>
    /// Gets or sets the active discount percentage (0–100).
    /// </summary>
    public int DiscountPercent { get; set; }

    /// <summary>
    /// Gets or sets when the discount starts in UTC; null means it is already active.
    /// </summary>
    public DateTime? DiscountStartsAtUtc { get; set; }

    /// <summary>
    /// Gets or sets when the discount ends in UTC; null means it has no end date.
    /// </summary>
    public DateTime? DiscountEndsAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the optional wide banner image URL.
    /// </summary>
    public string? BannerUrl { get; set; }

    /// <summary>
    /// Gets or sets the optional trailer video URL.
    /// </summary>
    public string? TrailerUrl { get; set; }

    /// <summary>
    /// Gets or sets a JSON array of screenshot URLs.
    /// </summary>
    public string? ScreenshotsJson { get; set; }

    /// <summary>
    /// Gets or sets whether the game supports instant browser WebGL playback.
    /// </summary>
    public bool SupportsWebGl { get; set; }

    /// <summary>
    /// Gets or sets whether the game supports Windows Launcher download.
    /// </summary>
    public bool SupportsWindows { get; set; }

    /// <summary>
    /// Gets or sets whether the game supports mobile play/builds.
    /// </summary>
    public bool SupportsMobile { get; set; }

    /// <summary>
    /// Gets or sets minimum system requirements as JSON.
    /// </summary>
    public string? MinRequirementsJson { get; set; }

    /// <summary>
    /// Gets or sets recommended system requirements as JSON.
    /// </summary>
    public string? RecRequirementsJson { get; set; }

    /// <summary>
    /// Gets or sets the latest public version label (e.g. v0.14).
    /// </summary>
    public string? LatestVersion { get; set; }

    /// <summary>
    /// Gets or sets structured patch notes / changelog entries as JSON.
    /// </summary>
    public string? ChangelogJson { get; set; }

    /// <summary>
    /// Gets or sets the editorial store page as JSON: headline, media banner, game modes, highlights, tags and
    /// info (age rating, languages, players, download sizes). Shown on the game page ("Sobre o jogo").
    /// </summary>
    public string? StorePageJson { get; set; }

    /// <summary>
    /// Gets or sets whether the title appears in featured store slots.
    /// </summary>
    public bool IsFeatured { get; set; }

    /// <summary>
    /// Gets or sets the publication/release date in UTC.
    /// </summary>
    public DateTime? ReleaseDateUtc { get; set; }

    /// <summary>
    /// Gets or sets the publication state.
    /// </summary>
    public GameStatus Status { get; set; } = GameStatus.Draft;

    /// <summary>
    /// Gets or sets the UTC creation time.
    /// </summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC time of the last update.
    /// </summary>
    public DateTime UpdatedAtUtc { get; set; }
}
