using System;
using EmsPortal.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmsPortal.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// An option list can be fed from Maconomy: where its values are read from, whose connection reads
    /// them, and what the last sync did. Every list starts as it was, maintained by hand.
    /// </summary>
    [DbContext(typeof(EmsPortalDbContext))]
    [Migration("20261127090000_AddOptionSetMaconomySource")]
    public partial class AddOptionSetMaconomySource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsMaconomyOption",
                table: "OptionSets",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "MaconomyContainer",
                table: "OptionSets",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaconomyValueField",
                table: "OptionSets",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaconomyTextField",
                table: "OptionSets",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaconomyRestriction",
                table: "OptionSets",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MaconomySourceTenantId",
                table: "OptionSets",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "MaconomyLastSyncedOnUtc",
                table: "OptionSets",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaconomyLastSyncResult",
                table: "OptionSets",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "IsMaconomyOption", table: "OptionSets");
            migrationBuilder.DropColumn(name: "MaconomyContainer", table: "OptionSets");
            migrationBuilder.DropColumn(name: "MaconomyValueField", table: "OptionSets");
            migrationBuilder.DropColumn(name: "MaconomyTextField", table: "OptionSets");
            migrationBuilder.DropColumn(name: "MaconomyRestriction", table: "OptionSets");
            migrationBuilder.DropColumn(name: "MaconomySourceTenantId", table: "OptionSets");
            migrationBuilder.DropColumn(name: "MaconomyLastSyncedOnUtc", table: "OptionSets");
            migrationBuilder.DropColumn(name: "MaconomyLastSyncResult", table: "OptionSets");
        }
    }
}
