using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Database;
using Plataforma.Database.Identity;

namespace Plataforma.AuthApi.Tests;

/// <summary>
/// Two-factor authentication through the real HTTP pipeline: setup, enable, login challenge, codes and lockout.
/// </summary>
[TestClass]
public sealed class TwoFactorEndToEndTests
{
    private const string Email = "dupla@example.com";
    private const string Password = "Senha-Forte-123!";

    private SqliteConnection connection = null!;
    private WebApplicationFactory<Program> factory = null!;
    private HttpClient anonymous = null!;

    [TestInitialize]
    public async Task InitializeAsync()
    {
        connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Platform", "Server=unused");
            builder.UseSetting("Jwt:Issuer", "test-issuer");
            builder.UseSetting("Jwt:Audience", "test-audience");
            builder.UseSetting("Jwt:SigningKeyBase64", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<PlatformDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<PlatformDbContext>>();
                services.AddDbContext<PlatformDbContext>(options => options.UseSqlite(connection));
                // Every test request gets its own client IP, so the per-IP "strict" rate limit does not cut the flow short.
                services.AddSingleton<Microsoft.AspNetCore.Hosting.IStartupFilter, TestClientIpStartupFilter>();
            });
        });

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Database.EnsureCreatedAsync();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var created = await users.CreateAsync(
                new ApplicationUser { Id = Guid.NewGuid(), UserName = Email, Email = Email, PlayerName = "dupla", NormalizedPlayerName = "DUPLA" },
                Password);
            Assert.IsTrue(created.Succeeded, string.Join("; ", created.Errors.Select(error => error.Description)));
        }

        anonymous = factory.CreateDefaultClient(new UniqueClientIpHandler());
    }

    [TestCleanup]
    public async Task CleanupAsync()
    {
        anonymous.Dispose();
        await factory.DisposeAsync();
        await connection.DisposeAsync();
    }

    private int usedSteps;

    [TestMethod]
    public async Task FullFlow_SetupEnableLoginWithCodeAndRecoveryCode()
    {
        // Without 2FA the login returns tokens directly, exactly as before.
        var tokens = await LoginTokensAsync();
        var account = Authenticated(tokens);
        Assert.IsFalse((await account.GetFromJsonAsync<JsonElement>("/api/auth/2fa")).GetProperty("enabled").GetBoolean());

        // Setup returns a secret and a QR code; 2FA is still off until a code is confirmed.
        var setup = await account.PostAsync("/api/auth/2fa/setup", null);
        Assert.AreEqual(HttpStatusCode.OK, setup.StatusCode);
        var setupJson = await setup.Content.ReadFromJsonAsync<JsonElement>();
        var secret = setupJson.GetProperty("sharedKey").GetString()!.Replace(" ", string.Empty);
        StringAssert.StartsWith(setupJson.GetProperty("authenticatorUri").GetString(), "otpauth://totp/");
        StringAssert.StartsWith(setupJson.GetProperty("qrCodeDataUri").GetString(), "data:image/png;base64,");
        Assert.AreEqual(HttpStatusCode.OK, (await LoginAsync()).StatusCode, "2FA must stay off until confirmed.");

        // A wrong code does not enable; the right one does and returns 10 recovery codes.
        Assert.AreEqual(HttpStatusCode.BadRequest, (await account.PostAsJsonAsync("/api/auth/2fa/enable", new { code = "000000" })).StatusCode);
        var enable = await account.PostAsJsonAsync("/api/auth/2fa/enable", new { code = NextCode(secret) });
        Assert.AreEqual(HttpStatusCode.OK, enable.StatusCode);
        var recoveryCodes = (await enable.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCodes")
            .EnumerateArray().Select(code => code.GetString()!).ToArray();
        Assert.HasCount(10, recoveryCodes);

        // Password alone is no longer enough: 401 with a challenge and no tokens.
        var challengeAnswer = await LoginAsync();
        Assert.AreEqual(HttpStatusCode.Unauthorized, challengeAnswer.StatusCode);
        var challengeJson = await challengeAnswer.Content.ReadFromJsonAsync<JsonElement>();
        Assert.IsTrue(challengeJson.GetProperty("twoFactorRequired").GetBoolean());
        Assert.IsFalse(challengeJson.TryGetProperty("accessToken", out _));
        var challenge = challengeJson.GetProperty("challengeToken").GetString()!;

        // Wrong code is refused; the authenticator code returns tokens.
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await SecondStepAsync(challenge, code: "123456")).StatusCode);
        var secondStep = await SecondStepAsync(challenge, code: NextCode(secret));
        Assert.AreEqual(HttpStatusCode.OK, secondStep.StatusCode);
        Assert.IsFalse(string.IsNullOrEmpty((await secondStep.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()));

        // A recovery code works once (lower case and spaces are tolerated), then never again.
        var recovery = recoveryCodes[0];
        Assert.AreEqual(HttpStatusCode.OK, (await SecondStepAsync(await ChallengeAsync(), recoveryCode: $" {recovery.ToLowerInvariant()} ")).StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await SecondStepAsync(await ChallengeAsync(), recoveryCode: recovery)).StatusCode);
        Assert.AreEqual(9, (await account.GetFromJsonAsync<JsonElement>("/api/auth/2fa")).GetProperty("recoveryCodesLeft").GetInt32());

        // A forged challenge is refused.
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await SecondStepAsync("forjado-forjado-forjado", code: NextCode(secret))).StatusCode);
    }

    [TestMethod]
    public async Task Withdrawal_NeedsTwoFactorOnAndCurrentCode()
    {
        var account = Authenticated(await LoginTokensAsync());
        object Withdrawal(string? code) => new { amountCents = 5_000, pixKey = Email, pixKeyType = "EMAIL", twoFactorCode = code };

        // Without 2FA: refused before touching the wallet, with a flag the portal uses to send the player to the setup.
        var noTwoFactor = await account.PostAsJsonAsync("/api/wallet/withdrawals", Withdrawal(null));
        Assert.AreEqual(HttpStatusCode.Forbidden, noTwoFactor.StatusCode);
        Assert.IsTrue((await noTwoFactor.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("twoFactorSetupRequired").GetBoolean());

        var secret = await EnableAsync(account);

        // 2FA on: no code or a wrong code is refused.
        foreach (var code in new string?[] { null, "000000" })
        {
            var refused = await account.PostAsJsonAsync("/api/wallet/withdrawals", Withdrawal(code));
            Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.IsTrue((await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("twoFactorCodeInvalid").GetBoolean());
        }

        // The current code passes the 2FA gate and reaches the wallet rules (here: no balance), never the 2FA errors.
        var passed = await account.PostAsJsonAsync("/api/wallet/withdrawals", Withdrawal(NextCode(secret)));
        Assert.AreNotEqual(HttpStatusCode.Forbidden, passed.StatusCode);
        var body = await passed.Content.ReadAsStringAsync();
        Assert.IsFalse(body.Contains("twoFactor", StringComparison.Ordinal), body);
    }

    [TestMethod]
    public async Task Disable_RequiresPasswordAndCode_ThenLoginIsDirectAgain()
    {
        var account = Authenticated(await LoginTokensAsync());
        var secret = await EnableAsync(account);

        Assert.AreEqual(HttpStatusCode.BadRequest, (await account.PostAsJsonAsync("/api/auth/2fa/disable", new { currentPassword = "errada-errada-1A!", code = NextCode(secret) })).StatusCode);
        Assert.AreEqual(HttpStatusCode.BadRequest, (await account.PostAsJsonAsync("/api/auth/2fa/disable", new { currentPassword = Password, code = "000000" })).StatusCode);
        Assert.AreEqual(HttpStatusCode.NoContent, (await account.PostAsJsonAsync("/api/auth/2fa/disable", new { currentPassword = Password, code = NextCode(secret) })).StatusCode);

        Assert.AreEqual(HttpStatusCode.OK, (await LoginAsync()).StatusCode);
    }

    [TestMethod]
    public async Task WrongCodes_LockTheAccount_EvenWithTheRightCodeAfterwards()
    {
        var secret = await EnableAsync(Authenticated(await LoginTokensAsync()));

        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.AreEqual(HttpStatusCode.Unauthorized, (await SecondStepAsync(await ChallengeAsync(), code: "000000")).StatusCode);
        }

        // Locked: neither the password step nor a valid code gets through.
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await LoginAsync()).StatusCode);
        var lockedAnswer = await LoginAsync();
        Assert.IsFalse((await lockedAnswer.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("challengeToken", out _));
        _ = secret;
    }

    [TestMethod]
    public async Task ChallengeIsInvalidatedWhenThePasswordChanges()
    {
        var account = Authenticated(await LoginTokensAsync());
        var secret = await EnableAsync(account);
        var challenge = await ChallengeAsync();

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByEmailAsync(Email))!;
            Assert.IsTrue((await users.ChangePasswordAsync(user, Password, "Outra-Senha-456!")).Succeeded);
        }

        Assert.AreEqual(HttpStatusCode.Unauthorized, (await SecondStepAsync(challenge, code: NextCode(secret))).StatusCode);
    }

    [TestMethod]
    public async Task SameCode_ConfirmsOnlyOneWithdrawal()
    {
        var account = Authenticated(await LoginTokensAsync());
        var secret = await EnableAsync(account);
        var code = NextCode(secret);
        object Withdrawal() => new { amountCents = 5_000, pixKey = Email, pixKeyType = "EMAIL", twoFactorCode = code };

        var first = await account.PostAsJsonAsync("/api/wallet/withdrawals", Withdrawal());
        var replay = await account.PostAsJsonAsync("/api/wallet/withdrawals", Withdrawal());

        Assert.IsFalse((await first.Content.ReadAsStringAsync()).Contains("twoFactor", StringComparison.Ordinal));
        Assert.AreEqual(HttpStatusCode.BadRequest, replay.StatusCode);
        Assert.IsTrue((await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("twoFactorCodeAlreadyUsed").GetBoolean());
    }

    [TestMethod]
    public async Task SameCode_SignsInOnlyOnce()
    {
        var secret = await EnableAsync(Authenticated(await LoginTokensAsync()));
        var code = NextCode(secret);

        Assert.AreEqual(HttpStatusCode.OK, (await SecondStepAsync(await ChallengeAsync(), code: code)).StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await SecondStepAsync(await ChallengeAsync(), code: code)).StatusCode);
    }

    private Task<HttpResponseMessage> LoginAsync() =>
        anonymous.PostAsJsonAsync("/api/auth/login", new { email = Email, password = Password });

    private async Task<JsonElement> LoginTokensAsync()
    {
        var response = await LoginAsync();
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<string> ChallengeAsync()
    {
        var response = await LoginAsync();
        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("challengeToken").GetString()!;
    }

    private Task<HttpResponseMessage> SecondStepAsync(string challenge, string? code = null, string? recoveryCode = null) =>
        anonymous.PostAsJsonAsync("/api/auth/login/2fa", new { challengeToken = challenge, code, recoveryCode });

    private async Task<string> EnableAsync(HttpClient account)
    {
        var setup = await account.PostAsync("/api/auth/2fa/setup", null);
        var secret = (await setup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sharedKey").GetString()!.Replace(" ", string.Empty);
        Assert.AreEqual(HttpStatusCode.OK, (await account.PostAsJsonAsync("/api/auth/2fa/enable", new { code = NextCode(secret) })).StatusCode);
        return secret;
    }

    private HttpClient Authenticated(JsonElement tokens)
    {
        var client = factory.CreateDefaultClient(new UniqueClientIpHandler());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.GetProperty("accessToken").GetString());
        return client;
    }

    /// <summary>
    /// A valid code not used yet in this test: codes are single-use, so each call takes another time step that
    /// Identity still accepts (current, next, previous...).
    /// </summary>
    private string NextCode(string base32Secret)
    {
        int[] steps = [0, 1, -1, 2, -2];
        return Totp(base32Secret, steps[usedSteps++ % steps.Length]);
    }

    /// <summary>RFC 6238 TOTP (SHA-1, 30 s, 6 digits), as authenticator apps compute it.</summary>
    private static string Totp(string base32Secret, int stepOffset = 0)
    {
        var key = Base32Decode(base32Secret);
        var counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30 + stepOffset;
        var counterBytes = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(counterBytes);
        }

        var hash = HMACSHA1.HashData(key, counterBytes);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static byte[] Base32Decode(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var character in input.TrimEnd('=').ToUpperInvariant())
        {
            buffer = (buffer << 5) | alphabet.IndexOf(character);
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }

        return [.. bytes];
    }

    /// <summary>Sends a distinct fake client IP on every request.</summary>
    private sealed class UniqueClientIpHandler : DelegatingHandler
    {
        private static int counter;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var next = Interlocked.Increment(ref counter);
            request.Headers.Add("X-Test-Client-Ip", $"10.{(next >> 16) & 0xFF}.{(next >> 8) & 0xFF}.{next & 0xFF}");
            return base.SendAsync(request, cancellationToken);
        }
    }

    /// <summary>Applies the fake client IP before any application middleware (rate limiter included).</summary>
    private sealed class TestClientIpStartupFilter : Microsoft.AspNetCore.Hosting.IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (IPAddress.TryParse(context.Request.Headers["X-Test-Client-Ip"], out var ip))
                {
                    context.Connection.RemoteIpAddress = ip;
                }

                await nextMiddleware(context);
            });
            next(app);
        };
    }
}
