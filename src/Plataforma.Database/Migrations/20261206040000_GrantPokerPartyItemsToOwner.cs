using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <summary>
    /// Gives the studio owner's account one copy of every Poker Party character and victory item, for testing.
    /// Runs after the items are created and skips items the account already has, so it is safe to run again.
    /// Data only. Down removes only these granted copies.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261206040000_GrantPokerPartyItemsToOwner")]
    public partial class GrantPokerPartyItemsToOwner : Migration
    {
        private const string OwnerNormalizedEmail = "RICHARD_RD20@HOTMAIL.COM";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                INSERT INTO UserInventoryItems (Id, UserId, ItemId, Status, ChipSessionId, AcquisitionType, AcquiredPriceCents, AcquiredAtUtc)
                SELECT UUID(), u.Id, i.Id, 'Owned', NULL, 'Grant', 0, UTC_TIMESTAMP(6)
                FROM AspNetUsers u
                JOIN GameItems i ON i.Kind IN ('Character', 'Victory')
                JOIN Games g ON g.Id = i.GameId AND g.Slug = 'poker-party'
                WHERE u.NormalizedEmail = '{OwnerNormalizedEmail}'
                  AND NOT EXISTS (SELECT 1 FROM UserInventoryItems x WHERE x.UserId = u.Id AND x.ItemId = i.Id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                DELETE x FROM UserInventoryItems x
                JOIN AspNetUsers u ON u.Id = x.UserId
                JOIN GameItems i ON i.Id = x.ItemId AND i.Kind IN ('Character', 'Victory')
                JOIN Games g ON g.Id = i.GameId AND g.Slug = 'poker-party'
                WHERE u.NormalizedEmail = '{OwnerNormalizedEmail}' AND x.AcquisitionType = 'Grant' AND x.Status = 'Owned';
                """);
        }
    }
}
