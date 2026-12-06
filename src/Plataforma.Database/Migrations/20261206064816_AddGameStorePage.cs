using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddGameStorePage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "StorePageJson",
                table: "Games",
                type: "json",
                nullable: true);

            // Página editorial ("Sobre o jogo") dos jogos já publicados.
            SeedStorePage(migrationBuilder, "dash-and-crash", new
            {
                headline = "Bata. Derrape. Sobreviva.",
                mediaLabel = "GIF · drift na rampa",
                modes = new[]
                {
                    new { icon = "🏁", title = "Corrida rápida", text = "3 min, até 8 pilotos, matchmaking automático." },
                    new { icon = "🤝", title = "Coop da equipe", text = "2×2 com amigos e pontos somados." },
                    new { icon = "💥", title = "Arena de batidas", text = "Último carro inteiro vence." },
                },
                highlights = new[]
                {
                    "Física exagerada: cada colisão é diferente.",
                    "Conquistas sincronizadas entre Navegador e PC.",
                    "Carros e pinturas no Mercado da Carteira.",
                    "Progresso na nuvem: comece no navegador e continue no PC.",
                },
                tags = new[] { "Corrida", "Arcade", "PvP", "Coop", "Física", "Casual" },
                ageRating = "L · Livre",
                languages = "Português",
                players = "1–8 · Online",
            });
            SeedStorePage(migrationBuilder, "poker-party", new
            {
                headline = "Blefe, aposte e comemore.",
                mediaLabel = "Mesa ao vivo com amigos",
                modes = new[]
                {
                    new { icon = "🃏", title = "Poker com amigos", text = "Texas Hold'em em mesas privadas ou públicas." },
                    new { icon = "🪙", title = "Mesas de fichas", text = "Buy-in, apostas por ficha e torneios." },
                    new { icon = "🎉", title = "Salão do clube", text = "Ande pelo salão, escolha a cadeira e comemore a vitória." },
                },
                highlights = new[]
                {
                    "Personagens e animações de vitória exclusivas.",
                    "Fichas e itens no Mercado da Carteira.",
                    "Jogue no navegador ou no PC com a mesma conta.",
                    "Chat e convites para a mesa dos amigos.",
                },
                tags = new[] { "Cartas", "Poker", "Social", "Multijogador" },
                ageRating = "12 · Simulação de apostas",
                languages = "Português",
                players = "2–8 · Online",
            });
        }

        private static void SeedStorePage(MigrationBuilder migrationBuilder, string slug, object page)
        {
            var json = JsonSerializer.Serialize(page, new JsonSerializerOptions
            {
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }).Replace("\\", "\\\\").Replace("'", "''");
            migrationBuilder.Sql($"UPDATE Games SET StorePageJson = '{json}' WHERE Slug = '{slug}' AND StorePageJson IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StorePageJson",
                table: "Games");
        }
    }
}
