using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plataforma.Database.Migrations
{
    /// <summary>
    /// Gives the studio owner's account one copy of every Poker Party item of any kind (characters, victories, outfits),
    /// including the ones created after <see cref="GrantPokerPartyItemsToOwner"/> ran. Skips items the account already has,
    /// so it is safe to run again. Data only. Down removes only the copies granted here.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261207130000_GrantAllPokerPartyItemsToOwner")]
    public partial class GrantAllPokerPartyItemsToOwner : Migration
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
                JOIN GameItems i ON i.Kind IN ('Character', 'Victory', 'Outfit')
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
                JOIN GameItems i ON i.Id = x.ItemId AND i.Kind = 'Outfit'
                JOIN Games g ON g.Id = i.GameId AND g.Slug = 'poker-party'
                WHERE u.NormalizedEmail = '{OwnerNormalizedEmail}' AND x.AcquisitionType = 'Grant' AND x.Status = 'Owned';
                DELETE x FROM UserInventoryItems x
                JOIN AspNetUsers u ON u.Id = x.UserId
                JOIN GameItems i ON i.Id = x.ItemId AND i.Slug = 'poker-party-vitoria-dance'
                WHERE u.NormalizedEmail = '{OwnerNormalizedEmail}' AND x.AcquisitionType = 'Grant' AND x.Status = 'Owned';
                """);
        }
    }
}
