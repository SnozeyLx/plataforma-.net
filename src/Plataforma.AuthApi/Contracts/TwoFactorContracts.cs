using System.ComponentModel.DataAnnotations;

namespace Plataforma.AuthApi.Contracts;

/// <summary>
/// Second login step: the challenge returned by <c>POST /api/auth/login</c> plus an authenticator or recovery code.
/// </summary>
public sealed record TwoFactorLoginRequest(
    [property: Required, StringLength(4096, MinimumLength = 16)] string ChallengeToken,
    [property: StringLength(16)] string? Code = null,
    [property: StringLength(32)] string? RecoveryCode = null,
    [property: StringLength(120)] string? DeviceName = null,
    [property: StringLength(24)] string? ClientPlatform = null);

/// <summary>A 6-digit code from the authenticator app.</summary>
public sealed record TwoFactorCodeRequest(
    [property: Required, StringLength(16, MinimumLength = 6)] string Code);

/// <summary>Turns 2FA off: requires the password and a second factor (authenticator or recovery code).</summary>
public sealed record TwoFactorDisableRequest(
    [property: Required, MaxLength(128)] string CurrentPassword,
    [property: StringLength(16)] string? Code = null,
    [property: StringLength(32)] string? RecoveryCode = null);

/// <summary>Whether 2FA is on and how many unused recovery codes remain.</summary>
public sealed record TwoFactorStatusResponse(bool Enabled, int RecoveryCodesLeft);

/// <summary>
/// A new authenticator secret to scan. 2FA is only turned on after a code from it is confirmed.
/// </summary>
/// <param name="SharedKey">The secret, grouped for manual entry.</param>
/// <param name="AuthenticatorUri">The <c>otpauth://</c> URI encoded in the QR code.</param>
/// <param name="QrCodeDataUri">A PNG data URI of the QR code.</param>
public sealed record TwoFactorSetupResponse(string SharedKey, string AuthenticatorUri, string QrCodeDataUri);

/// <summary>Recovery codes, shown once. Each one signs in a single time when the phone is unavailable.</summary>
public sealed record TwoFactorRecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);
