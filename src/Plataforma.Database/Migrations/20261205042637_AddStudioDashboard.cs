using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddStudioDashboard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DiscountEndsAtUtc",
                table: "Games",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DiscountStartsAtUtc",
                table: "Games",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GamePriceChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    GameId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    PriceCents = table.Column<int>(type: "int", nullable: false),
                    DiscountPercent = table.Column<int>(type: "int", nullable: false),
                    DiscountStartsAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    DiscountEndsAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ChangedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GamePriceChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GamePriceChanges_AspNetUsers_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GamePriceChanges_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "StudioMembers",
                columns: table => new
                {
                    StudioId = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Role = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    AddedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudioMembers", x => new { x.StudioId, x.UserId });
                    table.ForeignKey(
                        name: "FK_StudioMembers_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StudioMembers_Studios_StudioId",
                        column: x => x.StudioId,
                        principalTable: "Studios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_GamePriceChanges_ChangedByUserId",
                table: "GamePriceChanges",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_GamePriceChanges_GameId_ChangedAtUtc",
                table: "GamePriceChanges",
                columns: new[] { "GameId", "ChangedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_StudioMembers_UserId",
                table: "StudioMembers",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GamePriceChanges");

            migrationBuilder.DropTable(
                name: "StudioMembers");

            migrationBuilder.DropColumn(
                name: "DiscountEndsAtUtc",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "DiscountStartsAtUtc",
                table: "Games");
        }
    }
}
