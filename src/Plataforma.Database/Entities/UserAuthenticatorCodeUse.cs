namespace Plataforma.Database.Entities;

/// <summary>
/// An authenticator (TOTP) code already accepted for a user. Its key (user, code) makes each code single-use:
/// the same 6 digits stay valid for about 90 seconds, and without this record they could confirm two withdrawals
/// or two sign-ins. Rows older than a few minutes are pruned.
/// </summary>
public sealed class UserAuthenticatorCodeUse
{
    /// <summary>Gets or sets the user.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets the SHA-256 (hex) of the user id and the code; the code itself is never stored.</summary>
    public string CodeHash { get; set; } = string.Empty;

    /// <summary>Gets or sets when the code was accepted, in UTC.</summary>
    public DateTime UsedAtUtc { get; set; }
}
