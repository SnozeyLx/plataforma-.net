using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <summary>
    /// Poker Party animations that now ship in the game build:
    /// - 5 new victories and 3 seated table animations (<see cref="Entities.GameItemKind.TableAnimation"/>) in the store;
    /// - the 6 victories taken off the store until their animation shipped go back on sale;
    /// - Arthur now comes with "Vitória Clássica", so he moves to the R$ 7 tier (outfit + victory);
    /// - the studio owner's account gets a copy of everything new (same rule as earlier grants).
    /// Data only.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261207150000_AddPokerPartyAnimations")]
    public partial class AddPokerPartyAnimations : Migration
    {
        private const string OwnerNormalizedEmail = "RICHARD_RD20@HOTMAIL.COM";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e7a00001-0000-4000-8000-000000000001', Id, 'poker-party-vitoria-clap', 'Aplausos', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Bate palmas para a própria jogada.', 'Raro', NULL, 990, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-clap');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e7a00001-0000-4000-8000-000000000001', 990, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e7a00001-0000-4000-8000-000000000001')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e7a00001-0000-4000-8000-000000000001');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e7a00002-0000-4000-8000-000000000002', Id, 'poker-party-vitoria-cherry', 'Passinho Cereja', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Passinho de lado, leve e cheio de charme.', 'Raro', NULL, 990, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-cherry');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e7a00002-0000-4000-8000-000000000002', 990, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e7a00002-0000-4000-8000-000000000002')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e7a00002-0000-4000-8000-000000000002');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e7a00003-0000-4000-8000-000000000003', Id, 'poker-party-vitoria-wild', 'Dancinha Maluca', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Joelhos para cima e braços soltos, sem medo do ridículo.', 'Raro', NULL, 990, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-wild');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e7a00003-0000-4000-8000-000000000003', 990, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e7a00003-0000-4000-8000-000000000003')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e7a00003-0000-4000-8000-000000000003');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e7a00004-0000-4000-8000-000000000004', Id, 'poker-party-vitoria-cheering', 'Torcida', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Comemora como quem viu o gol do time.', 'Raro', NULL, 990, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-cheering');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e7a00004-0000-4000-8000-000000000004', 990, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e7a00004-0000-4000-8000-000000000004')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e7a00004-0000-4000-8000-000000000004');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e7a00005-0000-4000-8000-000000000005', Id, 'poker-party-vitoria-rally', 'Agita a Galera', 'Animação de vitória do Poker Party: toca quando você ganha a mão. Abre os braços e chama a mesa para aplaudir.', 'Raro', NULL, 990, NULL, NULL, 0, 1, 1, 'Active', 'Victory', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-vitoria-rally');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e7a00005-0000-4000-8000-000000000005', 990, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e7a00005-0000-4000-8000-000000000005')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e7a00005-0000-4000-8000-000000000005');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e7a00006-0000-4000-8000-000000000006', Id, 'poker-party-mesa-laugh', 'Gargalhada', 'Animação de mesa do Poker Party: seu personagem faz essa reação sentado à mesa, entre as mãos. Ri alto, batendo na perna.', 'Comum', NULL, 490, NULL, NULL, 0, 1, 1, 'Active', 'TableAnimation', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-mesa-laugh');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e7a00006-0000-4000-8000-000000000006', 490, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e7a00006-0000-4000-8000-000000000006')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e7a00006-0000-4000-8000-000000000006');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e7a00007-0000-4000-8000-000000000007', Id, 'poker-party-mesa-disapproval', 'Reprovação', 'Animação de mesa do Poker Party: seu personagem faz essa reação sentado à mesa, entre as mãos. Balança a cabeça, sem acreditar na jogada.', 'Comum', NULL, 490, NULL, NULL, 0, 1, 1, 'Active', 'TableAnimation', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-mesa-disapproval');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e7a00007-0000-4000-8000-000000000007', 490, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e7a00007-0000-4000-8000-000000000007')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e7a00007-0000-4000-8000-000000000007');
                INSERT INTO GameItems (Id, GameId, Slug, Name, Description, Rarity, ImageUrl, ReferencePriceCents, MarketPriceCents, MaxSupply, StoreSoldCount, IsSoldInStore, IsTradable, Status, Kind, FaceValue, CreatedAtUtc, UpdatedAtUtc)
                SELECT 'e7a00008-0000-4000-8000-000000000008', Id, 'poker-party-mesa-cheer', 'Torcendo Sentado', 'Animação de mesa do Poker Party: seu personagem faz essa reação sentado à mesa, entre as mãos. Vibra na cadeira com os braços para cima.', 'Comum', NULL, 490, NULL, NULL, 0, 1, 1, 'Active', 'TableAnimation', NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
                FROM Games WHERE Slug = 'poker-party' AND NOT EXISTS (SELECT 1 FROM GameItems WHERE Slug = 'poker-party-mesa-cheer');

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), 'e7a00008-0000-4000-8000-000000000008', 490, 'Initial', NULL, UTC_TIMESTAMP(6)
                FROM DUAL WHERE EXISTS (SELECT 1 FROM GameItems WHERE Id = 'e7a00008-0000-4000-8000-000000000008')
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory WHERE ItemId = 'e7a00008-0000-4000-8000-000000000008');

                UPDATE GameItems SET IsSoldInStore = 1, UpdatedAtUtc = UTC_TIMESTAMP(6)
                WHERE Slug IN ('poker-party-vitoria-hiphop', 'poker-party-vitoria-samba', 'poker-party-vitoria-chicken', 'poker-party-vitoria-silly', 'poker-party-vitoria-shuffle', 'poker-party-vitoria-salsa') AND IsSoldInStore = 0;

                UPDATE GameItems SET ReferencePriceCents = 700, UpdatedAtUtc = UTC_TIMESTAMP(6)
                WHERE Slug = 'poker-party-personagem-arthur' AND ReferencePriceCents <> 700;

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), Id, 700, 'Retier', NULL, UTC_TIMESTAMP(6)
                FROM GameItems WHERE Slug = 'poker-party-personagem-arthur'
                  AND NOT EXISTS (SELECT 1 FROM GameItemPriceHistory h WHERE h.ItemId = GameItems.Id AND h.Reason = 'Retier');

                INSERT INTO UserInventoryItems (Id, UserId, ItemId, Status, ChipSessionId, AcquisitionType, AcquiredPriceCents, AcquiredAtUtc)
                SELECT UUID(), u.Id, i.Id, 'Owned', NULL, 'Grant', 0, UTC_TIMESTAMP(6)
                FROM AspNetUsers u
                JOIN GameItems i ON i.Kind IN ('Character', 'Victory', 'Outfit', 'TableAnimation')
                JOIN Games g ON g.Id = i.GameId AND g.Slug = 'poker-party'
                WHERE u.NormalizedEmail = '{OwnerNormalizedEmail}'
                  AND NOT EXISTS (SELECT 1 FROM UserInventoryItems x WHERE x.UserId = u.Id AND x.ItemId = i.Id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                DELETE x FROM UserInventoryItems x
                JOIN AspNetUsers u ON u.Id = x.UserId
                JOIN GameItems i ON i.Id = x.ItemId AND i.Slug IN ('poker-party-vitoria-clap', 'poker-party-vitoria-cherry', 'poker-party-vitoria-wild', 'poker-party-vitoria-cheering', 'poker-party-vitoria-rally', 'poker-party-mesa-laugh', 'poker-party-mesa-disapproval', 'poker-party-mesa-cheer')
                WHERE u.NormalizedEmail = '{OwnerNormalizedEmail}' AND x.AcquisitionType = 'Grant' AND x.Status = 'Owned';
                UPDATE GameItems SET IsSoldInStore = 0, UpdatedAtUtc = UTC_TIMESTAMP(6) WHERE Slug IN ('poker-party-vitoria-hiphop', 'poker-party-vitoria-samba', 'poker-party-vitoria-chicken', 'poker-party-vitoria-silly', 'poker-party-vitoria-shuffle', 'poker-party-vitoria-salsa');
                UPDATE GameItems SET ReferencePriceCents = 500, UpdatedAtUtc = UTC_TIMESTAMP(6) WHERE Slug = 'poker-party-personagem-arthur';
                DELETE FROM GameItemPriceHistory WHERE ItemId IN (SELECT Id FROM GameItems WHERE Slug IN ('poker-party-vitoria-clap', 'poker-party-vitoria-cherry', 'poker-party-vitoria-wild', 'poker-party-vitoria-cheering', 'poker-party-vitoria-rally', 'poker-party-mesa-laugh', 'poker-party-mesa-disapproval', 'poker-party-mesa-cheer') AND StoreSoldCount = 0);
                DELETE FROM GameItems WHERE Slug IN ('poker-party-vitoria-clap', 'poker-party-vitoria-cherry', 'poker-party-vitoria-wild', 'poker-party-vitoria-cheering', 'poker-party-vitoria-rally', 'poker-party-mesa-laugh', 'poker-party-mesa-disapproval', 'poker-party-mesa-cheer') AND StoreSoldCount = 0;
                """);
        }
    }
}
