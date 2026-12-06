using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <summary>
    /// Poker Party pricing tiers. The two starters (Lucas, Maya) are free and each comes with outfit + 1 victory;
    /// paid characters cost R$ 5 (outfit) or R$ 7 (outfit + victory); victories sold separately cost more
    /// (R$ 9,90), Twist is the rarest (R$ 14,90, Épico). Victories that are not in the game build yet are taken off
    /// the store (players who already own them keep them) until their animation ships.
    /// Data only.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261206120000_RetierPokerPartyVictories")]
    public partial class RetierPokerPartyVictories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'd5b00010-0000-4000-8000-000000000010', Id, 'poker-party-vitoria-dance', 'Dança da Vitória', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Gingado rítmico comemorando a mão vencedora.', 'Raro', NULL, 990, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-dance');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'd5b00010-0000-4000-8000-000000000010', 990, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'd5b00010-0000-4000-8000-000000000010')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'd5b00010-0000-4000-8000-000000000010');

                UPDATE GameItems SET ReferencePriceCents = 1490, Rarity = 'Épico', UpdatedAtUtc = UTC_TIMESTAMP(6)
                WHERE Slug = 'poker-party-vitoria-twist' AND ReferencePriceCents <> 1490;

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), Id, 1490, 'Retier', NULL, UTC_TIMESTAMP(6)
                FROM GameItems WHERE Slug = 'poker-party-vitoria-twist'
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory h WHERE h.ItemId = GameItems.Id AND h.Reason = 'Retier');

                UPDATE GameItems SET ReferencePriceCents = 990, Rarity = 'Raro', IsSoldInStore = 0, UpdatedAtUtc = UTC_TIMESTAMP(6)
                WHERE Slug IN ('poker-party-vitoria-classic', 'poker-party-vitoria-hiphop', 'poker-party-vitoria-samba',
                               'poker-party-vitoria-chicken', 'poker-party-vitoria-silly', 'poker-party-vitoria-shuffle',
                               'poker-party-vitoria-salsa');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE GameItems SET ReferencePriceCents = 300, Rarity = 'Comum', IsSoldInStore = 1, UpdatedAtUtc = UTC_TIMESTAMP(6)
                WHERE Slug IN ('poker-party-vitoria-classic', 'poker-party-vitoria-hiphop', 'poker-party-vitoria-samba',
                               'poker-party-vitoria-chicken', 'poker-party-vitoria-silly', 'poker-party-vitoria-shuffle',
                               'poker-party-vitoria-salsa', 'poker-party-vitoria-twist');
                DELETE FROM GameItemPriceHistory WHERE ItemId IN (SELECT Id FROM GameItems WHERE Slug = 'poker-party-vitoria-dance' AND StoreSoldCount = 0);
                DELETE FROM GameItems WHERE Slug = 'poker-party-vitoria-dance' AND StoreSoldCount = 0;
                """);
        }
    }
}
