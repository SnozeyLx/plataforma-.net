using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Plataforma.Database.Entities;
using Plataforma.Database.Identity;

namespace Plataforma.Database;

/// <summary>
/// Database context for platform accounts and session tokens.
/// </summary>
public sealed class PlatformDbContext(
    DbContextOptions<PlatformDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    /// <summary>
    /// Gets the refresh token records.
    /// </summary>
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    /// <summary>
    /// Gets the games in the platform catalog.
    /// </summary>
    public DbSet<Game> Games => Set<Game>();

    /// <summary>
    /// Gets persistent game ownership records.
    /// </summary>
    public DbSet<GameEntitlement> GameEntitlements => Set<GameEntitlement>();

    /// <summary>
    /// Gets aggregate player progression for each game.
    /// </summary>
    public DbSet<GamePlayerProgress> GamePlayerProgress => Set<GamePlayerProgress>();

    /// <summary>
    /// Gets persistent per-game player wallets.
    /// </summary>
    public DbSet<GameWallet> GameWallets => Set<GameWallet>();

    /// <summary>Gets coin changes already applied from game servers (idempotent settlement).</summary>
    public DbSet<GameWalletDeltaReceipt> GameWalletDeltaReceipts => Set<GameWalletDeltaReceipt>();

    /// <summary>
    /// Gets the recorded game sessions.
    /// </summary>
    public DbSet<GameSession> GameSessions => Set<GameSession>();

    /// <summary>
    /// Gets the achievement definitions for games.
    /// </summary>
    public DbSet<GameAchievement> GameAchievements => Set<GameAchievement>();

    /// <summary>
    /// Gets player progress and unlocks for game achievements.
    /// </summary>
    public DbSet<UserAchievementProgress> UserAchievementProgress => Set<UserAchievementProgress>();

    /// <summary>
    /// Gets pending friend requests and accepted friendships.
    /// </summary>
    public DbSet<FriendConnection> FriendConnections => Set<FriendConnection>();

    /// <summary>
    /// Gets one-way account blocks.
    /// </summary>
    public DbSet<UserBlock> UserBlocks => Set<UserBlock>();

    /// <summary>
    /// Gets direct messages exchanged by confirmed friends.
    /// </summary>
    public DbSet<FriendMessage> FriendMessages => Set<FriendMessage>();

    /// <summary>
    /// Gets producer studios registered on the platform.
    /// </summary>
    public DbSet<Studio> Studios => Set<Studio>();

    /// <summary>
    /// Gets players following producer studios.
    /// </summary>
    public DbSet<StudioFollower> StudioFollowers => Set<StudioFollower>();

    /// <summary>
    /// Gets games saved on players' wishlists.
    /// </summary>
    public DbSet<WishlistItem> WishlistItems => Set<WishlistItem>();

    /// <summary>
    /// Gets player reviews (recommendations) of owned games.
    /// </summary>
    public DbSet<GameReview> GameReviews => Set<GameReview>();

    /// <summary>
    /// Gets players' helpful / not helpful / funny reactions to reviews.
    /// </summary>
    public DbSet<GameReviewVote> GameReviewVotes => Set<GameReviewVote>();

    /// <summary>
    /// Gets public comments on game store pages.
    /// </summary>
    public DbSet<GameComment> GameComments => Set<GameComment>();

    /// <summary>
    /// Gets the players allowed to manage each studio's games.
    /// </summary>
    public DbSet<StudioMember> StudioMembers => Set<StudioMember>();

    /// <summary>
    /// Gets the audit trail of game price and promotion changes.
    /// </summary>
    public DbSet<GamePriceChange> GamePriceChanges => Set<GamePriceChange>();

    /// <summary>
    /// Gets platform-wide milestone achievement definitions.
    /// </summary>
    public DbSet<PlatformAchievement> PlatformAchievements => Set<PlatformAchievement>();

    /// <summary>
    /// Gets player progress and unlocks for platform-wide achievements.
    /// </summary>
    public DbSet<UserPlatformAchievement> UserPlatformAchievements => Set<UserPlatformAchievement>();

    /// <summary>
    /// Gets persisted user notifications.
    /// </summary>
    public DbSet<UserNotification> UserNotifications => Set<UserNotification>();

    /// <summary>Gets the player wallets (balances).</summary>
    public DbSet<Wallet> Wallets => Set<Wallet>();

    /// <summary>Gets the wallet statement lines.</summary>
    public DbSet<WalletTransaction> WalletTransactions => Set<WalletTransaction>();

    /// <summary>Gets the Pix top-ups.</summary>
    public DbSet<WalletDeposit> WalletDeposits => Set<WalletDeposit>();

    /// <summary>Gets the withdrawals to Pix keys.</summary>
    public DbSet<WalletWithdrawal> WalletWithdrawals => Set<WalletWithdrawal>();

    /// <summary>Gets the processed payment provider webhooks.</summary>
    public DbSet<PaymentWebhookEvent> PaymentWebhookEvents => Set<PaymentWebhookEvent>();

    /// <summary>Gets the item catalog.</summary>
    public DbSet<GameItem> GameItems => Set<GameItem>();

    /// <summary>Gets the item reference value history.</summary>
    public DbSet<GameItemPriceHistory> GameItemPriceHistory => Set<GameItemPriceHistory>();

    /// <summary>Gets the item copies owned by players.</summary>
    public DbSet<UserInventoryItem> UserInventoryItems => Set<UserInventoryItem>();

    /// <summary>Gets the player-to-player market listings.</summary>
    public DbSet<MarketListing> MarketListings => Set<MarketListing>();

    /// <summary>Gets the players' stays at chip tables.</summary>
    public DbSet<ChipTableSession> ChipTableSessions => Set<ChipTableSession>();

    /// <summary>Gets the settled chip table hands (idempotency).</summary>
    public DbSet<ChipHandSettlement> ChipHandSettlements => Set<ChipHandSettlement>();

    /// <summary>Gets authenticator codes already accepted (single-use second factor).</summary>
    public DbSet<UserAuthenticatorCodeUse> UserAuthenticatorCodeUses => Set<UserAuthenticatorCodeUse>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>()
            .HasIndex(user => user.NormalizedEmail)
            .IsUnique();

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(user => user.PlayerName)
                .HasMaxLength(24);
            entity.Property(user => user.NormalizedPlayerName)
                .HasMaxLength(24);
            entity.Property(user => user.ProfileIconId)
                .HasDefaultValue(1);
            entity.Property(user => user.Bio)
                .HasMaxLength(280);
            entity.Property(user => user.BannerThemeId)
                .HasDefaultValue(1);
            entity.Property(user => user.PlatformLevel)
                .HasDefaultValue(1);
            entity.Property(user => user.ProfileVisibility)
                .HasConversion<string>()
                .HasMaxLength(16)
                .HasDefaultValue(ProfileVisibilityScope.Public)
                .IsRequired();
            entity.Property(user => user.LibraryVisibility)
                .HasConversion<string>()
                .HasMaxLength(16)
                .HasDefaultValue(ProfileVisibilityScope.FriendsOnly)
                .IsRequired();
            entity.Property(user => user.InventoryVisibility)
                .HasConversion<string>()
                .HasMaxLength(16)
                .HasDefaultValue(ProfileVisibilityScope.FriendsOnly)
                .IsRequired();
            entity.Property(user => user.FriendRequestPolicy)
                .HasConversion<string>()
                .HasMaxLength(16)
                .HasDefaultValue(FriendRequestPolicy.Everyone)
                .IsRequired();
            entity.Property(user => user.PreferredLanguage)
                .HasMaxLength(16)
                .HasDefaultValue("pt-BR")
                .IsRequired();
            entity.HasIndex(user => user.NormalizedPlayerName)
                .IsUnique();
        });

        builder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(token => token.Id);
            entity.Property(token => token.TokenHash)
                .HasMaxLength(64)
                .IsRequired();
            entity.HasIndex(token => token.TokenHash)
                .IsUnique();
            entity.Property(token => token.ReplacedByTokenHash)
                .HasMaxLength(64);
            entity.Property(token => token.ConcurrencyStamp)
                .HasMaxLength(32)
                .IsConcurrencyToken();
            entity.Property(token => token.DeviceName)
                .HasMaxLength(120);
            entity.Property(token => token.ClientPlatform)
                .HasMaxLength(24)
                .HasDefaultValue("Web")
                .IsRequired();
            entity.HasIndex(token => new { token.FamilyId, token.RevokedAtUtc });
            entity.HasIndex(token => new { token.UserId, token.RevokedAtUtc, token.ExpiresAtUtc });
            entity.HasOne(token => token.User)
                .WithMany()
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Studio>(entity =>
        {
            entity.HasKey(studio => studio.Id);
            entity.Property(studio => studio.Name)
                .HasMaxLength(120)
                .IsRequired();
            entity.Property(studio => studio.Slug)
                .HasMaxLength(80)
                .IsRequired();
            entity.HasIndex(studio => studio.Slug)
                .IsUnique();
            entity.Property(studio => studio.Description)
                .HasMaxLength(2000);
            entity.Property(studio => studio.LogoUrl)
                .HasMaxLength(2048);
            entity.Property(studio => studio.BannerUrl)
                .HasMaxLength(2048);
            entity.Property(studio => studio.WebsiteUrl)
                .HasMaxLength(2048);
        });

        builder.Entity<StudioFollower>(entity =>
        {
            entity.HasKey(follower => new { follower.UserId, follower.StudioId });
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(follower => follower.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Studio>()
                .WithMany()
                .HasForeignKey(follower => follower.StudioId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(follower => follower.StudioId);
        });

        builder.Entity<Game>(entity =>
        {
            entity.HasKey(game => game.Id);
            entity.Property(game => game.Name)
                .HasMaxLength(120)
                .IsRequired();
            entity.Property(game => game.Slug)
                .HasMaxLength(80)
                .IsRequired();
            entity.HasIndex(game => game.Slug)
                .IsUnique();
            entity.Property(game => game.Description)
                .HasMaxLength(2000);
            entity.Property(game => game.IconUrl)
                .HasMaxLength(2048);
            entity.Property(game => game.Tagline)
                .HasMaxLength(200);
            entity.Property(game => game.Category)
                .HasMaxLength(60)
                .HasDefaultValue("Ação")
                .IsRequired();
            entity.Property(game => game.BannerUrl)
                .HasMaxLength(2048);
            entity.Property(game => game.TrailerUrl)
                .HasMaxLength(2048);
            entity.Property(game => game.ScreenshotsJson)
                .HasColumnType("json");
            entity.Property(game => game.MinRequirementsJson)
                .HasColumnType("json");
            entity.Property(game => game.RecRequirementsJson)
                .HasColumnType("json");
            entity.Property(game => game.LatestVersion)
                .HasMaxLength(32);
            entity.Property(game => game.ChangelogJson)
                .HasColumnType("json");
            entity.Property(game => game.StorePageJson)
                .HasColumnType("json");
            entity.Property(game => game.Status)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.HasOne<Studio>()
                .WithMany()
                .HasForeignKey(game => game.StudioId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(game => new { game.Status, game.Name });
            entity.HasIndex(game => new { game.StudioId, game.Status });
            entity.HasIndex(game => new { game.Status, game.IsFeatured });
        });

        builder.Entity<GameEntitlement>(entity =>
        {
            entity.HasKey(entitlement => new { entitlement.UserId, entitlement.GameId });
            entity.Property(entitlement => entitlement.GrantType)
                .HasMaxLength(24)
                .IsRequired();
            entity.Property(entitlement => entitlement.LastLaunchedPlatform)
                .HasMaxLength(24);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(entitlement => entitlement.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Game>()
                .WithMany()
                .HasForeignKey(entitlement => entitlement.GameId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(entitlement => new { entitlement.GameId, entitlement.GrantedAtUtc });
        });

        builder.Entity<WishlistItem>(entity =>
        {
            entity.HasKey(item => new { item.UserId, item.GameId });
            entity.Property(item => item.NotifyOnDiscount)
                .HasDefaultValue(true);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Game>()
                .WithMany()
                .HasForeignKey(item => item.GameId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.GameId, item.AddedAtUtc });
        });

        builder.Entity<StudioMember>(entity =>
        {
            entity.HasKey(member => new { member.StudioId, member.UserId });
            entity.Property(member => member.Role)
                .HasMaxLength(16)
                .IsRequired();
            entity.HasOne<Studio>()
                .WithMany()
                .HasForeignKey(member => member.StudioId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(member => member.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(member => member.UserId);
        });

        builder.Entity<GamePriceChange>(entity =>
        {
            entity.HasKey(change => change.Id);
            entity.HasOne<Game>()
                .WithMany()
                .HasForeignKey(change => change.GameId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(change => change.ChangedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(change => new { change.GameId, change.ChangedAtUtc });
        });

        builder.Entity<GameReviewVote>(entity =>
        {
            entity.HasKey(vote => new { vote.ReviewId, vote.UserId });
            entity.HasOne<GameReview>()
                .WithMany()
                .HasForeignKey(vote => vote.ReviewId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(vote => vote.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<GameReview>(entity =>
        {
            entity.HasKey(review => review.Id);
            entity.Property(review => review.Body)
                .HasMaxLength(4000)
                .IsRequired();
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(review => review.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Game>()
                .WithMany()
                .HasForeignKey(review => review.GameId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(review => new { review.GameId, review.UserId }).IsUnique();
            entity.HasIndex(review => new { review.GameId, review.UpdatedAtUtc });
        });

        builder.Entity<GameComment>(entity =>
        {
            entity.HasKey(comment => comment.Id);
            entity.Property(comment => comment.Body)
                .HasMaxLength(1000)
                .IsRequired();
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(comment => comment.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Game>()
                .WithMany()
                .HasForeignKey(comment => comment.GameId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(comment => new { comment.GameId, comment.CreatedAtUtc });
            entity.HasIndex(comment => new { comment.UserId, comment.CreatedAtUtc });
        });

        builder.Entity<GamePlayerProgress>(entity =>
        {
            entity.HasKey(progress => new { progress.UserId, progress.GameId });
            entity.Property(progress => progress.Level)
                .HasDefaultValue(1);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(progress => progress.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Game>()
                .WithMany()
                .HasForeignKey(progress => progress.GameId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(progress => new { progress.GameId, progress.Experience });
        });

        builder.Entity<GameWallet>(entity =>
        {
            entity.HasKey(wallet => new { wallet.UserId, wallet.GameId });
            entity.Property(wallet => wallet.Coins)
                .HasDefaultValue(1200L);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(wallet => wallet.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Game>()
                .WithMany()
                .HasForeignKey(wallet => wallet.GameId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(wallet => new { wallet.GameId, wallet.Coins });
        });

        builder.Entity<GameWalletDeltaReceipt>(entity =>
        {
            entity.HasKey(receipt => receipt.Id);
            entity.Property(receipt => receipt.Id).ValueGeneratedNever();
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(receipt => receipt.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(receipt => new { receipt.UserId, receipt.AppliedAtUtc });
        });

        builder.Entity<GameSession>(entity =>
        {
            entity.HasKey(session => session.Id);
            entity.Property(session => session.Outcome)
                .HasConversion<string>()
                .HasMaxLength(16);
            entity.HasOne<GamePlayerProgress>()
                .WithMany()
                .HasForeignKey(session => new { session.UserId, session.GameId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(session => new { session.UserId, session.GameId, session.StartedAtUtc });
            entity.HasIndex(session => new { session.GameId, session.StartedAtUtc });
        });

        builder.Entity<GameAchievement>(entity =>
        {
            entity.HasKey(achievement => achievement.Id);
            entity.Property(achievement => achievement.Code)
                .HasMaxLength(64)
                .IsRequired();
            entity.HasIndex(achievement => new { achievement.GameId, achievement.Code })
                .IsUnique();
            entity.Property(achievement => achievement.Name)
                .HasMaxLength(120)
                .IsRequired();
            entity.Property(achievement => achievement.Description)
                .HasMaxLength(2000);
            entity.Property(achievement => achievement.CriteriaJson)
                .HasColumnType("json");
            entity.Property(achievement => achievement.Status)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.HasOne<Game>()
                .WithMany()
                .HasForeignKey(achievement => achievement.GameId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(achievement => new { achievement.GameId, achievement.Status });
        });

        builder.Entity<UserAchievementProgress>(entity =>
        {
            entity.HasKey(progress => new { progress.UserId, progress.AchievementId });
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(progress => progress.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<GameAchievement>()
                .WithMany()
                .HasForeignKey(progress => progress.AchievementId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(progress => new { progress.AchievementId, progress.CompletedAtUtc });
        });

        builder.Entity<FriendConnection>(entity =>
        {
            entity.HasKey(connection => connection.Id);
            entity.Property(connection => connection.Status)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.HasIndex(connection => new { connection.LowerUserId, connection.UpperUserId })
                .IsUnique();
            entity.HasIndex(connection => new
            {
                connection.RecipientUserId,
                connection.Status,
                connection.CreatedAtUtc
            });
            entity.HasIndex(connection => new
            {
                connection.RequesterUserId,
                connection.Status,
                connection.CreatedAtUtc
            });
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(connection => connection.RequesterUserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(connection => connection.RecipientUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UserBlock>(entity =>
        {
            entity.HasKey(block => new { block.BlockerUserId, block.BlockedUserId });
            entity.HasIndex(block => block.BlockedUserId);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(block => block.BlockerUserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(block => block.BlockedUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<FriendMessage>(entity =>
        {
            entity.HasKey(message => message.Id);
            entity.Property(message => message.Content)
                .HasMaxLength(2000)
                .IsRequired();
            entity.HasIndex(message => new
            {
                message.SenderUserId,
                message.RecipientUserId,
                message.CreatedAtUtc
            });
            entity.HasIndex(message => new
            {
                message.RecipientUserId,
                message.SenderUserId,
                message.CreatedAtUtc
            });
            entity.HasIndex(message => new
            {
                message.RecipientUserId,
                message.ReadAtUtc
            });
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(message => message.SenderUserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(message => message.RecipientUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PlatformAchievement>(entity =>
        {
            entity.HasKey(achievement => achievement.Id);
            entity.Property(achievement => achievement.Code)
                .HasMaxLength(64)
                .IsRequired();
            entity.HasIndex(achievement => achievement.Code)
                .IsUnique();
            entity.Property(achievement => achievement.Name)
                .HasMaxLength(120)
                .IsRequired();
            entity.Property(achievement => achievement.Description)
                .HasMaxLength(500);
            entity.Property(achievement => achievement.BadgeIconKey)
                .HasMaxLength(64)
                .HasDefaultValue("ember")
                .IsRequired();
            entity.Property(achievement => achievement.Status)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
        });

        builder.Entity<UserPlatformAchievement>(entity =>
        {
            entity.HasKey(progress => new { progress.UserId, progress.PlatformAchievementId });
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(progress => progress.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<PlatformAchievement>()
                .WithMany()
                .HasForeignKey(progress => progress.PlatformAchievementId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(progress => new { progress.PlatformAchievementId, progress.CompletedAtUtc });
        });

        builder.Entity<UserNotification>(entity =>
        {
            entity.HasKey(notification => notification.Id);
            entity.Property(notification => notification.Type)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            entity.Property(notification => notification.Title)
                .HasMaxLength(160)
                .IsRequired();
            entity.Property(notification => notification.Body)
                .HasMaxLength(500)
                .IsRequired();
            entity.Property(notification => notification.ActionPath)
                .HasMaxLength(512);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(notification => notification.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(notification => new { notification.UserId, notification.ReadAtUtc, notification.CreatedAtUtc });
        });

        ConfigureWalletAndMarket(builder);
    }

    /// <summary>
    /// Wallet, payments and item market. Financial rows use <see cref="DeleteBehavior.Restrict"/> so they are
    /// never deleted together with an account.
    /// </summary>
    private static void ConfigureWalletAndMarket(ModelBuilder builder)
    {
        builder.Entity<Wallet>(entity =>
        {
            entity.HasKey(wallet => wallet.UserId);
            entity.HasOne<ApplicationUser>()
                .WithOne()
                .HasForeignKey<Wallet>(wallet => wallet.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.ToTable(table => table.HasCheckConstraint("CK_Wallets_BalanceNotNegative", "BalanceCents >= 0"));
        });

        builder.Entity<WalletTransaction>(entity =>
        {
            entity.HasKey(transaction => transaction.Id);
            entity.Property(transaction => transaction.Type)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            entity.Property(transaction => transaction.Description)
                .HasMaxLength(200)
                .IsRequired();
            entity.Property(transaction => transaction.ReferenceType)
                .HasMaxLength(32);
            entity.Property(transaction => transaction.IdempotencyKey)
                .HasMaxLength(191)
                .IsRequired();
            entity.HasIndex(transaction => transaction.IdempotencyKey)
                .IsUnique();
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(transaction => transaction.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(transaction => new { transaction.UserId, transaction.CreatedAtUtc });
            entity.HasIndex(transaction => new { transaction.ReferenceType, transaction.ReferenceId });
        });

        builder.Entity<WalletDeposit>(entity =>
        {
            entity.HasKey(deposit => deposit.Id);
            entity.Property(deposit => deposit.Status)
                .HasConversion<string>()
                .HasMaxLength(24)
                .IsRequired();
            entity.Property(deposit => deposit.Provider).HasMaxLength(16).IsRequired();
            entity.Property(deposit => deposit.ProviderCorrelationId).HasMaxLength(64).IsRequired();
            entity.HasIndex(deposit => deposit.ProviderCorrelationId).IsUnique();
            entity.Property(deposit => deposit.ProviderChargeId).HasMaxLength(128);
            entity.Property(deposit => deposit.PixBrCode).HasMaxLength(2048);
            entity.Property(deposit => deposit.PixQrCodeImageUrl).HasMaxLength(1024);
            entity.Property(deposit => deposit.PaymentLinkUrl).HasMaxLength(1024);
            entity.Property(deposit => deposit.ProviderTransactionId).HasMaxLength(128);
            entity.Property(deposit => deposit.ReviewReason).HasMaxLength(500);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(deposit => deposit.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(deposit => new { deposit.UserId, deposit.CreatedAtUtc });
        });

        builder.Entity<WalletWithdrawal>(entity =>
        {
            entity.HasKey(withdrawal => withdrawal.Id);
            entity.Property(withdrawal => withdrawal.Status)
                .HasConversion<string>()
                .HasMaxLength(24)
                .IsRequired();
            entity.Property(withdrawal => withdrawal.PixKey).HasMaxLength(77).IsRequired();
            entity.Property(withdrawal => withdrawal.PixKeyType).HasMaxLength(8).IsRequired();
            entity.Property(withdrawal => withdrawal.Provider).HasMaxLength(16).IsRequired();
            entity.Property(withdrawal => withdrawal.ProviderCorrelationId).HasMaxLength(64).IsRequired();
            entity.HasIndex(withdrawal => withdrawal.ProviderCorrelationId).IsUnique();
            entity.Property(withdrawal => withdrawal.ProviderEndToEndId).HasMaxLength(64);
            entity.Property(withdrawal => withdrawal.FailureReason).HasMaxLength(500);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(withdrawal => withdrawal.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(withdrawal => new { withdrawal.UserId, withdrawal.CreatedAtUtc });
            entity.HasIndex(withdrawal => new { withdrawal.Status, withdrawal.CreatedAtUtc });
        });

        builder.Entity<PaymentWebhookEvent>(entity =>
        {
            entity.HasKey(webhookEvent => webhookEvent.Id);
            entity.Property(webhookEvent => webhookEvent.Provider).HasMaxLength(16).IsRequired();
            entity.Property(webhookEvent => webhookEvent.EventType).HasMaxLength(64).IsRequired();
            entity.Property(webhookEvent => webhookEvent.DeduplicationKey).HasMaxLength(191).IsRequired();
            entity.HasIndex(webhookEvent => webhookEvent.DeduplicationKey).IsUnique();
            entity.Property(webhookEvent => webhookEvent.Environment).HasMaxLength(16);
            entity.Property(webhookEvent => webhookEvent.Outcome).HasMaxLength(64).IsRequired();
            entity.HasIndex(webhookEvent => new { webhookEvent.ReferenceId, webhookEvent.ProcessedAtUtc });
        });

        builder.Entity<GameItem>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Slug).HasMaxLength(80).IsRequired();
            entity.HasIndex(item => item.Slug).IsUnique();
            entity.Property(item => item.Name).HasMaxLength(120).IsRequired();
            entity.Property(item => item.Description).HasMaxLength(500);
            entity.Property(item => item.Rarity).HasMaxLength(24).IsRequired();
            entity.Property(item => item.ImageUrl).HasMaxLength(2048);
            entity.Property(item => item.Status)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.Property(item => item.Kind)
                .HasConversion<string>()
                .HasMaxLength(16)
                .HasDefaultValue(GameItemKind.Cosmetic)
                .IsRequired();
            entity.HasOne<Game>()
                .WithMany()
                .HasForeignKey(item => item.GameId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.GameId, item.Status });
            entity.Ignore(item => item.CurrentPriceCents);
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_GameItems_ReferencePricePositive", "ReferencePriceCents > 0");
                // The store can never sell more copies than the edition size.
                table.HasCheckConstraint("CK_GameItems_StoreSoldWithinSupply", "MaxSupply IS NULL OR StoreSoldCount <= MaxSupply");
                table.HasCheckConstraint("CK_GameItems_ChipFaceValue", "FaceValue IS NULL OR FaceValue > 0");
            });
        });

        builder.Entity<GameItemPriceHistory>(entity =>
        {
            entity.HasKey(history => history.Id);
            entity.Property(history => history.Reason).HasMaxLength(64).IsRequired();
            entity.HasOne<GameItem>()
                .WithMany()
                .HasForeignKey(history => history.ItemId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(history => new { history.ItemId, history.RecordedAtUtc });
        });

        builder.Entity<UserInventoryItem>(entity =>
        {
            entity.HasKey(copy => copy.Id);
            entity.Property(copy => copy.Status)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.Property(copy => copy.AcquisitionType).HasMaxLength(24).IsRequired();
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(copy => copy.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<GameItem>()
                .WithMany()
                .HasForeignKey(copy => copy.ItemId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(copy => new { copy.UserId, copy.ItemId });
            entity.HasIndex(copy => copy.ChipSessionId);
        });

        builder.Entity<MarketListing>(entity =>
        {
            entity.HasKey(listing => listing.Id);
            entity.Property(listing => listing.Status)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.HasOne<UserInventoryItem>()
                .WithMany()
                .HasForeignKey(listing => listing.InventoryItemId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<GameItem>()
                .WithMany()
                .HasForeignKey(listing => listing.ItemId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(listing => listing.SellerUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(listing => new { listing.ItemId, listing.Status, listing.PriceCents });
            entity.HasIndex(listing => new { listing.SellerUserId, listing.Status });
            entity.HasIndex(listing => new { listing.InventoryItemId, listing.Status });
            entity.ToTable(table => table.HasCheckConstraint("CK_MarketListings_PricePositive", "PriceCents > 0"));
        });

        builder.Entity<ChipTableSession>(entity =>
        {
            entity.HasKey(session => session.Id);
            entity.Property(session => session.TableKey).HasMaxLength(64).IsRequired();
            entity.Property(session => session.CloseReason).HasMaxLength(32);
            entity.Property(session => session.Status)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(session => session.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Game>()
                .WithMany()
                .HasForeignKey(session => session.GameId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(session => new { session.UserId, session.Status });
            entity.HasIndex(session => new { session.TableKey, session.Status });
            entity.HasIndex(session => new { session.Status, session.LastSeenAtUtc });
            entity.HasIndex(session => session.OpenUserId).IsUnique();
            entity.HasIndex(session => session.RequestId).IsUnique();
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_ChipTableSessions_BuyInPositive", "BuyInUnits > 0");
                table.HasCheckConstraint("CK_ChipTableSessions_StackNotNegative", "StackUnits >= 0");
            });
        });

        builder.Entity<UserAuthenticatorCodeUse>(entity =>
        {
            entity.HasKey(use => new { use.UserId, use.CodeHash });
            entity.Property(use => use.CodeHash).HasMaxLength(64).IsRequired();
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(use => use.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ChipHandSettlement>(entity =>
        {
            entity.HasKey(settlement => settlement.Id);
            entity.Property(settlement => settlement.TableKey).HasMaxLength(64).IsRequired();
            entity.Property(settlement => settlement.HandKey).HasMaxLength(64).IsRequired();
            entity.HasIndex(settlement => new { settlement.TableKey, settlement.HandKey }).IsUnique();
        });
    }
}
