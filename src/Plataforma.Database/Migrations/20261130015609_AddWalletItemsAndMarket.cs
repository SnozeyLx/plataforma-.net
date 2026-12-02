using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddWalletItemsAndMarket : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GameItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    GameId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Slug = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: false),
                    Name = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    Rarity = table.Column<string>(type: "varchar(24)", maxLength: 24, nullable: false),
                    ImageUrl = table.Column<string>(type: "varchar(2048)", maxLength: 2048, nullable: true),
                    ReferencePriceCents = table.Column<int>(type: "int", nullable: false),
                    IsSoldInStore = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    IsTradable = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Status = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameItems", x => x.Id);
                    table.CheckConstraint("CK_GameItems_ReferencePricePositive", "ReferencePriceCents > 0");
                    table.ForeignKey(
                        name: "FK_GameItems_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PaymentWebhookEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Provider = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    EventType = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    DeduplicationKey = table.Column<string>(type: "varchar(191)", maxLength: 191, nullable: false),
                    ReferenceId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Environment = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: true),
                    Outcome = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ProcessedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentWebhookEvents", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "WalletDeposits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    AmountCents = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "varchar(24)", maxLength: 24, nullable: false),
                    Provider = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    ProviderCorrelationId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ProviderChargeId = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true),
                    PixBrCode = table.Column<string>(type: "varchar(2048)", maxLength: 2048, nullable: true),
                    PixQrCodeImageUrl = table.Column<string>(type: "varchar(1024)", maxLength: 1024, nullable: true),
                    PaymentLinkUrl = table.Column<string>(type: "varchar(1024)", maxLength: 1024, nullable: true),
                    ProviderTransactionId = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true),
                    ReviewReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WalletDeposits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WalletDeposits_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Wallets",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    BalanceCents = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Wallets", x => x.UserId);
                    table.CheckConstraint("CK_Wallets_BalanceNotNegative", "BalanceCents >= 0");
                    table.ForeignKey(
                        name: "FK_Wallets_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "WalletTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Type = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    AmountCents = table.Column<long>(type: "bigint", nullable: false),
                    BalanceAfterCents = table.Column<long>(type: "bigint", nullable: false),
                    FeeCents = table.Column<long>(type: "bigint", nullable: false),
                    Description = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    ReferenceType = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: true),
                    ReferenceId = table.Column<Guid>(type: "char(36)", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "varchar(191)", maxLength: 191, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WalletTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WalletTransactions_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "WalletWithdrawals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    AmountCents = table.Column<int>(type: "int", nullable: false),
                    PixKey = table.Column<string>(type: "varchar(77)", maxLength: 77, nullable: false),
                    PixKeyType = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: false),
                    Status = table.Column<string>(type: "varchar(24)", maxLength: 24, nullable: false),
                    Provider = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    ProviderCorrelationId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ProviderEndToEndId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true),
                    FailureReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WalletWithdrawals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WalletWithdrawals_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "GameItemPriceHistory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ItemId = table.Column<Guid>(type: "char(36)", nullable: false),
                    PriceCents = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    RecordedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameItemPriceHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GameItemPriceHistory_GameItems_ItemId",
                        column: x => x.ItemId,
                        principalTable: "GameItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "UserInventoryItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ItemId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Status = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    AcquisitionType = table.Column<string>(type: "varchar(24)", maxLength: 24, nullable: false),
                    AcquiredPriceCents = table.Column<int>(type: "int", nullable: false),
                    AcquiredAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserInventoryItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserInventoryItems_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserInventoryItems_GameItems_ItemId",
                        column: x => x.ItemId,
                        principalTable: "GameItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "MarketListings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ItemId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SellerUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    PriceCents = table.Column<int>(type: "int", nullable: false),
                    FeeCents = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    BuyerUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    SoldAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CancelledAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarketListings", x => x.Id);
                    table.CheckConstraint("CK_MarketListings_PricePositive", "PriceCents > 0");
                    table.ForeignKey(
                        name: "FK_MarketListings_AspNetUsers_SellerUserId",
                        column: x => x.SellerUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarketListings_GameItems_ItemId",
                        column: x => x.ItemId,
                        principalTable: "GameItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarketListings_UserInventoryItems_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "UserInventoryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_GameItemPriceHistory_ItemId_RecordedAtUtc",
                table: "GameItemPriceHistory",
                columns: new[] { "ItemId", "RecordedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_GameItems_GameId_Status",
                table: "GameItems",
                columns: new[] { "GameId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_GameItems_Slug",
                table: "GameItems",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MarketListings_InventoryItemId_Status",
                table: "MarketListings",
                columns: new[] { "InventoryItemId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_MarketListings_ItemId_Status_PriceCents",
                table: "MarketListings",
                columns: new[] { "ItemId", "Status", "PriceCents" });

            migrationBuilder.CreateIndex(
                name: "IX_MarketListings_SellerUserId_Status",
                table: "MarketListings",
                columns: new[] { "SellerUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentWebhookEvents_DeduplicationKey",
                table: "PaymentWebhookEvents",
                column: "DeduplicationKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentWebhookEvents_ReferenceId_ProcessedAtUtc",
                table: "PaymentWebhookEvents",
                columns: new[] { "ReferenceId", "ProcessedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_UserInventoryItems_ItemId",
                table: "UserInventoryItems",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_UserInventoryItems_UserId_ItemId",
                table: "UserInventoryItems",
                columns: new[] { "UserId", "ItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_WalletDeposits_ProviderCorrelationId",
                table: "WalletDeposits",
                column: "ProviderCorrelationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WalletDeposits_UserId_CreatedAtUtc",
                table: "WalletDeposits",
                columns: new[] { "UserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_WalletTransactions_IdempotencyKey",
                table: "WalletTransactions",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WalletTransactions_ReferenceType_ReferenceId",
                table: "WalletTransactions",
                columns: new[] { "ReferenceType", "ReferenceId" });

            migrationBuilder.CreateIndex(
                name: "IX_WalletTransactions_UserId_CreatedAtUtc",
                table: "WalletTransactions",
                columns: new[] { "UserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_WalletWithdrawals_ProviderCorrelationId",
                table: "WalletWithdrawals",
                column: "ProviderCorrelationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WalletWithdrawals_Status_CreatedAtUtc",
                table: "WalletWithdrawals",
                columns: new[] { "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_WalletWithdrawals_UserId_CreatedAtUtc",
                table: "WalletWithdrawals",
                columns: new[] { "UserId", "CreatedAtUtc" });

            // Starter catalog: Dash & Crash items with their first reference value. Idempotent (NOT EXISTS).
            migrationBuilder.Sql(
                """
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, IsSoldInStore, IsTradable, Status, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'bbbb2222-2222-4222-8222-000000000001', g.Id, 'turbo-nitro-dourado', 'Turbo Nitro Dourado', 'Rastro dourado no boost do seu carro em Dash & Crash.', 'Épico', NULL, 2400, 1, 1, 'Active', UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games g WHERE g.Slug = 'dash-and-crash' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'turbo-nitro-dourado');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, IsSoldInStore, IsTradable, Status, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'bbbb2222-2222-4222-8222-000000000002', g.Id, 'lamina-do-alvorecer', 'Lâmina do Alvorecer', 'Acabamento especial para a carroceria.', 'Épico', '/store/item-lamina-alvorecer.svg', 2190, 1, 1, 'Active', UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games g WHERE g.Slug = 'dash-and-crash' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'lamina-do-alvorecer');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, IsSoldInStore, IsTradable, Status, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'bbbb2222-2222-4222-8222-000000000003', g.Id, 'rastro-estelar', 'Rastro Estelar', 'Deixe um rastro de luz a cada volta.', 'Raro', '/store/item-rastro-estelar.svg', 1590, 1, 1, 'Active', UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games g WHERE g.Slug = 'dash-and-crash' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'rastro-estelar');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, IsSoldInStore, IsTradable, Status, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'bbbb2222-2222-4222-8222-000000000004', g.Id, 'modulo-pulse', 'Módulo Pulse', 'Visual reativo para o painel do veículo.', 'Comum', '/store/item-modulo-pulse.svg', 1290, 1, 1, 'Active', UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games g WHERE g.Slug = 'dash-and-crash' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'modulo-pulse');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), i.Id, i.ReferencePriceCents, 'Initial', NULL, i.CreatedAtUtc
                FROM GameItems i WHERE NOT EXISTS (SELECT 1 FROM GameItemPriceHistory h WHERE h.ItemId = i.Id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GameItemPriceHistory");

            migrationBuilder.DropTable(
                name: "MarketListings");

            migrationBuilder.DropTable(
                name: "PaymentWebhookEvents");

            migrationBuilder.DropTable(
                name: "WalletDeposits");

            migrationBuilder.DropTable(
                name: "Wallets");

            migrationBuilder.DropTable(
                name: "WalletTransactions");

            migrationBuilder.DropTable(
                name: "WalletWithdrawals");

            migrationBuilder.DropTable(
                name: "UserInventoryItems");

            migrationBuilder.DropTable(
                name: "GameItems");
        }
    }
}
