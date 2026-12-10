using EmsPortal.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmsPortal.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The CSE moves from the request to the client: one per client, read by every request for them.
    /// Each client takes the CSE of their most recent request that named one, and that request stays the
    /// one that may change it.
    /// </summary>
    [DbContext(typeof(EmsPortalDbContext))]
    [Migration("20261210090000_MoveCseToClient")]
    public partial class MoveCseToClient : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CSEId",
                table: "Client",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CSESetByRemsId",
                table: "Client",
                type: "uniqueidentifier",
                nullable: true);

            // A live request's CSE is taken before a deleted one's. In EXEC, so a scripted deploy compiles it after the columns exist.
            migrationBuilder.Sql(@"
EXEC(N'
UPDATE c
SET c.CSEId = latest.CSEId, c.CSESetByRemsId = latest.Id
FROM [Client] c
CROSS APPLY (
    SELECT TOP 1 r.CSEId, r.Id
    FROM [REMS] r
    WHERE r.ClientId = c.Id AND r.CSEId IS NOT NULL
    ORDER BY r.Deleted, r.CreatedOnUtc DESC
) latest;');");

            migrationBuilder.CreateIndex(name: "IX_Client_CSEId", table: "Client", column: "CSEId");
            migrationBuilder.CreateIndex(name: "IX_Client_CSESetByRemsId", table: "Client", column: "CSESetByRemsId");
            migrationBuilder.AddForeignKey(
                name: "FK_Client_Users_CSEId",
                table: "Client",
                column: "CSEId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(
                name: "FK_Client_REMS_CSESetByRemsId",
                table: "Client",
                column: "CSESetByRemsId",
                principalTable: "REMS",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Databases built by script and by migration disagree on what sits on the old column: whatever does, goes.
            migrationBuilder.Sql(@"
DECLARE @dropCse nvarchar(max) = N'';
SELECT @dropCse += N'ALTER TABLE [REMS] DROP CONSTRAINT ' + QUOTENAME(fk.name) + N';'
FROM sys.foreign_keys fk
JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
JOIN sys.columns c ON c.object_id = fkc.parent_object_id AND c.column_id = fkc.parent_column_id
WHERE fk.parent_object_id = OBJECT_ID(N'[REMS]') AND c.name = N'CSEId';
SELECT @dropCse += N'DROP INDEX ' + QUOTENAME(i.name) + N' ON [REMS];'
FROM sys.indexes i
JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE i.object_id = OBJECT_ID(N'[REMS]') AND c.name = N'CSEId';
EXEC sp_executesql @dropCse;");
            migrationBuilder.DropColumn(name: "CSEId", table: "REMS");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CSEId",
                table: "REMS",
                type: "uniqueidentifier",
                nullable: true);

            // Every request gets its client's CSE: which request once had which is not kept.
            migrationBuilder.Sql(@"
EXEC(N'
UPDATE r
SET r.CSEId = c.CSEId
FROM [REMS] r
JOIN [Client] c ON c.Id = r.ClientId;');");

            migrationBuilder.CreateIndex(name: "IX_REMS_CSEId", table: "REMS", column: "CSEId");
            migrationBuilder.AddForeignKey(
                name: "FK_REMS_Users_CSEId",
                table: "REMS",
                column: "CSEId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.DropForeignKey(name: "FK_Client_REMS_CSESetByRemsId", table: "Client");
            migrationBuilder.DropForeignKey(name: "FK_Client_Users_CSEId", table: "Client");
            migrationBuilder.DropIndex(name: "IX_Client_CSESetByRemsId", table: "Client");
            migrationBuilder.DropIndex(name: "IX_Client_CSEId", table: "Client");
            migrationBuilder.DropColumn(name: "CSESetByRemsId", table: "Client");
            migrationBuilder.DropColumn(name: "CSEId", table: "Client");
        }
    }
}
