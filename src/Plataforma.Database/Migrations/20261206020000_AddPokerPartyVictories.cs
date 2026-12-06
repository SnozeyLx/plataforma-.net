using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <summary>
    /// Poker Party victory animations sold in the store (R$ 3,00 each). The free ones ship with the game and are not items;
    /// "Dança do Robô" and "Uivo à Lua" come with the Parafuso and Uivo characters and are not sold separately.
    /// Data only: <see cref="Entities.GameItemKind.Victory"/> is stored as text, so the model does not change.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261206020000_AddPokerPartyVictories")]
    public partial class AddPokerPartyVictories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'd5b00001-0000-4000-8000-000000000001', Id, 'poker-party-vitoria-classic', 'Vitória Clássica', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Braços para o alto e peito estufado.', 'Comum', NULL, 300, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-classic');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'd5b00001-0000-4000-8000-000000000001', 300, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'd5b00001-0000-4000-8000-000000000001')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'd5b00001-0000-4000-8000-000000000001');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'd5b00002-0000-4000-8000-000000000002', Id, 'poker-party-vitoria-hiphop', 'Passinho Hip-Hop', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Gingado de hip-hop comemorando o pote.', 'Comum', NULL, 300, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-hiphop');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'd5b00002-0000-4000-8000-000000000002', 300, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'd5b00002-0000-4000-8000-000000000002')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'd5b00002-0000-4000-8000-000000000002');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'd5b00003-0000-4000-8000-000000000003', Id, 'poker-party-vitoria-samba', 'Samba no Pé', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Samba animado para celebrar a vitória.', 'Comum', NULL, 300, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-samba');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'd5b00003-0000-4000-8000-000000000003', 300, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'd5b00003-0000-4000-8000-000000000003')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'd5b00003-0000-4000-8000-000000000003');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'd5b00004-0000-4000-8000-000000000004', Id, 'poker-party-vitoria-chicken', 'Dança da Galinha', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Bate as asas e provoca a mesa.', 'Comum', NULL, 300, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-chicken');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'd5b00004-0000-4000-8000-000000000004', 300, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'd5b00004-0000-4000-8000-000000000004')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'd5b00004-0000-4000-8000-000000000004');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'd5b00006-0000-4000-8000-000000000006', Id, 'poker-party-vitoria-silly', 'Dancinha Boba', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Sem vergonha nenhuma de ganhar.', 'Comum', NULL, 300, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-silly');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'd5b00006-0000-4000-8000-000000000006', 300, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'd5b00006-0000-4000-8000-000000000006')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'd5b00006-0000-4000-8000-000000000006');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'd5b00007-0000-4000-8000-000000000007', Id, 'poker-party-vitoria-shuffle', 'Shuffle', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Pés rápidos no ritmo da vitória.', 'Comum', NULL, 300, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-shuffle');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'd5b00007-0000-4000-8000-000000000007', 300, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'd5b00007-0000-4000-8000-000000000007')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'd5b00007-0000-4000-8000-000000000007');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'd5b00008-0000-4000-8000-000000000008', Id, 'poker-party-vitoria-salsa', 'Salsa', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Passos de salsa para fechar a mão com estilo.', 'Comum', NULL, 300, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-salsa');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'd5b00008-0000-4000-8000-000000000008', 300, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'd5b00008-0000-4000-8000-000000000008')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'd5b00008-0000-4000-8000-000000000008');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'd5b00009-0000-4000-8000-000000000009', Id, 'poker-party-vitoria-twist', 'Twist', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Twist dos anos 60, girando o quadril para comemorar o pote.', 'Comum', NULL, 300, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-twist');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'd5b00009-0000-4000-8000-000000000009', 300, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'd5b00009-0000-4000-8000-000000000009')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'd5b00009-0000-4000-8000-000000000009');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM GameItemPriceHistory WHERE ItemId IN (SELECT Id FROM GameItems WHERE Kind = 'Victory' AND Slug LIKE 'poker-party-vitoria-%' AND StoreSoldCount = 0);
                DELETE FROM GameItems WHERE Kind = 'Victory' AND Slug LIKE 'poker-party-vitoria-%' AND StoreSoldCount = 0;
                """);
        }
    }
}
