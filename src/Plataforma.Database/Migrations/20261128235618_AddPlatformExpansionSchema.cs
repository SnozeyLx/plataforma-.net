using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformExpansionSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClientPlatform",
                table: "RefreshTokens",
                type: "varchar(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "Web");

            migrationBuilder.AddColumn<string>(
                name: "DeviceName",
                table: "RefreshTokens",
                type: "varchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastUsedAtUtc",
                table: "RefreshTokens",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BannerUrl",
                table: "Games",
                type: "varchar(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Games",
                type: "varchar(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "Ação");

            migrationBuilder.AddColumn<string>(
                name: "ChangelogJson",
                table: "Games",
                type: "json",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DiscountPercent",
                table: "Games",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsFeatured",
                table: "Games",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "LatestVersion",
                table: "Games",
                type: "varchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MinRequirementsJson",
                table: "Games",
                type: "json",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PriceCents",
                table: "Games",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "RecRequirementsJson",
                table: "Games",
                type: "json",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReleaseDateUtc",
                table: "Games",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScreenshotsJson",
                table: "Games",
                type: "json",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "StudioId",
                table: "Games",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SupportsMobile",
                table: "Games",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SupportsWebGl",
                table: "Games",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SupportsWindows",
                table: "Games",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Tagline",
                table: "Games",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrailerUrl",
                table: "Games",
                type: "varchar(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsFavorite",
                table: "GameEntitlements",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "LastLaunchedPlatform",
                table: "GameEntitlements",
                type: "varchar(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReadAtUtc",
                table: "FriendMessages",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AcceptedTermsAtUtc",
                table: "AspNetUsers",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BannerThemeId",
                table: "AspNetUsers",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "Bio",
                table: "AspNetUsers",
                type: "varchar(280)",
                maxLength: 280,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeactivatedAtUtc",
                table: "AspNetUsers",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FriendRequestPolicy",
                table: "AspNetUsers",
                type: "varchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Everyone");

            migrationBuilder.AddColumn<string>(
                name: "InventoryVisibility",
                table: "AspNetUsers",
                type: "varchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "FriendsOnly");

            migrationBuilder.AddColumn<string>(
                name: "LibraryVisibility",
                table: "AspNetUsers",
                type: "varchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "FriendsOnly");

            migrationBuilder.AddColumn<long>(
                name: "PlatformExperience",
                table: "AspNetUsers",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "PlatformLevel",
                table: "AspNetUsers",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "PreferredLanguage",
                table: "AspNetUsers",
                type: "varchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "pt-BR");

            migrationBuilder.AddColumn<string>(
                name: "ProfileVisibility",
                table: "AspNetUsers",
                type: "varchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Public");

            migrationBuilder.CreateTable(
                name: "PlatformAchievements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Code = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    BadgeIconKey = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, defaultValue: "ember"),
                    Points = table.Column<int>(type: "int", nullable: false),
                    TargetProgress = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformAchievements", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Studios",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Name = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                    Slug = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: false),
                    Description = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: true),
                    LogoUrl = table.Column<string>(type: "varchar(2048)", maxLength: 2048, nullable: true),
                    BannerUrl = table.Column<string>(type: "varchar(2048)", maxLength: 2048, nullable: true),
                    WebsiteUrl = table.Column<string>(type: "varchar(2048)", maxLength: 2048, nullable: true),
                    IsVerified = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Studios", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "UserNotifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Type = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    Title = table.Column<string>(type: "varchar(160)", maxLength: 160, nullable: false),
                    Body = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    ActionPath = table.Column<string>(type: "varchar(512)", maxLength: 512, nullable: true),
                    ReadAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserNotifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserNotifications_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "WishlistItems",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    GameId = table.Column<Guid>(type: "char(36)", nullable: false),
                    NotifyOnDiscount = table.Column<bool>(type: "tinyint(1)", nullable: false, defaultValue: true),
                    AddedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WishlistItems", x => new { x.UserId, x.GameId });
                    table.ForeignKey(
                        name: "FK_WishlistItems_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_WishlistItems_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "UserPlatformAchievements",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    PlatformAchievementId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ProgressCurrent = table.Column<long>(type: "bigint", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserPlatformAchievements", x => new { x.UserId, x.PlatformAchievementId });
                    table.ForeignKey(
                        name: "FK_UserPlatformAchievements_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserPlatformAchievements_PlatformAchievements_PlatformAchiev~",
                        column: x => x.PlatformAchievementId,
                        principalTable: "PlatformAchievements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "StudioFollowers",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudioId = table.Column<Guid>(type: "char(36)", nullable: false),
                    FollowedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudioFollowers", x => new { x.UserId, x.StudioId });
                    table.ForeignKey(
                        name: "FK_StudioFollowers_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StudioFollowers_Studios_StudioId",
                        column: x => x.StudioId,
                        principalTable: "Studios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_UserId_RevokedAtUtc_ExpiresAtUtc",
                table: "RefreshTokens",
                columns: new[] { "UserId", "RevokedAtUtc", "ExpiresAtUtc" });

            migrationBuilder.DropIndex(
                name: "IX_RefreshTokens_UserId",
                table: "RefreshTokens");

            migrationBuilder.CreateIndex(
                name: "IX_Games_Status_IsFeatured",
                table: "Games",
                columns: new[] { "Status", "IsFeatured" });

            migrationBuilder.CreateIndex(
                name: "IX_Games_StudioId_Status",
                table: "Games",
                columns: new[] { "StudioId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_FriendMessages_RecipientUserId_ReadAtUtc",
                table: "FriendMessages",
                columns: new[] { "RecipientUserId", "ReadAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAchievements_Code",
                table: "PlatformAchievements",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StudioFollowers_StudioId",
                table: "StudioFollowers",
                column: "StudioId");

            migrationBuilder.CreateIndex(
                name: "IX_Studios_Slug",
                table: "Studios",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserNotifications_UserId_ReadAtUtc_CreatedAtUtc",
                table: "UserNotifications",
                columns: new[] { "UserId", "ReadAtUtc", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_UserPlatformAchievements_PlatformAchievementId_CompletedAtUtc",
                table: "UserPlatformAchievements",
                columns: new[] { "PlatformAchievementId", "CompletedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_WishlistItems_GameId_AddedAtUtc",
                table: "WishlistItems",
                columns: new[] { "GameId", "AddedAtUtc" });

            migrationBuilder.AddForeignKey(
                name: "FK_Games_Studios_StudioId",
                table: "Games",
                column: "StudioId",
                principalTable: "Studios",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.Sql(
                """
                INSERT INTO Studios (Id, Name, Slug, Description, LogoUrl, BannerUrl, WebsiteUrl, IsVerified, CreatedAtUtc, UpdatedAtUtc)
                SELECT '11111111-1111-4111-8111-111111111111',
                       'Vertex Lab Studio',
                       'vertex-lab',
                       'Criadores de jogos arcade e multiplayer instantâneo na plataforma ON FIRE.',
                       NULL,
                       NULL,
                       NULL,
                       1,
                       UTC_TIMESTAMP(6),
                       UTC_TIMESTAMP(6)
                FROM DUAL
                WHERE NOT EXISTS (SELECT 1 FROM Studios WHERE Slug = 'vertex-lab');

                UPDATE Games
                SET StudioId = COALESCE(StudioId, '11111111-1111-4111-8111-111111111111'),
                    Tagline = COALESCE(Tagline, 'Corrida arcade e ação cooperativa direto no navegador ou no PC.'),
                    Category = 'Corrida',
                    SupportsWebGl = 1,
                    SupportsWindows = 1,
                    IsFeatured = 1,
                    LatestVersion = COALESCE(LatestVersion, 'v0.14'),
                    MinRequirementsJson = COALESCE(MinRequirementsJson, '{"os":"Windows 10 64-bit / Navegador WebGL2","cpu":"Dual Core 2.4 GHz","ram":"4 GB RAM","gpu":"Placa compatível com WebGL2 / DirectX 11","storage":"2 GB"}'),
                    RecRequirementsJson = COALESCE(RecRequirementsJson, '{"os":"Windows 11 64-bit / Chrome ou Edge atualizados","cpu":"Quad Core 3.2 GHz","ram":"8 GB RAM","gpu":"GTX 1060 / Radeon RX 580 ou equivalente","storage":"4 GB SSD"}'),
                    ChangelogJson = COALESCE(ChangelogJson, '[{"version":"v0.14","date":"2026-11","highlights":["Modo cooperativo com salas no jogo","Ajustes de desempenho no player WebGL"]}]')
                WHERE Slug = 'dash-and-crash';

                INSERT INTO PlatformAchievements (Id, Code, Name, Description, BadgeIconKey, Points, TargetProgress, Status, CreatedAtUtc)
                SELECT 'aaaa1111-1111-4111-8111-000000000001', 'FIRST_SPARK', 'Primeira Faísca', 'Crie sua conta e configure sua Gamertag na ON FIRE.', 'ember', 25, 1, 'Active', UTC_TIMESTAMP(6)
                FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM PlatformAchievements WHERE Code = 'FIRST_SPARK');

                INSERT INTO PlatformAchievements (Id, Code, Name, Description, BadgeIconKey, Points, TargetProgress, Status, CreatedAtUtc)
                SELECT 'aaaa1111-1111-4111-8111-000000000002', 'FRIEND_CIRCLE', 'Esquadrão em Formação', 'Adicione seu primeiro amigo confirmado na plataforma.', 'squad', 50, 1, 'Active', UTC_TIMESTAMP(6)
                FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM PlatformAchievements WHERE Code = 'FRIEND_CIRCLE');

                INSERT INTO PlatformAchievements (Id, Code, Name, Description, BadgeIconKey, Points, TargetProgress, Status, CreatedAtUtc)
                SELECT 'aaaa1111-1111-4111-8111-000000000003', 'WEBGL_PIONEER', 'Direto no Navegador', 'Inicie um jogo compatível com WebGL diretamente pela página do jogo.', 'webgl', 50, 1, 'Active', UTC_TIMESTAMP(6)
                FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM PlatformAchievements WHERE Code = 'WEBGL_PIONEER');

                INSERT INTO PlatformAchievements (Id, Code, Name, Description, BadgeIconKey, Points, TargetProgress, Status, CreatedAtUtc)
                SELECT 'aaaa1111-1111-4111-8111-000000000004', 'ONFIRE_COLLECTOR', 'Colecionador ON FIRE', 'Tenha 3 ou mais jogos em sua biblioteca.', 'trophy', 100, 3, 'Active', UTC_TIMESTAMP(6)
                FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM PlatformAchievements WHERE Code = 'ONFIRE_COLLECTOR');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Games_Studios_StudioId",
                table: "Games");

            migrationBuilder.DropTable(
                name: "StudioFollowers");

            migrationBuilder.DropTable(
                name: "UserNotifications");

            migrationBuilder.DropTable(
                name: "UserPlatformAchievements");

            migrationBuilder.DropTable(
                name: "WishlistItems");

            migrationBuilder.DropTable(
                name: "Studios");

            migrationBuilder.DropTable(
                name: "PlatformAchievements");

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_UserId",
                table: "RefreshTokens",
                column: "UserId");

            migrationBuilder.DropIndex(
                name: "IX_RefreshTokens_UserId_RevokedAtUtc_ExpiresAtUtc",
                table: "RefreshTokens");

            migrationBuilder.DropIndex(
                name: "IX_Games_Status_IsFeatured",
                table: "Games");

            migrationBuilder.DropIndex(
                name: "IX_Games_StudioId_Status",
                table: "Games");

            migrationBuilder.DropIndex(
                name: "IX_FriendMessages_RecipientUserId_ReadAtUtc",
                table: "FriendMessages");

            migrationBuilder.DropColumn(
                name: "ClientPlatform",
                table: "RefreshTokens");

            migrationBuilder.DropColumn(
                name: "DeviceName",
                table: "RefreshTokens");

            migrationBuilder.DropColumn(
                name: "LastUsedAtUtc",
                table: "RefreshTokens");

            migrationBuilder.DropColumn(
                name: "BannerUrl",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "ChangelogJson",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "DiscountPercent",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "IsFeatured",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "LatestVersion",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "MinRequirementsJson",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "PriceCents",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "RecRequirementsJson",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "ReleaseDateUtc",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "ScreenshotsJson",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "StudioId",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "SupportsMobile",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "SupportsWebGl",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "SupportsWindows",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "Tagline",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "TrailerUrl",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "IsFavorite",
                table: "GameEntitlements");

            migrationBuilder.DropColumn(
                name: "LastLaunchedPlatform",
                table: "GameEntitlements");

            migrationBuilder.DropColumn(
                name: "ReadAtUtc",
                table: "FriendMessages");

            migrationBuilder.DropColumn(
                name: "AcceptedTermsAtUtc",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "BannerThemeId",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "Bio",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "DeactivatedAtUtc",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "FriendRequestPolicy",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "InventoryVisibility",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "LibraryVisibility",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "PlatformExperience",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "PlatformLevel",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "PreferredLanguage",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "ProfileVisibility",
                table: "AspNetUsers");
        }
    }
}
