using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <summary>
    /// Poker Party: the "Hip Hop Dancing" animation is now Parafuso's "Dança do Robô" (it comes with the character),
    /// so the separate "Passinho Hip-Hop" victory stops being sold in the store. Copies already owned are kept.
    /// Data only.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261207170000_PokerPartyHipHopBecomesRobotDance")]
    public partial class PokerPartyHipHopBecomesRobotDance : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE GameItems SET IsSoldInStore = 0, UpdatedAtUtc = UTC_TIMESTAMP(6)
                WHERE Slug = 'poker-party-vitoria-hiphop' AND IsSoldInStore = 1;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE GameItems SET IsSoldInStore = 1, UpdatedAtUtc = UTC_TIMESTAMP(6)
                WHERE Slug = 'poker-party-vitoria-hiphop' AND IsSoldInStore = 0;
                """);
        }
    }
}
