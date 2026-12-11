using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <summary>
    /// Arte de loja do Poker Party e do Dash &amp; Crash (site e launcher), servida de /store no site:
    /// IconUrl = logo quadrada (biblioteca/detalhe do launcher), BannerUrl = imagem reduzida (cards),
    /// StorePageJson.mediaUrl = capa principal (hero da página do jogo). Só dados.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261208120000_RefreshGameStoreArt")]
    public partial class RefreshGameStoreArt : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE Games
                SET IconUrl = '/store/poker-party-logo.jpg',
                    BannerUrl = '/store/poker-party-capsule.jpg',
                    ScreenshotsJson = JSON_ARRAY('/store/poker-party-cover.jpg', '/store/poker-party-capsule.jpg'),
                    StorePageJson = JSON_SET(COALESCE(StorePageJson, JSON_OBJECT()), '$.mediaUrl', '/store/poker-party-cover.jpg'),
                    UpdatedAtUtc = UTC_TIMESTAMP(6)
                WHERE Slug = 'poker-party';

                UPDATE Games
                SET IconUrl = '/store/dash-and-crash-icon.jpg',
                    BannerUrl = '/store/dash-and-crash-capsule.jpg',
                    ScreenshotsJson = JSON_ARRAY(
                        '/store/dash-and-crash-shot-b656959.jpg',
                        '/store/dash-and-crash-shot-l450271.jpg',
                        '/store/dash-and-crash-shot-m083911.jpg'),
                    StorePageJson = JSON_SET(COALESCE(StorePageJson, JSON_OBJECT()), '$.mediaUrl', '/store/dash-and-crash-cover.jpg'),
                    UpdatedAtUtc = UTC_TIMESTAMP(6)
                WHERE Slug = 'dash-and-crash';
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE Games
                SET IconUrl = '/store/poker-party.svg',
                    BannerUrl = '/store/poker-party.svg',
                    ScreenshotsJson = JSON_ARRAY('/store/poker-party.svg'),
                    StorePageJson = JSON_REMOVE(StorePageJson, '$.mediaUrl')
                WHERE Slug = 'poker-party' AND StorePageJson IS NOT NULL;

                UPDATE Games
                SET IconUrl = NULL, BannerUrl = NULL, ScreenshotsJson = NULL,
                    StorePageJson = JSON_REMOVE(StorePageJson, '$.mediaUrl')
                WHERE Slug = 'dash-and-crash' AND StorePageJson IS NOT NULL;
                """);
        }
    }
}
