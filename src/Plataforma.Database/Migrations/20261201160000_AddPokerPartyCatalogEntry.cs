using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Plataforma.Database;

#nullable disable

namespace Plataforma.Database.Migrations;

[DbContext(typeof(PlatformDbContext))]
[Migration("20261201160000_AddPokerPartyCatalogEntry")]
public sealed class AddPokerPartyCatalogEntry : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            INSERT INTO Games (
                Id, Name, Slug, Description, IconUrl, StudioId, Tagline, Category,
                PriceCents, DiscountPercent, BannerUrl, ScreenshotsJson, SupportsWebGl,
                SupportsWindows, SupportsMobile, MinRequirementsJson, RecRequirementsJson,
                LatestVersion, IsFeatured, Status, CreatedAtUtc, UpdatedAtUtc)
            SELECT
                '44444444-4444-4444-8444-444444444444',
                'Poker Party',
                'poker-party',
                'Texas Hold''em multiplayer no bar do porão. Jogue com amigos no navegador ou no PC.',
                '/store/poker-party.svg',
                (SELECT Id FROM Studios WHERE Slug = 'vertex-lab' LIMIT 1),
                'Sua mesa. Suas regras. Sua partida.',
                'Cartas',
                0,
                0,
                '/store/poker-party.svg',
                JSON_ARRAY('/store/poker-party.svg'),
                1,
                1,
                0,
                JSON_OBJECT(
                    'os', 'Windows 10 64-bit / navegador WebGL2',
                    'cpu', 'Dual Core 2.4 GHz',
                    'ram', '8 GB RAM',
                    'gpu', 'Compatível com WebGL2 / DirectX 11',
                    'storage', '2 GB disponíveis'),
                JSON_OBJECT(
                    'os', 'Windows 11 64-bit / Chrome ou Edge atualizados',
                    'cpu', 'Quad Core 3.2 GHz',
                    'ram', '16 GB RAM',
                    'gpu', 'GTX 1060 / Radeon RX 580 ou equivalente',
                    'storage', '4 GB SSD'),
                'v0.1',
                1,
                'Published',
                UTC_TIMESTAMP(6),
                UTC_TIMESTAMP(6)
            FROM DUAL
            WHERE NOT EXISTS (SELECT 1 FROM Games WHERE Slug = 'poker-party');

            UPDATE Games
            SET Name = 'Poker Party',
                Description = 'Texas Hold''em multiplayer no bar do porão. Jogue com amigos no navegador ou no PC.',
                IconUrl = '/store/poker-party.svg',
                StudioId = COALESCE(
                    (SELECT Id FROM Studios WHERE Slug = 'vertex-lab' LIMIT 1),
                    StudioId),
                Tagline = 'Sua mesa. Suas regras. Sua partida.',
                Category = 'Cartas',
                PriceCents = 0,
                BannerUrl = '/store/poker-party.svg',
                ScreenshotsJson = JSON_ARRAY('/store/poker-party.svg'),
                SupportsWebGl = 1,
                SupportsWindows = 1,
                SupportsMobile = 0,
                MinRequirementsJson = JSON_OBJECT(
                    'os', 'Windows 10 64-bit / navegador WebGL2',
                    'cpu', 'Dual Core 2.4 GHz',
                    'ram', '8 GB RAM',
                    'gpu', 'Compatível com WebGL2 / DirectX 11',
                    'storage', '2 GB disponíveis'),
                RecRequirementsJson = JSON_OBJECT(
                    'os', 'Windows 11 64-bit / Chrome ou Edge atualizados',
                    'cpu', 'Quad Core 3.2 GHz',
                    'ram', '16 GB RAM',
                    'gpu', 'GTX 1060 / Radeon RX 580 ou equivalente',
                    'storage', '4 GB SSD'),
                LatestVersion = 'v0.1',
                IsFeatured = 1,
                Status = 'Published',
                UpdatedAtUtc = UTC_TIMESTAMP(6)
            WHERE Slug = 'poker-party';
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            "DELETE FROM Games WHERE Id = '44444444-4444-4444-8444-444444444444';");
    }
}
