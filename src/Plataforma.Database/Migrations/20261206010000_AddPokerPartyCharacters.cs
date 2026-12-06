using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <summary>
    /// Poker Party characters sold in the store (R$ 5,00 each). Lucas and Maya are free in the game and are not items.
    /// Data only: <see cref="Entities.GameItemKind.Character"/> is stored as text, so the model does not change.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261206010000_AddPokerPartyCharacters")]
    public partial class AddPokerPartyCharacters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c4a00001-0000-4000-8000-000000000001', Id, 'poker-party-personagem-arthur', 'Arthur', 'Personagem Arthur do Poker Party (vem com a roupa). Executivo de terno escuro, sempre elegante na mesa.', 'Raro', '/store/items/personagem-arthur.png', 500, NULL, NULL, 0, 1, 1, 'Active', 'Character', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-personagem-arthur');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c4a00001-0000-4000-8000-000000000001', 500, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c4a00001-0000-4000-8000-000000000001')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c4a00001-0000-4000-8000-000000000001');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c4a00002-0000-4000-8000-000000000002', Id, 'poker-party-personagem-emma', 'Emma', 'Personagem Emma do Poker Party (vem com a roupa). Visual social com saia e blusa listrada.', 'Raro', '/store/items/personagem-emma.png', 500, NULL, NULL, 0, 1, 1, 'Active', 'Character', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-personagem-emma');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c4a00002-0000-4000-8000-000000000002', 500, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c4a00002-0000-4000-8000-000000000002')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c4a00002-0000-4000-8000-000000000002');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c4a00003-0000-4000-8000-000000000003', Id, 'poker-party-personagem-zara', 'Zara', 'Personagem Zara do Poker Party (vem com a roupa). Cabelo longo e liso, camiseta e jeans.', 'Raro', '/store/items/personagem-zara.png', 500, NULL, NULL, 0, 1, 1, 'Active', 'Character', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-personagem-zara');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c4a00003-0000-4000-8000-000000000003', 500, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c4a00003-0000-4000-8000-000000000003')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c4a00003-0000-4000-8000-000000000003');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c4a00004-0000-4000-8000-000000000004', Id, 'poker-party-personagem-diego', 'Diego', 'Personagem Diego do Poker Party (vem com a roupa). Jaqueta casual e estilo descontraído.', 'Raro', '/store/items/personagem-diego.png', 500, NULL, NULL, 0, 1, 1, 'Active', 'Character', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-personagem-diego');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c4a00004-0000-4000-8000-000000000004', 500, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c4a00004-0000-4000-8000-000000000004')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c4a00004-0000-4000-8000-000000000004');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c4a00005-0000-4000-8000-000000000005', Id, 'poker-party-personagem-rafael', 'Rafael', 'Personagem Rafael do Poker Party (vem com a roupa). Camiseta branca e jeans, simples e clássico.', 'Raro', '/store/items/personagem-rafael.png', 500, NULL, NULL, 0, 1, 1, 'Active', 'Character', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-personagem-rafael');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c4a00005-0000-4000-8000-000000000005', 500, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c4a00005-0000-4000-8000-000000000005')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c4a00005-0000-4000-8000-000000000005');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c4a00006-0000-4000-8000-000000000006', Id, 'poker-party-personagem-marcus', 'Marcus', 'Personagem Marcus do Poker Party (vem com a roupa). Black power e camisa listrada.', 'Raro', '/store/items/personagem-marcus.png', 500, NULL, NULL, 0, 1, 1, 'Active', 'Character', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-personagem-marcus');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c4a00006-0000-4000-8000-000000000006', 500, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c4a00006-0000-4000-8000-000000000006')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c4a00006-0000-4000-8000-000000000006');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c4a00007-0000-4000-8000-000000000007', Id, 'poker-party-personagem-yuki', 'Yuki', 'Personagem Yuki do Poker Party (vem com a roupa). Cabelo chanel, camiseta e short jeans.', 'Raro', '/store/items/personagem-yuki.png', 500, NULL, NULL, 0, 1, 1, 'Active', 'Character', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-personagem-yuki');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c4a00007-0000-4000-8000-000000000007', 500, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c4a00007-0000-4000-8000-000000000007')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c4a00007-0000-4000-8000-000000000007');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM GameItemPriceHistory WHERE ItemId IN (SELECT Id FROM GameItems WHERE Kind = 'Character' AND Slug LIKE 'poker-party-personagem-%' AND StoreSoldCount = 0);
                DELETE FROM GameItems WHERE Kind = 'Character' AND Slug LIKE 'poker-party-personagem-%' AND StoreSoldCount = 0;
                """);
        }
    }
}
