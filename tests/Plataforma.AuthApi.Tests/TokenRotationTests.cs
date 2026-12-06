using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services;
using Plataforma.Database;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace Plataforma.AuthApi.Tests;

/// <summary>
/// Refresh token rotation: parallel refreshes of the same session must not sign the player out,
/// while a real replay (late, or after sign-out) still revokes the whole session.
/// </summary>
[TestClass]
public sealed class TokenRotationTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private TestDatabase database = null!;
    private ManualTimeProvider clock = null!;
    private Guid userId;

    [TestInitialize]
    public async Task InitializeAsync()
    {
        database = new TestDatabase();
        clock = new ManualTimeProvider(Start);
        userId = await database.AddUserAsync("sessao");
    }

    [TestCleanup]
    public void Cleanup() => database.Dispose();

    [TestMethod]
    public async Task SameTokenRightAfterRotation_GetsASiblingPair_AndTheSessionSurvives()
    {
        var first = await LoginAsync();
        var rotated = await RotateAsync(first.RefreshToken);
        Assert.IsNotNull(rotated);

        clock.Advance(TimeSpan.FromSeconds(5));
        var late = await RotateAsync(first.RefreshToken);

        Assert.IsNotNull(late, "A parallel request with the same token must not end the session.");
        Assert.AreNotEqual(rotated.RefreshToken, late.RefreshToken);
        Assert.IsNotNull(await RotateAsync(rotated.RefreshToken), "The first new token stays valid.");
        Assert.IsNotNull(await RotateAsync(late.RefreshToken), "The sibling token is valid too.");
    }

    [TestMethod]
    public async Task SameTokenAfterTheGraceWindow_RevokesTheWholeSession()
    {
        var first = await LoginAsync();
        var rotated = await RotateAsync(first.RefreshToken);

        clock.Advance(TimeSpan.FromSeconds(31));
        Assert.IsNull(await RotateAsync(first.RefreshToken));

        Assert.IsNull(await RotateAsync(rotated!.RefreshToken), "A replay must revoke the tokens issued after it.");
    }

    [TestMethod]
    public async Task OldTokenAfterSignOut_IsRefusedEvenInsideTheWindow()
    {
        var first = await LoginAsync();
        var rotated = await RotateAsync(first.RefreshToken);
        await WithTokensAsync(tokens => tokens.RevokeRefreshTokenAsync(rotated!.RefreshToken, default));

        Assert.IsNull(await RotateAsync(first.RefreshToken));
    }

    [TestMethod]
    public async Task ParallelRefreshes_AllSucceed()
    {
        TestDatabase.RequireMySqlForConcurrency();
        var first = await LoginAsync();

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => RotateAsync(first.RefreshToken))));

        Assert.IsTrue(results.All(result => result is not null), "Every parallel refresh must keep the player signed in.");
        await using var context = database.CreateContext();
        Assert.IsTrue(await context.RefreshTokens.AnyAsync(token => token.UserId == userId && token.RevokedAtUtc == null));
    }

    private Task<AuthTokensResponse> LoginAsync() =>
        WithTokensAsync(async tokens =>
        {
            await using var context = database.CreateContext();
            var user = await context.Users.SingleAsync(entry => entry.Id == userId);
            return await tokens.CreateTokenPairAsync(user, default);
        });

    private Task<AuthTokensResponse?> RotateAsync(string refreshToken) =>
        WithTokensAsync(tokens => tokens.RotateRefreshTokenAsync(refreshToken, default));

    private async Task<T> WithTokensAsync<T>(Func<TokenService, Task<T>> action)
    {
        await using var context = database.CreateContext();
        return await action(CreateService(context));
    }

    private async Task WithTokensAsync(Func<TokenService, Task> action)
    {
        await using var context = database.CreateContext();
        await action(CreateService(context));
    }

    private TokenService CreateService(PlatformDbContext context) => new(
        context,
        OptionsFactory.Create(new JwtOptions
        {
            Issuer = "test",
            Audience = "test",
            SigningKeyBase64 = Convert.ToBase64String(new byte[32])
        }),
        clock,
        NullLogger<TokenService>.Instance);
}
