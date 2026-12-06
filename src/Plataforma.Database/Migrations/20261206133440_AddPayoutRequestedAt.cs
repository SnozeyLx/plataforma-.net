using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddPayoutRequestedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PayoutRequestedAtUtc",
                table: "WalletWithdrawals",
                type: "datetime(6)",
                nullable: true);

            // Withdrawals already in Processing were sent to Woovi by the previous version, which did not record it.
            migrationBuilder.Sql(
                "UPDATE `WalletWithdrawals` SET `PayoutRequestedAtUtc` = `UpdatedAtUtc` WHERE `Status` = 'Processing';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PayoutRequestedAtUtc",
                table: "WalletWithdrawals");
        }
    }
}
