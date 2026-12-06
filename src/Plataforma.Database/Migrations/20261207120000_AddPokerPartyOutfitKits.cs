using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <summary>
    /// Second batch of Poker Party outfits sold on their own: hoodie + joggers (male and female),
    /// a camel overcoat and an emerald evening gown. Data only.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261207120000_AddPokerPartyOutfitKits")]
    public partial class AddPokerPartyOutfitKits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e6c00010-0000-4000-8000-000000000010', Id, 'poker-party-roupa-moletom', 'Moletom & Jogger', 'Roupa do Poker Party vendida à parte. Moletom cinza com capuz e calça jogger. Serve em todos os personagens masculinos.', 'Comum', '/store/items/roupa-moletom.png', 490, NULL, NULL, 0, 1, 1, 'Active', 'Outfit', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-roupa-moletom');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e6c00010-0000-4000-8000-000000000010', 490, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e6c00010-0000-4000-8000-000000000010')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e6c00010-0000-4000-8000-000000000010');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e6c00011-0000-4000-8000-000000000011', Id, 'poker-party-roupa-sobretudo', 'Sobretudo Caramelo', 'Roupa do Poker Party vendida à parte. Sobretudo caramelo sobre camisa, gravata e calça social. Serve em todos os personagens masculinos.', 'Épico', '/store/items/roupa-sobretudo.png', 890, NULL, NULL, 0, 1, 1, 'Active', 'Outfit', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-roupa-sobretudo');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e6c00011-0000-4000-8000-000000000011', 890, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e6c00011-0000-4000-8000-000000000011')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e6c00011-0000-4000-8000-000000000011');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e6c00012-0000-4000-8000-000000000012', Id, 'poker-party-roupa-vestido-gala', 'Vestido de Gala Esmeralda', 'Roupa do Poker Party vendida à parte. Vestido longo de gala verde-esmeralda. Serve em todas as personagens femininas.', 'Épico', '/store/items/roupa-vestido-gala.png', 890, NULL, NULL, 0, 1, 1, 'Active', 'Outfit', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-roupa-vestido-gala');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e6c00012-0000-4000-8000-000000000012', 890, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e6c00012-0000-4000-8000-000000000012')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e6c00012-0000-4000-8000-000000000012');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e6c00013-0000-4000-8000-000000000013', Id, 'poker-party-roupa-moletom-f', 'Moletom & Jogger', 'Roupa do Poker Party vendida à parte. Moletom lilás com capuz e calça jogger clara. Serve em todas as personagens femininas.', 'Comum', '/store/items/roupa-moletom-f.png', 490, NULL, NULL, 0, 1, 1, 'Active', 'Outfit', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-roupa-moletom-f');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e6c00013-0000-4000-8000-000000000013', 490, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e6c00013-0000-4000-8000-000000000013')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e6c00013-0000-4000-8000-000000000013');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM GameItemPriceHistory WHERE ItemId IN (SELECT Id FROM GameItems WHERE Slug IN ('poker-party-roupa-moletom', 'poker-party-roupa-sobretudo', 'poker-party-roupa-vestido-gala', 'poker-party-roupa-moletom-f') AND StoreSoldCount = 0);
                DELETE FROM GameItems WHERE Slug IN ('poker-party-roupa-moletom', 'poker-party-roupa-sobretudo', 'poker-party-roupa-vestido-gala', 'poker-party-roupa-moletom-f') AND StoreSoldCount = 0;
                """);
        }
    }
}
