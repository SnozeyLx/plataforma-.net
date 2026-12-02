using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddItemSupplyAndMarketQuote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MarketPriceCents",
                table: "GameItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxSupply",
                table: "GameItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StoreSoldCount",
                table: "GameItems",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Copies already sold count against the edition; starter editions for the Dash & Crash items.
            migrationBuilder.Sql(
                """
                UPDATE GameItems i
                SET i.StoreSoldCount = (SELECT COUNT(*) FROM UserInventoryItems c WHERE c.ItemId = i.Id AND c.AcquisitionType = 'StorePurchase');

                UPDATE GameItems SET MaxSupply = 100 WHERE Slug = 'turbo-nitro-dourado' AND MaxSupply IS NULL;
                UPDATE GameItems SET MaxSupply = 200 WHERE Slug = 'lamina-do-alvorecer' AND MaxSupply IS NULL;
                UPDATE GameItems SET MaxSupply = 300 WHERE Slug = 'rastro-estelar' AND MaxSupply IS NULL;
                UPDATE GameItems SET MaxSupply = 500 WHERE Slug = 'modulo-pulse' AND MaxSupply IS NULL;
                UPDATE GameItems SET MaxSupply = GREATEST(MaxSupply, StoreSoldCount) WHERE MaxSupply IS NOT NULL;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_GameItems_StoreSoldWithinSupply",
                table: "GameItems",
                sql: "MaxSupply IS NULL OR StoreSoldCount <= MaxSupply");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_GameItems_StoreSoldWithinSupply",
                table: "GameItems");

            migrationBuilder.DropColumn(
                name: "MarketPriceCents",
                table: "GameItems");

            migrationBuilder.DropColumn(
                name: "MaxSupply",
                table: "GameItems");

            migrationBuilder.DropColumn(
                name: "StoreSoldCount",
                table: "GameItems");
        }
    }
}
