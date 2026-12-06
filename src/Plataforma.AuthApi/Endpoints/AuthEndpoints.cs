using System.IO;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MailKit.Net.Smtp;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services;
using Plataforma.Database;
using Plataforma.Database.Identity;

namespace Plataforma.AuthApi.Endpoints;

/// <summary>
/// Maps account registration and session endpoints.
/// </summary>
public static class AuthEndpoints
{
    /// <summary>
    /// Adds the authentication endpoints to the application.
    /// </summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The route group containing the authentication endpoints.</returns>
    public static RouteGroupBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/auth")
            .WithTags("Authentication");

        group.MapPost("/register", RegisterAsync)
            .WithName("RegisterAccount")
            .WithSummary("Register a platform account")
            .WithDescription("Creates an account. Email verification is not configured in this initial version.")
            .RequireRateLimiting("strict")
            .Accepts<RegisterRequest>("application/json")
            .Produces<RegisterResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/login", LoginAsync)
            .WithName("Login")
            .WithSummary("Authenticate an account")
            .WithDescription("Validates the account password and returns an access token and a refresh token. When the account has two-factor authentication on, answers 401 with `twoFactorRequired: true` and a `challengeToken` (valid 5 minutes) instead: send it with a code to `POST /api/auth/login/2fa`.")
            .RequireRateLimiting("strict")
            .Accepts<LoginRequest>("application/json")
            .Produces<AuthTokensResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/refresh", RefreshAsync)
            .WithName("RefreshSession")
            .WithSummary("Rotate a refresh token")
            .WithDescription("Consumes the supplied refresh token and returns a replacement token pair.")
            .RequireRateLimiting("strict")
            .Accepts<RefreshTokenRequest>("application/json")
            .Produces<AuthTokensResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/logout", LogoutAsync)
            .WithName("Logout")
            .WithSummary("Revoke a refresh token family")
            .RequireRateLimiting("standard")
            .Accepts<RefreshTokenRequest>("application/json")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem();

        group.MapPost("/forgot-password", RequestPasswordResetAsync)
            .WithName("RequestPasswordReset")
            .WithSummary("Request a password reset email")
            .WithDescription("Returns a generic response so account existence is not disclosed.")
            .RequireRateLimiting("strict")
            .Accepts<ForgotPasswordRequest>("application/json")
            .Produces<PasswordResetRequestedResponse>(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/reset-password", ResetPasswordAsync)
            .WithName("ResetPassword")
            .WithSummary("Set a new password with a reset token")
            .RequireRateLimiting("strict")
            .Accepts<ResetPasswordRequest>("application/json")
            .Produces<PasswordResetResponse>()
            .ProducesValidationProblem();

        group.MapGet("/me", GetCurrentUser)
            .WithName("GetCurrentUser")
            .WithSummary("Get the current account")
            .RequireAuthorization()
            .Produces<CurrentUserResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPut("/password", ChangePasswordAsync)
            .WithName("ChangePassword")
            .WithSummary("Change password while logged in")
            .RequireAuthorization()
            .RequireRateLimiting("strict")
            .Accepts<ChangePasswordRequest>("application/json")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/sessions", GetSessionsAsync)
            .WithName("GetActiveSessions")
            .WithSummary("List active device sessions")
            .RequireAuthorization()
            .Produces<IReadOnlyList<SessionInfoResponse>>();

        group.MapDelete("/sessions/others", RevokeOtherSessionsAsync)
            .WithName("RevokeOtherSessions")
            .WithSummary("Revoke all active sessions except the current one")
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent);

        group.MapDelete("/sessions/{familyId:guid}", RevokeSessionAsync)
            .WithName("RevokeSessionByFamily")
            .WithSummary("Revoke a specific device session")
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost("/account/deactivate", DeactivateAccountAsync)
            .WithName("DeactivateAccount")
            .WithSummary("Deactivate the authenticated account (LGPD)")
            .RequireAuthorization()
            .RequireRateLimiting("strict")
            .Accepts<DeactivateAccountRequest>("application/json")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem();

        return group;
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest? request,
        UserManager<ApplicationUser> userManager,
        IFriendService friendService,
        PlatformDbContext dbContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return MissingRequestBody();
        }

        var validationErrors = EndpointRequestValidation.Validate(request);
        if (request.AcceptTerms == false)
        {
            validationErrors[nameof(request.AcceptTerms)] =
                ["É necessário aceitar os Termos de Uso e a Política de Privacidade."];
        }

        if (validationErrors.Count > 0)
        {
            return Results.ValidationProblem(validationErrors);
        }

        var email = request.Email.Trim();
        var playerName = request.PlayerName.Trim();
        var normalizedPlayerName = FriendService.NormalizePlayerName(playerName);
        if (await friendService.IsPlayerNameTakenAsync(
            normalizedPlayerName,
            exceptUserId: null,
            cancellationToken))
        {
            return Results.Problem(
                title: "This gamertag is already in use.",
                statusCode: StatusCodes.Status409Conflict);
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            PlayerName = playerName,
            NormalizedPlayerName = normalizedPlayerName,
            AcceptedTermsAtUtc = timeProvider.GetUtcNow().UtcDateTime
        };
        IdentityResult result;
        try
        {
            result = await userManager.CreateAsync(user, request.Password);
        }
        catch (DbUpdateException)
        {
            if (await friendService.IsPlayerNameTakenAsync(
                normalizedPlayerName,
                exceptUserId: null,
                cancellationToken))
            {
                return Results.Problem(
                    title: "This gamertag is already in use.",
                    statusCode: StatusCodes.Status409Conflict);
            }

            throw;
        }

        if (result.Succeeded)
        {
            await PlatformAchievementTracker.TryIncrementAsync(
                dbContext,
                user.Id,
                "FIRST_SPARK",
                1,
                timeProvider.GetUtcNow().UtcDateTime,
                cancellationToken);
            return Results.Json(
                new RegisterResponse(user.Id, user.Email!, user.PlayerName!),
                statusCode: StatusCodes.Status201Created);
        }

        if (result.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
        {
            return Results.Problem(
                title: "An account with this email already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        var identityErrors = result.Errors
            .GroupBy(error => error.Code)
            .ToDictionary(
                group => group.Key,
                group => group.Select(error => error.Description).ToArray());
        return Results.ValidationProblem(identityErrors);
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest? request,
        HttpContext httpContext,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ITokenService tokenService,
        ITwoFactorChallengeService twoFactorChallenges,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return MissingRequestBody();
        }

        var validationErrors = EndpointRequestValidation.Validate(request);
        if (validationErrors.Count > 0)
        {
            return Results.ValidationProblem(validationErrors);
        }

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            return Results.Problem(
                title: "Invalid email or password.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        if (user.DeactivatedAtUtc is not null)
        {
            return Results.Problem(
                title: "This account has been deactivated.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        var signInResult = await signInManager.CheckPasswordSignInAsync(
            user,
            request.Password,
            lockoutOnFailure: true);
        if (!signInResult.Succeeded)
        {
            return Results.Problem(
                title: "Invalid email or password.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        // Password is right; accounts with 2FA still need a code (POST /api/auth/login/2fa) before any token.
        if (await userManager.GetTwoFactorEnabledAsync(user))
        {
            return TwoFactorEndpoints.TwoFactorRequired(twoFactorChallenges, user);
        }

        var deviceName = !string.IsNullOrWhiteSpace(request.DeviceName)
            ? request.DeviceName
            : httpContext.Request.Headers.UserAgent.ToString();
        var tokens = await tokenService.CreateTokenPairAsync(
            user,
            cancellationToken,
            request.ClientPlatform,
            deviceName);
        return Results.Ok(tokens);
    }

    private static async Task<IResult> RefreshAsync(
        RefreshTokenRequest? request,
        ITokenService tokenService,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return MissingRequestBody();
        }

        var validationErrors = EndpointRequestValidation.Validate(request);
        if (validationErrors.Count > 0)
        {
            return Results.ValidationProblem(validationErrors);
        }

        var tokens = await tokenService.RotateRefreshTokenAsync(request.RefreshToken, cancellationToken);
        return tokens is null
            ? Results.Problem(
                title: "The refresh token is invalid, expired, or has already been used.",
                statusCode: StatusCodes.Status401Unauthorized)
            : Results.Ok(tokens);
    }

    private static async Task<IResult> LogoutAsync(
        RefreshTokenRequest? request,
        ITokenService tokenService,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return MissingRequestBody();
        }

        var validationErrors = EndpointRequestValidation.Validate(request);
        if (validationErrors.Count > 0)
        {
            return Results.ValidationProblem(validationErrors);
        }

        await tokenService.RevokeRefreshTokenAsync(request.RefreshToken, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> RequestPasswordResetAsync(
        ForgotPasswordRequest? request,
        UserManager<ApplicationUser> userManager,
        IPasswordResetEmailSender emailSender,
        IOptions<PasswordResetOptions> passwordResetOptions,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return MissingRequestBody();
        }

        var validationErrors = EndpointRequestValidation.Validate(request);
        if (validationErrors.Count > 0)
        {
            return Results.ValidationProblem(validationErrors);
        }

        if (!emailSender.IsConfigured
            || !TryGetPasswordResetPageUrl(passwordResetOptions.Value.PublicUrl, out var resetPageUrl))
        {
            return Results.Problem(
                title: "Password reset email delivery is not configured.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null || string.IsNullOrWhiteSpace(user.Email))
        {
            return PasswordResetRequested();
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var resetUrl = QueryHelpers.AddQueryString(
            resetPageUrl,
            new Dictionary<string, string?>
            {
                ["email"] = user.Email,
                ["token"] = encodedToken
            });

        var logger = loggerFactory.CreateLogger("Plataforma.AuthApi.PasswordReset");
        try
        {
            await emailSender.SendPasswordResetAsync(user.Email, resetUrl, cancellationToken);
        }
        catch (Exception exception) when (
            exception is SmtpCommandException
                or SmtpProtocolException
                or IOException
                or SocketException
                or AuthenticationException
                or MailKit.Security.AuthenticationException)
        {
            logger.LogError(exception, "Password reset email delivery failed.");
        }

        return PasswordResetRequested();
    }

    private static async Task<IResult> ResetPasswordAsync(
        ResetPasswordRequest? request,
        UserManager<ApplicationUser> userManager,
        ITokenService tokenService,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return MissingRequestBody();
        }

        var validationErrors = EndpointRequestValidation.Validate(request);
        if (validationErrors.Count > 0)
        {
            return Results.ValidationProblem(validationErrors);
        }

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            return InvalidPasswordResetToken();
        }

        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Token));
        }
        catch (FormatException)
        {
            return InvalidPasswordResetToken();
        }

        var result = await userManager.ResetPasswordAsync(user, token, request.NewPassword);
        if (result.Succeeded)
        {
            await tokenService.RevokeAllRefreshTokensAsync(user.Id, cancellationToken);
            return Results.Ok(new PasswordResetResponse("Your password has been reset."));
        }

        if (result.Errors.Any(error => error.Code == "InvalidToken"))
        {
            return InvalidPasswordResetToken();
        }

        var identityErrors = result.Errors
            .GroupBy(error => error.Code)
            .ToDictionary(
                group => group.Key,
                group => group.Select(error => error.Description).ToArray());
        return Results.ValidationProblem(identityErrors);
    }

    private static IResult PasswordResetRequested() =>
        Results.Json(
            new PasswordResetRequestedResponse(
                "If an account exists for this email, a password reset link will be sent."),
            statusCode: StatusCodes.Status202Accepted);

    private static bool TryGetPasswordResetPageUrl(string configuredUrl, out string resetPageUrl)
    {
        resetPageUrl = string.Empty;
        if (!Uri.TryCreate(configuredUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        resetPageUrl = uri.AbsoluteUri;
        return true;
    }

    private static IResult InvalidPasswordResetToken() =>
        Results.Problem(
            title: "The password reset link is invalid or has expired.",
            statusCode: StatusCodes.Status400BadRequest);

    private static async Task<IResult> GetCurrentUser(
        ClaimsPrincipal principal,
        UserManager<ApplicationUser> userManager,
        IOptions<PlatformAdminOptions> adminOptions,
        PlatformDbContext database,
        CancellationToken cancellationToken)
    {
        var subject = principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(subject, out var userId))
        {
            return Results.Unauthorized();
        }

        var email = principal.FindFirstValue(JwtRegisteredClaimNames.Email);
        var playerName = principal.FindFirstValue("player_name");
        var isAdmin = await AdminAuthorizationHelper.IsAdminAsync(
            principal,
            userId,
            adminOptions.Value,
            userManager);
        var isStudioMember = await database.StudioMembers.AnyAsync(member => member.UserId == userId, cancellationToken);
        return Results.Ok(new CurrentUserResponse(
            userId,
            email ?? string.Empty,
            string.IsNullOrWhiteSpace(playerName) ? null : playerName,
            isAdmin,
            isStudioMember));
    }

    private static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest? request,
        ClaimsPrincipal principal,
        UserManager<ApplicationUser> userManager,
        ITokenService tokenService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId))
        {
            return Results.Unauthorized();
        }

        if (request is null)
        {
            return MissingRequestBody();
        }

        var validationErrors = EndpointRequestValidation.Validate(request);
        if (validationErrors.Count > 0)
        {
            return Results.ValidationProblem(validationErrors);
        }

        var user = await userManager.FindByIdAsync(userId.ToString("D"));
        if (user is null || user.DeactivatedAtUtc is not null)
        {
            return Results.Unauthorized();
        }

        var result = await userManager.ChangePasswordAsync(
            user,
            request.CurrentPassword,
            request.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code == "PasswordMismatch"))
            {
                return Results.Problem(
                    title: "A senha atual informada está incorreta.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var identityErrors = result.Errors
                .GroupBy(error => error.Code)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(error => error.Description).ToArray());
            return Results.ValidationProblem(identityErrors);
        }

        if (request.RevokeOtherSessions)
        {
            await tokenService.RevokeOtherSessionsAsync(
                user.Id,
                request.CurrentRefreshToken,
                cancellationToken);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> GetSessionsAsync(
        ClaimsPrincipal principal,
        ITokenService tokenService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId))
        {
            return Results.Unauthorized();
        }

        var sessions = await tokenService.GetActiveSessionsAsync(userId, cancellationToken);
        return Results.Ok(sessions);
    }

    private static async Task<IResult> RevokeSessionAsync(
        Guid familyId,
        ClaimsPrincipal principal,
        ITokenService tokenService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId))
        {
            return Results.Unauthorized();
        }

        var revoked = await tokenService.RevokeSessionFamilyAsync(userId, familyId, cancellationToken);
        return revoked ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> RevokeOtherSessionsAsync(
        string? keepRefreshToken,
        ClaimsPrincipal principal,
        ITokenService tokenService,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId))
        {
            return Results.Unauthorized();
        }

        await tokenService.RevokeOtherSessionsAsync(userId, keepRefreshToken, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> DeactivateAccountAsync(
        DeactivateAccountRequest? request,
        ClaimsPrincipal principal,
        UserManager<ApplicationUser> userManager,
        ITokenService tokenService,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId))
        {
            return Results.Unauthorized();
        }

        if (request is null)
        {
            return MissingRequestBody();
        }

        var validationErrors = EndpointRequestValidation.Validate(request);
        if (validationErrors.Count > 0)
        {
            return Results.ValidationProblem(validationErrors);
        }

        var user = await userManager.FindByIdAsync(userId.ToString("D"));
        if (user is null)
        {
            return Results.Unauthorized();
        }

        if (!await userManager.CheckPasswordAsync(user, request.CurrentPassword))
        {
            return Results.Problem(
                title: "A senha atual informada está incorreta.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        user.DeactivatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.MaxValue;
        await userManager.UpdateAsync(user);
        await tokenService.RevokeAllRefreshTokensAsync(user.Id, cancellationToken);

        return Results.NoContent();
    }

    private static IResult MissingRequestBody() =>
        Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["request"] = ["A JSON request body is required."]
        });
}
