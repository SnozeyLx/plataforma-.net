using System.ComponentModel.DataAnnotations;

namespace Plataforma.AuthApi.Contracts;

/// <summary>
/// Credentials used to register a platform account.
/// </summary>
public sealed record RegisterRequest(
    [property: Required, EmailAddress, StringLength(256)] string Email,
    [property: Required, MinLength(12), MaxLength(128)] string Password,
    [property: Required, StringLength(24, MinimumLength = 3), RegularExpression("^[a-zA-Z0-9_]+$")]
    string PlayerName,
    bool? AcceptTerms = null);

/// <summary>
/// Credentials used to authenticate a platform account.
/// </summary>
public sealed record LoginRequest(
    [property: Required, EmailAddress, StringLength(256)] string Email,
    [property: Required, MaxLength(128)] string Password,
    [property: StringLength(120)] string? DeviceName = null,
    [property: StringLength(24)] string? ClientPlatform = null);

/// <summary>
/// Updates the password for an already authenticated account.
/// </summary>
public sealed record ChangePasswordRequest(
    [property: Required, MaxLength(128)] string CurrentPassword,
    [property: Required, MinLength(12), MaxLength(128)] string NewPassword,
    bool RevokeOtherSessions = true,
    [property: StringLength(256)] string? CurrentRefreshToken = null);

/// <summary>
/// Confirms password before deactivating an account (LGPD soft delete/lock).
/// </summary>
public sealed record DeactivateAccountRequest(
    [property: Required, MaxLength(128)] string CurrentPassword);

/// <summary>
/// A refresh token submitted to rotate or revoke a session.
/// </summary>
public sealed record RefreshTokenRequest(
    [property: Required, StringLength(256, MinimumLength = 32)] string RefreshToken);

/// <summary>
/// Requests a password reset email for an account.
/// </summary>
public sealed record ForgotPasswordRequest(
    [property: Required, EmailAddress, StringLength(256)] string Email);

/// <summary>
/// Submits a password reset token and the replacement password.
/// </summary>
public sealed record ResetPasswordRequest(
    [property: Required, EmailAddress, StringLength(256)] string Email,
    [property: Required, StringLength(2048, MinimumLength = 1)] string Token,
    [property: Required, MinLength(12), MaxLength(128)] string NewPassword);
