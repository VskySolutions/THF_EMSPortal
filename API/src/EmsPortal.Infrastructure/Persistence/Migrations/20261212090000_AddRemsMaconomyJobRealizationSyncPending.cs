using EmsPortal.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmsPortal.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// % Realization goes onto the Maconomy job after the create; the flag marks a job that still owes it.
    /// </summary>
    [DbContext(typeof(EmsPortalDbContext))]
    [Migration("20261212090000_AddRemsMaconomyJobRealizationSyncPending")]
    public partial class AddRemsMaconomyJobRealizationSyncPending : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsMaconomyJobRealizationSyncPending",
                table: "REMS",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsMaconomyJobRealizationSyncPending",
                table: "REMS");
        }
    }
}
