using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261225063426_AddReversalEntries : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ReversalEntry",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                DeletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                WritingSystem = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                ParentId = table.Column<Guid>(type: "TEXT", nullable: true),
                Order = table.Column<double>(type: "REAL", nullable: false),
                Form = table.Column<string>(type: "jsonb", nullable: false),
                PartOfSpeechId = table.Column<Guid>(type: "TEXT", nullable: true),
                SenseIds = table.Column<string>(type: "jsonb", nullable: false),
                SnapshotId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReversalEntry", x => x.Id);
                table.ForeignKey(
                    name: "FK_ReversalEntry_Snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "Snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ReversalEntry_SnapshotId",
            table: "ReversalEntry",
            column: "SnapshotId",
            unique: true);

        // Finds the entries of a sense. Dropping the ReversalEntry table drops the triggers with it, and so does a migration
        // for which EF rebuilds that table: such a migration has to create them again.
        // JSON has ids in lower case, the tables have them in upper case.
        migrationBuilder.Sql("""
            CREATE TABLE "ReversalEntrySense" (
                "SenseId" TEXT NOT NULL,
                "ReversalEntryId" TEXT NOT NULL,
                PRIMARY KEY ("SenseId", "ReversalEntryId")
            ) WITHOUT ROWID;
            """);
        migrationBuilder.Sql("""
            CREATE TRIGGER "ReversalEntry_Insert" AFTER INSERT ON "ReversalEntry"
            BEGIN
                INSERT INTO "ReversalEntrySense" SELECT DISTINCT upper(value), NEW."Id" FROM json_each(NEW."SenseIds");
            END;
            """);
        migrationBuilder.Sql("""
            CREATE TRIGGER "ReversalEntry_Update" AFTER UPDATE ON "ReversalEntry" WHEN OLD."SenseIds" <> NEW."SenseIds"
            BEGIN
                DELETE FROM "ReversalEntrySense" WHERE "ReversalEntryId" = OLD."Id" AND "SenseId" IN (SELECT upper(value) FROM json_each(OLD."SenseIds"));
                INSERT INTO "ReversalEntrySense" SELECT DISTINCT upper(value), NEW."Id" FROM json_each(NEW."SenseIds");
            END;
            """);
        migrationBuilder.Sql("""
            CREATE TRIGGER "ReversalEntry_Delete" AFTER DELETE ON "ReversalEntry"
            BEGIN
                DELETE FROM "ReversalEntrySense" WHERE "ReversalEntryId" = OLD."Id" AND "SenseId" IN (SELECT upper(value) FROM json_each(OLD."SenseIds"));
            END;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ReversalEntry");

        migrationBuilder.DropTable(
            name: "ReversalEntrySense");
    }
}
