using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <summary>
    /// Poker Party: the old robot dance comes back to the store as the victory "Pane no Sistema"
    /// (poker-party-vitoria-robotbreak, R$ 9,90) and is granted to the owner account. Data only.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261207180000_AddPokerPartyRobotBreakVictory")]
    public partial class AddPokerPartyRobotBreakVictory : Migration
    {
        private const string OwnerNormalizedEmail = "RICHARD_RD20@HOTMAIL.COM";
        private const string ItemId = "e7a00009-0000-4000-8000-000000000009";

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT '{ItemId}', Id, 'poker-party-vitoria-robotbreak', 'Pane no Sistema', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Passos travados e estalados, como um robô dando curto no meio da comemoração.', 'Raro', NULL, 990, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-robotbreak');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), '{ItemId}', 990, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = '{ItemId}')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = '{ItemId}');

                INSERT INTO UserInventoryItems (Id, UserId, ItemId, Status, ChipSessionId, AcquisitionType, AcquiredPriceCents, AcquiredAtUtc)
                SELECT UUID(), u.Id, i.Id, 'Owned', NULL, 'Grant', 0, UTC_TIMESTAMP(6)
                FROM AspNetUsers u
                JOIN GameItems i ON i.Slug = 'poker-party-vitoria-robotbreak'
                WHERE u.NormalizedEmail = '{OwnerNormalizedEmail}'
                  AND NOT EXISTS (SELECT 1 FROM UserInventoryItems x WHERE x.UserId = u.Id AND x.ItemId = i.Id);
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                DELETE x FROM UserInventoryItems x
                JOIN AspNetUsers u ON u.Id = x.UserId
                JOIN GameItems i ON i.Id = x.ItemId AND i.Slug = 'poker-party-vitoria-robotbreak'
                WHERE u.NormalizedEmail = '{OwnerNormalizedEmail}' AND x.AcquisitionType = 'Grant' AND x.Status = 'Owned';
                DELETE FROM GameItemPriceHistory WHERE ItemId IN (SELECT Id FROM GameItems WHERE Slug = 'poker-party-vitoria-robotbreak' AND StoreSoldCount = 0);
                DELETE FROM GameItems WHERE Slug = 'poker-party-vitoria-robotbreak' AND StoreSoldCount = 0;
                """);
        }
    }
}
