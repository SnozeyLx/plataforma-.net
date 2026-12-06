using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <summary>
    /// Poker Party outfits sold on their own (<see cref="Entities.GameItemKind.Outfit"/>, stored as text): suits in new colors,
    /// overalls and dresses. Each one fits every character of the same body type. Data only.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261206150000_AddPokerPartyOutfits")]
    public partial class AddPokerPartyOutfits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e6c00001-0000-4000-8000-000000000001', Id, 'poker-party-roupa-terno-marinho', 'Terno Azul-Marinho', 'Roupa do Poker Party vendida à parte. Terno azul-marinho com camisa branca e gravata listrada. Serve em todos os personagens masculinos.', 'Raro', '/store/items/roupa-terno-marinho.png', 690, NULL, NULL, 0, 1, 1, 'Active', 'Outfit', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-roupa-terno-marinho');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e6c00001-0000-4000-8000-000000000001', 690, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e6c00001-0000-4000-8000-000000000001')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e6c00001-0000-4000-8000-000000000001');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e6c00002-0000-4000-8000-000000000002', Id, 'poker-party-roupa-terno-vinho', 'Terno Vinho', 'Roupa do Poker Party vendida à parte. Terno vinho com camisa branca e gravata listrada. Serve em todos os personagens masculinos.', 'Raro', '/store/items/roupa-terno-vinho.png', 690, NULL, NULL, 0, 1, 1, 'Active', 'Outfit', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-roupa-terno-vinho');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e6c00002-0000-4000-8000-000000000002', 690, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e6c00002-0000-4000-8000-000000000002')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e6c00002-0000-4000-8000-000000000002');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e6c00003-0000-4000-8000-000000000003', Id, 'poker-party-roupa-terno-creme', 'Terno Creme', 'Roupa do Poker Party vendida à parte. Terno creme de verão com sapato marrom. Serve em todos os personagens masculinos.', 'Raro', '/store/items/roupa-terno-creme.png', 690, NULL, NULL, 0, 1, 1, 'Active', 'Outfit', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-roupa-terno-creme');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e6c00003-0000-4000-8000-000000000003', 690, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e6c00003-0000-4000-8000-000000000003')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e6c00003-0000-4000-8000-000000000003');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e6c00004-0000-4000-8000-000000000004', Id, 'poker-party-roupa-macacao', 'Macacão Jeans', 'Roupa do Poker Party vendida à parte. Macacão jeans com camiseta branca. Serve em todos os personagens masculinos.', 'Comum', '/store/items/roupa-macacao.png', 490, NULL, NULL, 0, 1, 1, 'Active', 'Outfit', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-roupa-macacao');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e6c00004-0000-4000-8000-000000000004', 490, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e6c00004-0000-4000-8000-000000000004')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e6c00004-0000-4000-8000-000000000004');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e6c00005-0000-4000-8000-000000000005', Id, 'poker-party-roupa-terno-preto-f', 'Terno Preto', 'Roupa do Poker Party vendida à parte. Terno preto com camisa branca e gravata. Serve em todas as personagens femininas.', 'Raro', '/store/items/roupa-terno-preto-f.png', 690, NULL, NULL, 0, 1, 1, 'Active', 'Outfit', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-roupa-terno-preto-f');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e6c00005-0000-4000-8000-000000000005', 690, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e6c00005-0000-4000-8000-000000000005')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e6c00005-0000-4000-8000-000000000005');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e6c00006-0000-4000-8000-000000000006', Id, 'poker-party-roupa-terno-rose', 'Terno Rosé', 'Roupa do Poker Party vendida à parte. Terno rosé com camisa branca e gravata. Serve em todas as personagens femininas.', 'Raro', '/store/items/roupa-terno-rose.png', 690, NULL, NULL, 0, 1, 1, 'Active', 'Outfit', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-roupa-terno-rose');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e6c00006-0000-4000-8000-000000000006', 690, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e6c00006-0000-4000-8000-000000000006')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e6c00006-0000-4000-8000-000000000006');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e6c00007-0000-4000-8000-000000000007', Id, 'poker-party-roupa-vestido-vermelho', 'Vestido Vermelho', 'Roupa do Poker Party vendida à parte. Vestido vermelho de manga curta. Serve em todas as personagens femininas.', 'Raro', '/store/items/roupa-vestido-vermelho.png', 690, NULL, NULL, 0, 1, 1, 'Active', 'Outfit', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-roupa-vestido-vermelho');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e6c00007-0000-4000-8000-000000000007', 690, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e6c00007-0000-4000-8000-000000000007')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e6c00007-0000-4000-8000-000000000007');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e6c00008-0000-4000-8000-000000000008', Id, 'poker-party-roupa-vestido-preto', 'Vestido Preto', 'Roupa do Poker Party vendida à parte. Vestido preto de manga curta. Serve em todas as personagens femininas.', 'Raro', '/store/items/roupa-vestido-preto.png', 690, NULL, NULL, 0, 1, 1, 'Active', 'Outfit', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-roupa-vestido-preto');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e6c00008-0000-4000-8000-000000000008', 690, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e6c00008-0000-4000-8000-000000000008')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e6c00008-0000-4000-8000-000000000008');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e6c00009-0000-4000-8000-000000000009', Id, 'poker-party-roupa-macacao-f', 'Macacão Jeans', 'Roupa do Poker Party vendida à parte. Macacão jeans com camiseta branca. Serve em todas as personagens femininas.', 'Comum', '/store/items/roupa-macacao-f.png', 490, NULL, NULL, 0, 1, 1, 'Active', 'Outfit', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-roupa-macacao-f');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e6c00009-0000-4000-8000-000000000009', 490, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e6c00009-0000-4000-8000-000000000009')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e6c00009-0000-4000-8000-000000000009');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM GameItemPriceHistory WHERE ItemId IN (SELECT Id FROM GameItems WHERE Slug IN ('poker-party-roupa-terno-marinho', 'poker-party-roupa-terno-vinho', 'poker-party-roupa-terno-creme', 'poker-party-roupa-macacao', 'poker-party-roupa-terno-preto-f', 'poker-party-roupa-terno-rose', 'poker-party-roupa-vestido-vermelho', 'poker-party-roupa-vestido-preto', 'poker-party-roupa-macacao-f') AND StoreSoldCount = 0);
                DELETE FROM GameItems WHERE Slug IN ('poker-party-roupa-terno-marinho', 'poker-party-roupa-terno-vinho', 'poker-party-roupa-terno-creme', 'poker-party-roupa-macacao', 'poker-party-roupa-terno-preto-f', 'poker-party-roupa-terno-rose', 'poker-party-roupa-vestido-vermelho', 'poker-party-roupa-vestido-preto', 'poker-party-roupa-macacao-f') AND StoreSoldCount = 0;
                """);
        }
    }
}
