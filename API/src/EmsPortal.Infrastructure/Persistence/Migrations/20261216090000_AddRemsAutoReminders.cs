using System;
using EmsPortal.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmsPortal.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The automatic COP form reminders: when each was sent or skipped, and whether the request gets them at all.
    /// Off for every form already sent.
    /// </summary>
    [DbContext(typeof(EmsPortalDbContext))]
    [Migration("20261216090000_AddRemsAutoReminders")]
    public partial class AddRemsAutoReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsAutoReminderOn", table: "REMS", type: "bit", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<DateTime>(
                name: "FirstAutoReminderHandledOnUtc", table: "REMS", type: "datetime2", nullable: true);
            migrationBuilder.AddColumn<DateTime>(
                name: "SecondAutoReminderHandledOnUtc", table: "REMS", type: "datetime2", nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "IsAutoReminderOn", table: "REMS");
            migrationBuilder.DropColumn(name: "FirstAutoReminderHandledOnUtc", table: "REMS");
            migrationBuilder.DropColumn(name: "SecondAutoReminderHandledOnUtc", table: "REMS");
        }
    }
}
