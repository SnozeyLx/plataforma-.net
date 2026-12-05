using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddChipTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ChipSessionId",
                table: "UserInventoryItems",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FaceValue",
                table: "GameItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "GameItems",
                type: "varchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Cosmetic");

            migrationBuilder.CreateTable(
                name: "ChipHandSettlements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TableKey = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    HandKey = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    MovedUnits = table.Column<long>(type: "bigint", nullable: false),
                    SettledAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChipHandSettlements", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ChipTableSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    GameId = table.Column<Guid>(type: "char(36)", nullable: false),
                    TableKey = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    BuyInUnits = table.Column<long>(type: "bigint", nullable: false),
                    StackUnits = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    CloseReason = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: true),
                    OpenedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    LastSeenAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChipTableSessions", x => x.Id);
                    table.CheckConstraint("CK_ChipTableSessions_BuyInPositive", "BuyInUnits > 0");
                    table.CheckConstraint("CK_ChipTableSessions_StackNotNegative", "StackUnits >= 0");
                    table.ForeignKey(
                        name: "FK_ChipTableSessions_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChipTableSessions_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_UserInventoryItems_ChipSessionId",
                table: "UserInventoryItems",
                column: "ChipSessionId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_GameItems_ChipFaceValue",
                table: "GameItems",
                sql: "FaceValue IS NULL OR FaceValue > 0");

            migrationBuilder.CreateIndex(
                name: "IX_ChipHandSettlements_TableKey_HandKey",
                table: "ChipHandSettlements",
                columns: new[] { "TableKey", "HandKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChipTableSessions_GameId",
                table: "ChipTableSessions",
                column: "GameId");

            migrationBuilder.CreateIndex(
                name: "IX_ChipTableSessions_Status_LastSeenAtUtc",
                table: "ChipTableSessions",
                columns: new[] { "Status", "LastSeenAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ChipTableSessions_TableKey_Status",
                table: "ChipTableSessions",
                columns: new[] { "TableKey", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ChipTableSessions_UserId_Status",
                table: "ChipTableSessions",
                columns: new[] { "UserId", "Status" });

            // Poker Party chips: 1, 5, 10, 25 and 50 at R$ 0,10 per unit of face value; unlimited in the store for now.
            migrationBuilder.Sql(
                """
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c41b0001-0000-4000-8000-000000000001', Id, 'poker-party-ficha-1', 'Ficha 1', 'Ficha branca de valor 1 para as mesas de fichas do Poker Party.', 'Comum', '/store/items/ficha-1.svg', 10, NULL, NULL, 0, 1, 1, 'Active', 'Chip', 1, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-ficha-1');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c41b0001-0000-4000-8000-000000000001', 10, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c41b0001-0000-4000-8000-000000000001')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c41b0001-0000-4000-8000-000000000001');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c41b0005-0000-4000-8000-000000000005', Id, 'poker-party-ficha-5', 'Ficha 5', 'Ficha vermelha de valor 5 para as mesas de fichas do Poker Party.', 'Comum', '/store/items/ficha-5.svg', 50, NULL, NULL, 0, 1, 1, 'Active', 'Chip', 5, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-ficha-5');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c41b0005-0000-4000-8000-000000000005', 50, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c41b0005-0000-4000-8000-000000000005')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c41b0005-0000-4000-8000-000000000005');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c41b0010-0000-4000-8000-000000000010', Id, 'poker-party-ficha-10', 'Ficha 10', 'Ficha azul de valor 10 para as mesas de fichas do Poker Party.', 'Comum', '/store/items/ficha-10.svg', 100, NULL, NULL, 0, 1, 1, 'Active', 'Chip', 10, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-ficha-10');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c41b0010-0000-4000-8000-000000000010', 100, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c41b0010-0000-4000-8000-000000000010')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c41b0010-0000-4000-8000-000000000010');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c41b0025-0000-4000-8000-000000000025', Id, 'poker-party-ficha-25', 'Ficha 25', 'Ficha verde de valor 25 para as mesas de fichas do Poker Party.', 'Comum', '/store/items/ficha-25.svg', 250, NULL, NULL, 0, 1, 1, 'Active', 'Chip', 25, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-ficha-25');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c41b0025-0000-4000-8000-000000000025', 250, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c41b0025-0000-4000-8000-000000000025')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c41b0025-0000-4000-8000-000000000025');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c41b0050-0000-4000-8000-000000000050', Id, 'poker-party-ficha-50', 'Ficha 50', 'Ficha preta de valor 50 para as mesas de fichas do Poker Party.', 'Comum', '/store/items/ficha-50.svg', 500, NULL, NULL, 0, 1, 1, 'Active', 'Chip', 50, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-ficha-50');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c41b0050-0000-4000-8000-000000000050', 500, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c41b0050-0000-4000-8000-000000000050')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c41b0050-0000-4000-8000-000000000050');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM GameItemPriceHistory WHERE ItemId IN (SELECT Id FROM GameItems WHERE Kind = 'Chip' AND Slug LIKE 'poker-party-ficha-%');
                DELETE FROM GameItems WHERE Kind = 'Chip' AND Slug LIKE 'poker-party-ficha-%' AND StoreSoldCount = 0;
                """);

            migrationBuilder.DropTable(
                name: "ChipHandSettlements");

            migrationBuilder.DropTable(
                name: "ChipTableSessions");

            migrationBuilder.DropIndex(
                name: "IX_UserInventoryItems_ChipSessionId",
                table: "UserInventoryItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_GameItems_ChipFaceValue",
                table: "GameItems");

            migrationBuilder.DropColumn(
                name: "ChipSessionId",
                table: "UserInventoryItems");

            migrationBuilder.DropColumn(
                name: "FaceValue",
                table: "GameItems");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "GameItems");
        }
    }
}
