using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Identity;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services;
using Plataforma.Database.Identity;
using QRCoder;

namespace Plataforma.AuthApi.Endpoints;

/// <summary>
/// Two-factor authentication with an authenticator app (TOTP) and single-use recovery codes.
/// </summary>
/// <remarks>
/// Optional per account. Accounts without 2FA sign in exactly as before. With 2FA on, <c>POST /api/auth/login</c>
/// answers <c>401</c> with <c>twoFactorRequired: true</c> and a <c>challengeToken</c>; the client then calls
/// <c>POST /api/auth/login/2fa</c> with that token and a code to receive the session tokens.
/// </remarks>
public static class TwoFactorEndpoints
{
    /// <summary>Number of recovery codes generated each time.</summary>
    public const int RecoveryCodeCount = 10;

    /// <summary>Default issuer label shown in authenticator apps (config <c>TwoFactor:Issuer</c>).</summary>
    public const string DefaultIssuer = "ON FIRE";

    /// <summary>Maps the 2FA login step and the 2FA management routes.</summary>
    public static IEndpointRouteBuilder MapTwoFactorEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/auth/login/2fa", LoginWithSecondFactorAsync)
            .WithTags("Authentication")
            .WithName("LoginTwoFactor")
            .WithSummary("Second login step: exchange the challenge and an authenticator or recovery code for tokens")
            .RequireRateLimiting("strict")
            .Accepts<TwoFactorLoginRequest>("application/json")
            .Produces<AuthTokensResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        var group = endpoints.MapGroup("/api/auth/2fa")
            .WithTags("Two-factor authentication")
            .RequireAuthorization();

        group.MapGet("", GetStatusAsync)
            .WithName("GetTwoFactorStatus")
            .WithSummary("Whether 2FA is on and how many recovery codes remain")
            .Produces<TwoFactorStatusResponse>();

        group.MapPost("/setup", SetupAsync)
            .WithName("SetupTwoFactor")
            .WithSummary("Create a new authenticator secret (QR code); 2FA stays off until a code is confirmed")
            .RequireRateLimiting("strict")
            .Produces<TwoFactorSetupResponse>()
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/enable", EnableAsync)
            .WithName("EnableTwoFactor")
            .WithSummary("Confirm a code from the authenticator app, turn 2FA on and receive recovery codes")
            .RequireRateLimiting("strict")
            .Accepts<TwoFactorCodeRequest>("application/json")
            .Produces<TwoFactorRecoveryCodesResponse>()
            // ProducesValidationProblem already documents 400 (a second 400 breaks the OpenAPI document).
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/recovery-codes", RegenerateRecoveryCodesAsync)
            .WithName("RegenerateTwoFactorRecoveryCodes")
            .WithSummary("Replace all recovery codes (requires a current authenticator code)")
            .RequireRateLimiting("strict")
            .Accepts<TwoFactorCodeRequest>("application/json")
            .Produces<TwoFactorRecoveryCodesResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost("/disable", DisableAsync)
            .WithName("DisableTwoFactor")
            .WithSummary("Turn 2FA off (requires the password and an authenticator or recovery code)")
            .RequireRateLimiting("strict")
            .Accepts<TwoFactorDisableRequest>("application/json")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        return endpoints;
    }

    /// <summary>The problem returned by the password step when the account has 2FA on.</summary>
    public static IResult TwoFactorRequired(ITwoFactorChallengeService challenges, ApplicationUser user) =>
        Results.Problem(
            title: "Two-factor authentication required.",
            detail: "Informe o código do aplicativo autenticador para concluir o login.",
            statusCode: StatusCodes.Status401Unauthorized,
            extensions: new Dictionary<string, object?>
            {
                ["twoFactorRequired"] = true,
                ["challengeToken"] = challenges.Create(user),
                ["challengeExpiresInSeconds"] = (int)challenges.Lifetime.TotalSeconds
            });

    private static async Task<IResult> LoginWithSecondFactorAsync(
        TwoFactorLoginRequest? request,
        HttpContext httpContext,
        UserManager<ApplicationUser> userManager,
        ITwoFactorChallengeService challenges,
        ITokenService tokenService,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return Results.Problem(title: "Envie o corpo da requisição.", statusCode: StatusCodes.Status400BadRequest);
        }

        var validationErrors = EndpointRequestValidation.Validate(request);
        if (validationErrors.Count > 0)
        {
            return Results.ValidationProblem(validationErrors);
        }

        if (string.IsNullOrWhiteSpace(request.Code) == string.IsNullOrWhiteSpace(request.RecoveryCode))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["code"] = ["Informe o código do aplicativo autenticador ou um código de recuperação."]
            });
        }

        var challenge = challenges.Read(request.ChallengeToken);
        var user = challenge is null ? null : await userManager.FindByIdAsync(challenge.Value.UserId.ToString("D"));
        if (challenge is null
            || user is null
            || user.DeactivatedAtUtc is not null
            || !string.Equals(user.SecurityStamp, challenge.Value.SecurityStamp, StringComparison.Ordinal)
            || !await userManager.GetTwoFactorEnabledAsync(user))
        {
            return Results.Problem(
                title: "A verificação expirou. Entre com e-mail e senha novamente.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return Results.Problem(
                title: "Muitas tentativas. Tente novamente em alguns minutos.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!await VerifySecondFactorAsync(userManager, user, request.Code, request.RecoveryCode))
        {
            // Counts toward the same lockout as wrong passwords (5 attempts, 15 minutes).
            await userManager.AccessFailedAsync(user);
            return Results.Problem(
                title: "Código inválido.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        await userManager.ResetAccessFailedCountAsync(user);
        var deviceName = !string.IsNullOrWhiteSpace(request.DeviceName)
            ? request.DeviceName
            : httpContext.Request.Headers.UserAgent.ToString();
        var tokens = await tokenService.CreateTokenPairAsync(user, cancellationToken, request.ClientPlatform, deviceName);
        return Results.Ok(tokens);
    }

    private static async Task<IResult> GetStatusAsync(ClaimsPrincipal principal, UserManager<ApplicationUser> userManager)
    {
        var user = await FindUserAsync(principal, userManager);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var enabled = await userManager.GetTwoFactorEnabledAsync(user);
        return Results.Ok(new TwoFactorStatusResponse(
            enabled,
            enabled ? await userManager.CountRecoveryCodesAsync(user) : 0));
    }

    private static async Task<IResult> SetupAsync(
        ClaimsPrincipal principal,
        UserManager<ApplicationUser> userManager,
        IConfiguration configuration)
    {
        var user = await FindUserAsync(principal, userManager);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        if (await userManager.GetTwoFactorEnabledAsync(user))
        {
            return Results.Problem(
                title: "A autenticação em 2 etapas já está ativa. Desative-a antes de configurar outro aparelho.",
                statusCode: StatusCodes.Status409Conflict);
        }

        // Always a fresh secret: an abandoned setup can never be completed by someone else later.
        await userManager.ResetAuthenticatorKeyAsync(user);
        var key = await userManager.GetAuthenticatorKeyAsync(user)
            ?? throw new InvalidOperationException("The authenticator key was not stored.");

        var issuer = configuration["TwoFactor:Issuer"];
        if (string.IsNullOrWhiteSpace(issuer))
        {
            issuer = DefaultIssuer;
        }

        var account = user.Email ?? user.UserName ?? user.Id.ToString("D");
        var uri = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            "otpauth://totp/{0}:{1}?secret={2}&issuer={0}&digits=6",
            UrlEncoder.Default.Encode(issuer),
            UrlEncoder.Default.Encode(account),
            key);

        using var generator = new QRCodeGenerator();
        using var qrData = generator.CreateQrCode(uri, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(qrData).GetGraphic(6);

        return Results.Ok(new TwoFactorSetupResponse(
            FormatKey(key),
            uri,
            $"data:image/png;base64,{Convert.ToBase64String(png)}"));
    }

    private static async Task<IResult> EnableAsync(
        TwoFactorCodeRequest? request,
        ClaimsPrincipal principal,
        UserManager<ApplicationUser> userManager)
    {
        var user = await FindUserAsync(principal, userManager);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        if (request is null || EndpointRequestValidation.Validate(request) is { Count: > 0 })
        {
            return InvalidCode();
        }

        if (await userManager.GetTwoFactorEnabledAsync(user))
        {
            return Results.Problem(
                title: "A autenticação em 2 etapas já está ativa.",
                statusCode: StatusCodes.Status409Conflict);
        }

        if (string.IsNullOrEmpty(await userManager.GetAuthenticatorKeyAsync(user)))
        {
            return Results.Problem(
                title: "Comece a configuração para gerar o QR code.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (!await VerifyAuthenticatorCodeAsync(userManager, user, request.Code))
        {
            return InvalidCode();
        }

        await userManager.SetTwoFactorEnabledAsync(user, true);
        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount);
        return Results.Ok(new TwoFactorRecoveryCodesResponse([.. codes ?? []]));
    }

    private static async Task<IResult> RegenerateRecoveryCodesAsync(
        TwoFactorCodeRequest? request,
        ClaimsPrincipal principal,
        UserManager<ApplicationUser> userManager)
    {
        var user = await FindUserAsync(principal, userManager);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        if (!await userManager.GetTwoFactorEnabledAsync(user))
        {
            return Results.Problem(
                title: "Ative a autenticação em 2 etapas primeiro.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (request is null
            || EndpointRequestValidation.Validate(request) is { Count: > 0 }
            || !await VerifyAuthenticatorCodeAsync(userManager, user, request.Code))
        {
            return InvalidCode();
        }

        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount);
        return Results.Ok(new TwoFactorRecoveryCodesResponse([.. codes ?? []]));
    }

    private static async Task<IResult> DisableAsync(
        TwoFactorDisableRequest? request,
        ClaimsPrincipal principal,
        UserManager<ApplicationUser> userManager)
    {
        var user = await FindUserAsync(principal, userManager);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        if (request is null || EndpointRequestValidation.Validate(request) is { Count: > 0 })
        {
            return Results.Problem(title: "Informe a senha e um código.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (!await userManager.GetTwoFactorEnabledAsync(user))
        {
            return Results.NoContent();
        }

        if (!await userManager.CheckPasswordAsync(user, request.CurrentPassword))
        {
            return Results.Problem(
                title: "A senha atual informada está incorreta.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (!await VerifySecondFactorAsync(userManager, user, request.Code, request.RecoveryCode))
        {
            return InvalidCode();
        }

        await userManager.SetTwoFactorEnabledAsync(user, false);
        // Drop the old secret, so turning 2FA on again always starts from a new QR code (and new recovery codes).
        await userManager.ResetAuthenticatorKeyAsync(user);
        return Results.NoContent();
    }

    private static async Task<bool> VerifySecondFactorAsync(
        UserManager<ApplicationUser> userManager,
        ApplicationUser user,
        string? code,
        string? recoveryCode)
    {
        if (!string.IsNullOrWhiteSpace(code))
        {
            return await VerifyAuthenticatorCodeAsync(userManager, user, code);
        }

        if (!string.IsNullOrWhiteSpace(recoveryCode))
        {
            var normalized = recoveryCode.Trim().Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
            return (await userManager.RedeemTwoFactorRecoveryCodeAsync(user, normalized)).Succeeded;
        }

        return false;
    }

    /// <summary>Checks a 6-digit authenticator code (spaces and dashes tolerated). Also used to confirm withdrawals.</summary>
    internal static Task<bool> VerifyAuthenticatorCodeAsync(
        UserManager<ApplicationUser> userManager,
        ApplicationUser user,
        string code)
    {
        var normalized = code.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        return normalized.Length == 6 && normalized.All(char.IsAsciiDigit)
            ? userManager.VerifyTwoFactorTokenAsync(user, userManager.Options.Tokens.AuthenticatorTokenProvider, normalized)
            : Task.FromResult(false);
    }

    private static async Task<ApplicationUser?> FindUserAsync(ClaimsPrincipal principal, UserManager<ApplicationUser> userManager)
    {
        if (!Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId))
        {
            return null;
        }

        var user = await userManager.FindByIdAsync(userId.ToString("D"));
        return user is null || user.DeactivatedAtUtc is not null ? null : user;
    }

    private static IResult InvalidCode() =>
        Results.Problem(title: "Código inválido.", statusCode: StatusCodes.Status400BadRequest);

    private static string FormatKey(string key)
    {
        var builder = new StringBuilder();
        for (var index = 0; index < key.Length; index += 4)
        {
            if (index > 0)
            {
                builder.Append(' ');
            }

            builder.Append(key.AsSpan(index, Math.Min(4, key.Length - index)));
        }

        return builder.ToString().ToLowerInvariant();
    }
}
