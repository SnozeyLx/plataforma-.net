using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Services.Payments;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database;
using Plataforma.Database.Entities;
using Plataforma.Database.Identity;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace Plataforma.AuthApi.Tests;

/// <summary>
/// A relational in-memory database (SQLite): CHECK constraints, unique keys and transactions behave like MySQL.
/// </summary>
/// <remarks>
/// Set <c>PLATFORM_TEST_MYSQL</c> to a MySQL connection string without database (e.g.
/// <c>Server=127.0.0.1;Port=3306;User ID=root;Password=...</c>) to run the same tests against real MySQL:
/// each test creates and drops its own temporary database.
/// </remarks>
internal sealed class TestDatabase : IDisposable
{
    private static readonly string? MySqlServer = Environment.GetEnvironmentVariable("PLATFORM_TEST_MYSQL");
    private readonly SqliteConnection? connection;
    private readonly string? mySqlConnectionString;

    /// <summary>Whether tests run on real MySQL (needed for truly parallel transactions and row locks).</summary>
    public static bool IsMySql => !string.IsNullOrWhiteSpace(MySqlServer);

    /// <summary>Skips a concurrency test on SQLite, whose single in-memory connection cannot run transactions in parallel.</summary>
    public static void RequireMySqlForConcurrency()
    {
        if (!IsMySql)
        {
            Assert.Inconclusive("Teste de concorrência: rode com PLATFORM_TEST_MYSQL para usar MySQL real.");
        }
    }

    public TestDatabase()
    {
        if (string.IsNullOrWhiteSpace(MySqlServer))
        {
            connection = new SqliteConnection("DataSource=:memory:");
            connection.Open();
        }
        else
        {
            mySqlConnectionString = $"{MySqlServer.TrimEnd(';')};Database=ptest_{Guid.NewGuid():N}";
        }

        using var context = CreateContext();
        context.Database.EnsureCreated();
    }

    public PlatformDbContext CreateContext() =>
        new(connection is not null
            ? new DbContextOptionsBuilder<PlatformDbContext>().UseSqlite(connection).Options
            : new DbContextOptionsBuilder<PlatformDbContext>().UseMySQL(mySqlConnectionString!).Options);

    public void Dispose()
    {
        if (connection is not null)
        {
            connection.Dispose();
            return;
        }

        using var context = CreateContext();
        context.Database.EnsureDeleted();
    }

    public async Task<Guid> AddUserAsync(string name)
    {
        await using var context = CreateContext();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"{name}@example.com",
            NormalizedUserName = $"{name}@EXAMPLE.COM".ToUpperInvariant(),
            Email = $"{name}@example.com",
            NormalizedEmail = $"{name}@EXAMPLE.COM".ToUpperInvariant(),
            PlayerName = name,
            NormalizedPlayerName = name.ToUpperInvariant(),
            SecurityStamp = Guid.NewGuid().ToString()
        };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user.Id;
    }

    public async Task<Guid> AddGameAsync(string slug, int priceCents, int discountPercent = 0)
    {
        await using var context = CreateContext();
        var game = new Game
        {
            Name = slug,
            Slug = slug,
            PriceCents = priceCents,
            DiscountPercent = discountPercent,
            Status = GameStatus.Published,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };
        context.Games.Add(game);
        await context.SaveChangesAsync();
        return game.Id;
    }

    public async Task<Guid> AddItemAsync(Guid gameId, string slug, int referencePriceCents, DateTime createdAtUtc, int? maxSupply = null)
    {
        await using var context = CreateContext();
        var item = new GameItem
        {
            GameId = gameId,
            Slug = slug,
            Name = slug,
            Rarity = "Raro",
            ReferencePriceCents = referencePriceCents,
            MaxSupply = maxSupply,
            CreatedAtUtc = createdAtUtc,
            UpdatedAtUtc = createdAtUtc
        };
        context.GameItems.Add(item);
        context.GameItemPriceHistory.Add(new GameItemPriceHistory
        {
            ItemId = item.Id,
            PriceCents = referencePriceCents,
            Reason = "Initial",
            RecordedAtUtc = createdAtUtc
        });
        await context.SaveChangesAsync();
        return item.Id;
    }

    /// <summary>
    /// Credits a wallet through the ledger, exactly like a confirmed deposit would.
    /// </summary>
    public async Task FundAsync(Guid userId, long cents, DateTime nowUtc)
    {
        await using var context = CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        await new WalletLedger(context, new ManualTimeProvider(new DateTimeOffset(nowUtc, TimeSpan.Zero)))
            .PostAsync(new LedgerEntry(userId, WalletTransactionType.Adjustment, cents, "Saldo de teste", $"test-fund:{Guid.NewGuid()}"), default);
        await transaction.CommitAsync();
    }

    public async Task<long> BalanceAsync(Guid userId)
    {
        await using var context = CreateContext();
        return await context.Wallets.Where(wallet => wallet.UserId == userId).Select(wallet => wallet.BalanceCents).SingleOrDefaultAsync();
    }
}

/// <summary>A clock the test moves by hand.</summary>
internal sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan by) => Now += by;
}

/// <summary>How the fake Woovi answers payout requests.</summary>
internal enum FakePayoutMode
{
    Accept,
    Reject,
    Timeout
}

/// <summary>Records requests and answers like Woovi would, or fails on demand.</summary>
internal sealed class FakeWooviClient : IWooviClient
{
    public List<WooviCreateChargeRequest> Charges { get; } = [];

    public List<WooviCreatePaymentRequest> Payments { get; } = [];

    public bool FailCharges { get; set; }

    public FakePayoutMode PayoutMode { get; set; } = FakePayoutMode.Accept;

    public Task<WooviCharge> CreateChargeAsync(WooviCreateChargeRequest request, CancellationToken cancellationToken)
    {
        Charges.Add(request);
        if (FailCharges)
        {
            throw new WooviApiException("simulated", 500);
        }

        return Task.FromResult(new WooviCharge(
            request.CorrelationId,
            $"global-{request.CorrelationId}",
            "ACTIVE",
            request.ValueCents,
            $"000201-pix-{request.CorrelationId}",
            $"https://api.woovi-sandbox.com/qr/{request.CorrelationId}.png",
            null,
            null));
    }

    /// <summary>State Woovi reports for a charge, by correlation ID. Created charges without an entry are ACTIVE.</summary>
    public Dictionary<string, string> ChargeStatuses { get; } = [];

    public List<string> ChargeLookups { get; } = [];

    public bool FailChargeLookups { get; set; }

    public Task<WooviChargeState?> GetChargeAsync(string correlationId, CancellationToken cancellationToken)
    {
        ChargeLookups.Add(correlationId);
        if (FailChargeLookups)
        {
            throw new WooviApiException("timeout");
        }

        var created = Charges.LastOrDefault(charge => charge.CorrelationId == correlationId);
        return Task.FromResult(created is null
            ? null
            : new WooviChargeState(correlationId, ChargeStatuses.GetValueOrDefault(correlationId, "ACTIVE"), created.ValueCents, "tx-reconciled"));
    }

    public Task<WooviPayment> CreatePaymentAsync(WooviCreatePaymentRequest request, CancellationToken cancellationToken)
    {
        Payments.Add(request);
        return PayoutMode switch
        {
            FakePayoutMode.Reject => throw new WooviApiException("saldo insuficiente na conta", 400),
            FakePayoutMode.Timeout => throw new WooviApiException("timeout"),
            _ => Task.FromResult(new WooviPayment(request.CorrelationId, "APPROVED", request.ValueCents))
        };
    }
}

/// <summary>
/// Builds wallet and market services over a fresh test database.
/// </summary>
internal sealed class WalletFixture : IDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    public TestDatabase Database { get; } = new();

    public FakeWooviClient Woovi { get; } = new();

    public ManualTimeProvider Clock { get; } = new(Start);

    public WooviOptions WooviOptions { get; } = new() { AppId = "test-app", ExpectedEnvironment = WooviOptions.TestingEnvironment };

    public WalletOptions Rules { get; } = new();

    public DateTime NowUtc => Clock.Now.UtcDateTime;

    /// <summary>A wallet service with its own context, like a new HTTP request.</summary>
    public (WalletService Service, PlatformDbContext Context) Wallet()
    {
        var context = Database.CreateContext();
        return (new WalletService(
            context,
            new WalletLedger(context, Clock),
            Woovi,
            OptionsFactory.Create(WooviOptions),
            OptionsFactory.Create(Rules),
            Clock,
            NullLogger<WalletService>.Instance), context);
    }

    /// <summary>A market service with its own context, like a new HTTP request.</summary>
    public (ItemMarketService Service, PlatformDbContext Context) Market()
    {
        var context = Database.CreateContext();
        return (new ItemMarketService(
            context,
            new WalletLedger(context, Clock),
            OptionsFactory.Create(Rules),
            Clock,
            NullLogger<ItemMarketService>.Instance), context);
    }

    public async Task<T> WithWalletAsync<T>(Func<WalletService, Task<T>> action)
    {
        var (service, context) = Wallet();
        await using (context)
        {
            return await action(service);
        }
    }

    public async Task<T> WithMarketAsync<T>(Func<ItemMarketService, Task<T>> action)
    {
        var (service, context) = Market();
        await using (context)
        {
            return await action(service);
        }
    }

    public void Dispose() => Database.Dispose();
}
