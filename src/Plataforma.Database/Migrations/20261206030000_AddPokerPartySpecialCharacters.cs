using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <summary>
    /// Poker Party special characters (R$ 15,00 each): Uivo (werewolf) and Parafuso (retro robot).
    /// Each one only wears its own outfit and unlocks a victory animation for every character (Uivo à Lua / Dança do Robô). Data only: <see cref="Entities.GameItemKind.Character"/> is stored as text.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261206030000_AddPokerPartySpecialCharacters")]
    public partial class AddPokerPartySpecialCharacters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c4a00008-0000-4000-8000-000000000008', Id, 'poker-party-personagem-uivo', 'Uivo', 'Personagem especial Uivo do Poker Party (vem com a roupa e a vitória Uivo à Lua, que serve em todos os personagens). Lobisomem cinzento de olhos vermelhos e cicatriz no rosto, com camisa de flanela, cauda e garras.', 'Épico', '/store/items/personagem-uivo.png', 1500, NULL, NULL, 0, 1, 1, 'Active', 'Character', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-personagem-uivo');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c4a00008-0000-4000-8000-000000000008', 1500, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c4a00008-0000-4000-8000-000000000008')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c4a00008-0000-4000-8000-000000000008');

                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'c4a00009-0000-4000-8000-000000000009', Id, 'poker-party-personagem-parafuso', 'Parafuso', 'Personagem especial Parafuso do Poker Party (vem com a roupa e a vitória Dança do Robô, que serve em todos os personagens). Robô retrô de lata com painel no peito e gravata-borboleta.', 'Épico', '/store/items/personagem-parafuso.png', 1500, NULL, NULL, 0, 1, 1, 'Active', 'Character', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-personagem-parafuso');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'c4a00009-0000-4000-8000-000000000009', 1500, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'c4a00009-0000-4000-8000-000000000009')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'c4a00009-0000-4000-8000-000000000009');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM GameItemPriceHistory WHERE ItemId IN (SELECT Id FROM GameItems WHERE Slug IN ('poker-party-personagem-uivo', 'poker-party-personagem-parafuso') AND StoreSoldCount = 0);
                DELETE FROM GameItems WHERE Slug IN ('poker-party-personagem-uivo', 'poker-party-personagem-parafuso') AND StoreSoldCount = 0;
                """);
        }
    }
}
