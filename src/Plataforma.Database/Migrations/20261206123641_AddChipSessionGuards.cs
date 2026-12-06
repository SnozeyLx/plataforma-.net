using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddChipSessionGuards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OpenUserId",
                table: "ChipTableSessions",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RequestId",
                table: "ChipTableSessions",
                type: "char(36)",
                nullable: true);

            // Mark the open session of each player (only the newest, should a player already have two: the sweeper
            // closes the other one normally) before the unique index makes "one open table per player" a rule.
            migrationBuilder.Sql(
                """
                UPDATE ChipTableSessions AS s
                JOIN (
                    SELECT UserId, MAX(OpenedAtUtc) AS LatestOpenedAtUtc
                    FROM ChipTableSessions
                    WHERE Status = 'Open'
                    GROUP BY UserId
                ) AS latest ON latest.UserId = s.UserId AND latest.LatestOpenedAtUtc = s.OpenedAtUtc
                SET s.OpenUserId = s.UserId
                WHERE s.Status = 'Open';
                """);

            migrationBuilder.CreateIndex(
                name: "IX_ChipTableSessions_OpenUserId",
                table: "ChipTableSessions",
                column: "OpenUserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChipTableSessions_RequestId",
                table: "ChipTableSessions",
                column: "RequestId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ChipTableSessions_OpenUserId",
                table: "ChipTableSessions");

            migrationBuilder.DropIndex(
                name: "IX_ChipTableSessions_RequestId",
                table: "ChipTableSessions");

            migrationBuilder.DropColumn(
                name: "OpenUserId",
                table: "ChipTableSessions");

            migrationBuilder.DropColumn(
                name: "RequestId",
                table: "ChipTableSessions");
        }
    }
}
