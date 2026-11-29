using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <inheritdoc />
    public partial class EnsureDashAndCrashFreePrice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE Games
                SET PriceCents = 0,
                    DiscountPercent = 0,
                    Status = 'Published',
                    UpdatedAtUtc = UTC_TIMESTAMP(6)
                WHERE Slug = 'dash-and-crash';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
