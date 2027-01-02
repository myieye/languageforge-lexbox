using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261229205248_AddReviewMark : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ReviewMark",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                DeletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                EntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                Seen = table.Column<string>(type: "jsonb", nullable: true),
                CommitId = table.Column<Guid>(type: "TEXT", nullable: false),
                ReviewedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                AuthorId = table.Column<string>(type: "TEXT", nullable: true),
                AuthorName = table.Column<string>(type: "TEXT", nullable: true),
                SnapshotId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReviewMark", x => x.Id);
                table.ForeignKey(
                    name: "FK_ReviewMark_Snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "Snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Snapshots_TypeName",
            table: "Snapshots",
            column: "TypeName",
            filter: "EntityIsDeleted");

        migrationBuilder.CreateIndex(
            name: "IX_ChangeEntities_EntityId",
            table: "ChangeEntities",
            column: "EntityId");

        // not in the model, because EF has no index on an expression. ReviewQueries needs exactly this expression
        migrationBuilder.Sql("""CREATE INDEX "IX_ChangeEntities_Type" ON "ChangeEntities" (json_extract("Change", '$."$type"'))""");

        migrationBuilder.CreateIndex(
            name: "IX_ReviewMark_EntryId",
            table: "ReviewMark",
            column: "EntryId");

        migrationBuilder.CreateIndex(
            name: "IX_ReviewMark_SnapshotId",
            table: "ReviewMark",
            column: "SnapshotId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ReviewMark");

        migrationBuilder.DropIndex(
            name: "IX_Snapshots_TypeName",
            table: "Snapshots");

        migrationBuilder.DropIndex(
            name: "IX_ChangeEntities_Type",
            table: "ChangeEntities");

        migrationBuilder.DropIndex(
            name: "IX_ChangeEntities_EntityId",
            table: "ChangeEntities");
    }
}
