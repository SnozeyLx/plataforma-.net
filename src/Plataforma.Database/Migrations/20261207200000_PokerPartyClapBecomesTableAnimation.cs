using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <summary>
    /// Poker Party: "Aplausos" stops being a victory and becomes a seated table animation (the player claps during
    /// the game). The same item row is converted in place (new slug/kind/price), so copies already owned are kept.
    /// Data only.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261207200000_PokerPartyClapBecomesTableAnimation")]
    public partial class PokerPartyClapBecomesTableAnimation : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE GameItems
                SET Slug = 'poker-party-mesa-clap',
                    Kind = 'TableAnimation',
                    Rarity = 'Comum',
                    ReferencePriceCents = 490,
                    Description = 'Animação de mesa do Poker Party: seu personagem faz essa reação sentado à mesa, entre as mãos. Bate palmas na cadeira, para a jogada de alguém ou a própria.',
                    UpdatedAtUtc = UTC_TIMESTAMP(6)
                WHERE Slug = 'poker-party-vitoria-clap'
                  AND NOT EXISTS (SELECT 1 FROM (SELECT Slug FROM GameItems WHERE Slug = 'poker-party-mesa-clap') AS taken);

                INSERT INTO GameItemPriceHistory (Id, ItemId, PriceCents, Reason, ChangedByUserId, RecordedAtUtc)
                SELECT UUID(), Id, 490, 'AdminUpdate', NULL, UTC_TIMESTAMP(6)
                FROM GameItems WHERE Slug = 'poker-party-mesa-clap' AND ReferencePriceCents = 490;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE GameItems
                SET Slug = 'poker-party-vitoria-clap',
                    Kind = 'Victory',
                    Rarity = 'Raro',
                    ReferencePriceCents = 990,
                    Description = 'Animação de vitória do Poker Party: toca quando você ganha a mão. Bate palmas para a própria jogada.',
                    UpdatedAtUtc = UTC_TIMESTAMP(6)
                WHERE Slug = 'poker-party-mesa-clap';
                """);
        }
    }
}
