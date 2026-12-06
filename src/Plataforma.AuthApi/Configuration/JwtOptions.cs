namespace Plataforma.AuthApi.Configuration;

/// <summary>
/// Configuration used to issue and validate access tokens.
/// </summary>
public sealed class JwtOptions
{
    /// <summary>
    /// Gets the configuration section name.
    /// </summary>
    public const string SectionName = "Jwt";

    /// <summary>
    /// Gets or sets the token issuer.
    /// </summary>
    public string Issuer { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the token audience.
    /// </summary>
    public string Audience { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Base64-encoded HMAC signing key.
    /// </summary>
    public string SigningKeyBase64 { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the access token lifetime in minutes.
    /// </summary>
    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>
    /// Gets or sets the refresh token lifetime in days.
    /// </summary>
    public int RefreshTokenDays { get; set; } = 14;

    /// <summary>
    /// Gets or sets how long (seconds) a refresh token that was just rotated may still be presented.
    /// </summary>
    /// <remarks>
    /// Parallel requests (several browser calls, a tab and the game) often refresh with the same token at once.
    /// Inside this window the late request receives a sibling token pair instead of being treated as token theft;
    /// after it, or once the session was signed out, reuse still revokes the whole session. 0 disables the window.
    /// </remarks>
    public int RefreshReuseGraceSeconds { get; set; } = 30;
}
