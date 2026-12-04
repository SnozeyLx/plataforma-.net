using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Plataforma.AuthApi.Services.Payments;
using Plataforma.Database;
using Plataforma.Database.Entities;
using Plataforma.Database.Identity;

namespace Plataforma.AuthApi.Tests;

/// <summary>
/// Runs the real HTTP pipeline (routing, auth, raw-body signature check) over SQLite with a fake Woovi client.
/// </summary>
[TestClass]
public sealed class WalletEndToEndTests
{
    private const string Issuer = "test-issuer";
    private const string Audience = "test-audience";
    private static readonly byte[] JwtKey = RandomNumberGenerator.GetBytes(32);

    [TestMethod]
    public async Task TopUp_IsCreditedOnlyBySignedWebhook_ThenBuysAGame()
    {
        using var woovi = RSA.Create(2048);
        using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        await using var factory = CreateFactory(connection, woovi.ExportSubjectPublicKeyInfoPem());
        var userId = await SeedAsync(factory, "comprador");
        var client = Authenticated(factory, userId);

        // 1. Top-up creates a Pix charge.
        var deposit = await client.PostAsJsonAsync("/api/wallet/deposits", new { amountCents = 10_000 });
        Assert.AreEqual(HttpStatusCode.Created, deposit.StatusCode);
        var depositJson = await deposit.Content.ReadFromJsonAsync<JsonElement>();
        var depositId = depositJson.GetProperty("depositId").GetString()!;
        Assert.IsFalse(string.IsNullOrEmpty(depositJson.GetProperty("pix").GetProperty("brCode").GetString()));

        var payload = Encoding.UTF8.GetBytes(
            $$$"""{"event":"OPENPIX:CHARGE_COMPLETED","charge":{"correlationID":"{{{depositId}}}","value":10000,"status":"COMPLETED"},"pix":{"value":10000,"transactionID":"e2e"},"account":{"environment":"TESTING"}}""");
        var webhook = factory.CreateClient();

        // 2. A forged webhook is rejected and credits nothing.
        using var attacker = RSA.Create(2048);
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await PostWebhookAsync(webhook, payload, Sign(attacker, payload))).StatusCode);
        Assert.AreEqual(0L, await BalanceAsync(client));

        // 3. The signed webhook credits the balance; a retry does not credit twice.
        Assert.AreEqual(HttpStatusCode.OK, (await PostWebhookAsync(webhook, payload, Sign(woovi, payload))).StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, (await PostWebhookAsync(webhook, payload, Sign(woovi, payload))).StatusCode);
        Assert.AreEqual(10_000L, await BalanceAsync(client));

        // 4. A paid game is bought with the balance through the regular checkout.
        var checkout = await client.PostAsJsonAsync("/api/store/checkout", new { gameSlugs = new[] { "circuito-celeste" }, paymentMethod = "wallet" });
        Assert.AreEqual(HttpStatusCode.OK, checkout.StatusCode);
        Assert.AreEqual(10_000L - 7990, await BalanceAsync(client));

        var statement = await client.GetFromJsonAsync<JsonElement>("/api/wallet/transactions");
        Assert.AreEqual(2, statement.GetArrayLength());

        // 5. The unsigned registration ping is answered so Woovi can save the webhook.
        var ping = Encoding.UTF8.GetBytes("""{"data_criacao":"2026-11-29T12:00:00.000Z","event":"OPENPIX:CHARGE_COMPLETED"}""");
        Assert.AreEqual(HttpStatusCode.OK, (await PostWebhookAsync(webhook, ping, null)).StatusCode);
    }

    [TestMethod]
    public async Task ApiDocs_AreServedOnlyWhenEnabled()
    {
        using var woovi = RSA.Create(2048);
        using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        await using var factory = CreateFactory(connection, woovi.ExportSubjectPublicKeyInfoPem());

        // Off by default outside Development.
        var hidden = factory.CreateClient();
        Assert.AreEqual(HttpStatusCode.NotFound, (await hidden.GetAsync("/api/openapi/v1.json")).StatusCode);
        Assert.AreEqual(HttpStatusCode.NotFound, (await hidden.GetAsync("/api/docs")).StatusCode);

        await using var enabled = factory.WithWebHostBuilder(builder => builder.UseSetting("ApiDocs:Enabled", "true"));
        var client = enabled.CreateClient();

        var document = await client.GetFromJsonAsync<JsonElement>("/api/openapi/v1.json");
        Assert.AreEqual("Auth API", document.GetProperty("info").GetProperty("title").GetString());
        Assert.AreEqual("bearer", document.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer").GetProperty("scheme").GetString());
        var paths = document.GetProperty("paths");
        Assert.IsTrue(paths.TryGetProperty("/api/wallet/deposits", out _));
        Assert.IsTrue(paths.TryGetProperty("/api/market/listings", out _));
        Assert.IsTrue(paths.GetProperty("/api/wallet").GetProperty("get").TryGetProperty("security", out _));
        Assert.IsFalse(paths.GetProperty("/api/payments/woovi/webhook").GetProperty("post").TryGetProperty("security", out _));

        var portal = await client.GetFromJsonAsync<JsonElement>("/api/openapi/services/portal.json");
        Assert.IsTrue(portal.GetProperty("paths").TryGetProperty("/api/platform/{path}", out _));
        Assert.AreEqual(HttpStatusCode.NotFound, (await client.GetAsync("/api/openapi/services/unknown.json")).StatusCode);

        var ui = await client.GetAsync("/api/docs");
        Assert.AreEqual(HttpStatusCode.OK, ui.StatusCode);
        StringAssert.Contains(await ui.Content.ReadAsStringAsync(), "api/openapi/services/portal.json");
    }

    [TestMethod]
    public async Task WithdrawalReview_IsOnlyForAdmins()
    {
        using var woovi = RSA.Create(2048);
        using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        await using var factory = CreateFactory(connection, woovi.ExportSubjectPublicKeyInfoPem());
        var playerId = await SeedAsync(factory, "jogador");
        var adminId = await SeedAsync(factory, "admin", isAdmin: true);

        var player = await Authenticated(factory, playerId).GetAsync("/api/admin/wallet/withdrawals");
        var admin = await Authenticated(factory, adminId).GetAsync("/api/admin/wallet/withdrawals");

        Assert.AreEqual(HttpStatusCode.Forbidden, player.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, admin.StatusCode);
    }

    private static WebApplicationFactory<Program> CreateFactory(SqliteConnection connection, string publicKeyPem) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Platform", "Server=unused");
            builder.UseSetting("Jwt:Issuer", Issuer);
            builder.UseSetting("Jwt:Audience", Audience);
            builder.UseSetting("Jwt:SigningKeyBase64", Convert.ToBase64String(JwtKey));
            builder.UseSetting("Payments:Woovi:AppId", "test-app");
            builder.UseSetting("Payments:Woovi:ExpectedEnvironment", "TESTING");
            builder.UseSetting("Payments:Woovi:WebhookPublicKeyPem", publicKeyPem);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<PlatformDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<PlatformDbContext>>();
                services.AddDbContext<PlatformDbContext>(options => options.UseSqlite(connection));
                services.RemoveAll<IWooviClient>();
                services.AddSingleton<IWooviClient, FakeWooviClient>();
            });
        });

    private static async Task<Guid> SeedAsync(WebApplicationFactory<Program> factory, string name, bool isAdmin = false)
    {
        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        await context.Database.EnsureCreatedAsync();
        if (!await context.Games.AnyAsync())
        {
            context.Games.Add(new Game
            {
                Name = "Circuito Celeste",
                Slug = "circuito-celeste",
                PriceCents = 7990,
                Status = GameStatus.Published,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            });
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"{name}@example.com",
            NormalizedUserName = $"{name}@EXAMPLE.COM".ToUpperInvariant(),
            Email = $"{name}@example.com",
            NormalizedEmail = $"{name}@EXAMPLE.COM".ToUpperInvariant(),
            SecurityStamp = Guid.NewGuid().ToString()
        };
        context.Users.Add(user);
        if (isAdmin)
        {
            var role = new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = "Admin", NormalizedName = "ADMIN" };
            context.Roles.Add(role);
            context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        }

        await context.SaveChangesAsync();
        return user.Id;
    }

    private static HttpClient Authenticated(WebApplicationFactory<Program> factory, Guid userId)
    {
        var token = new JwtSecurityToken(
            Issuer,
            Audience,
            [new Claim(JwtRegisteredClaimNames.Sub, userId.ToString())],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(JwtKey), SecurityAlgorithms.HmacSha256));
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        return client;
    }

    private static async Task<long> BalanceAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/wallet")).GetProperty("balanceCents").GetInt64();

    private static Task<HttpResponseMessage> PostWebhookAsync(HttpClient client, byte[] body, string? signature)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments/woovi/webhook") { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        if (signature is not null)
        {
            request.Headers.Add(WooviWebhookSignatureVerifier.SignatureHeaderName, signature);
        }

        return client.SendAsync(request);
    }

    private static string Sign(RSA key, byte[] body) =>
        Convert.ToBase64String(key.SignData(body, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
}
