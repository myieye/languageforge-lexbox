using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261223181313_ProjectedForeignKeysNoAction : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // EF would rebuild these tables in several transactions, and an interrupted run leaves a project that can't open.
        // The delete action is only part of the CREATE TABLE text, so it's edited in place, in the migration's one
        // transaction: https://sqlite.org/lang_altertable.html#otheralter
        // SET NULL stays on the SnapshotId keys. Our v1 test database has the delete action in lowercase.
        // Creating a table bumps schema_version, so other open connections reload the schema.
        migrationBuilder.Sql("""
            PRAGMA writable_schema = ON;
            UPDATE sqlite_schema
            SET sql = replace(replace(replace(sql,
                ' ON DELETE CASCADE', ''),
                'on delete cascade', ''),
                'REFERENCES "PartOfSpeech" ("Id") ON DELETE SET NULL', 'REFERENCES "PartOfSpeech" ("Id")')
            WHERE type = 'table' AND name IN ('ComplexFormComponents', 'ExampleSentence', 'Sense', 'UserComment');
            PRAGMA writable_schema = RESET;
            CREATE TABLE "__BumpSchemaVersion" ("Id" INTEGER);
            DROP TABLE "__BumpSchemaVersion";
            """);

        // Some projects already have wrong rows in these tables. Either the cascades deleted rows whose snapshots are
        // still there, or a row has no SnapshotId: Harmony always sets it, so its snapshot was replaced without the row.
        // For those, forget the applied model versions, so DataModel.ReconcileModelVersions, which runs right after the
        // migrations, rebuilds everything from the commits.
        migrationBuilder.Sql("""
            WITH "Rows" AS (
                SELECT "Id", "SnapshotId" FROM "ComplexFormComponents"
                UNION ALL SELECT "Id", "SnapshotId" FROM "ExampleSentence"
                UNION ALL SELECT "Id", "SnapshotId" FROM "Sense"
            ), "Latest" AS (
                SELECT s."EntityId", s."EntityIsDeleted",
                    row_number() OVER (PARTITION BY s."EntityId" ORDER BY c."DateTime" DESC, c."Counter" DESC, c."Id" DESC) AS "Rank"
                FROM "Snapshots" s JOIN "Commits" c ON c."Id" = s."CommitId"
                WHERE s."TypeName" IN ('ComplexFormComponent', 'ExampleSentence', 'Sense')
            )
            DELETE FROM "LocalState"
            WHERE "Key" = 'harmony:modelVersions' AND (
                EXISTS (SELECT 1 FROM "Rows" WHERE "SnapshotId" IS NULL)
                OR EXISTS (
                    SELECT 1 FROM "Latest"
                    WHERE "Rank" = 1 AND NOT "EntityIsDeleted" AND "EntityId" NOT IN (SELECT "Id" FROM "Rows")));
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ComplexFormComponents_Entry_ComplexFormEntryId",
            table: "ComplexFormComponents");

        migrationBuilder.DropForeignKey(
            name: "FK_ComplexFormComponents_Entry_ComponentEntryId",
            table: "ComplexFormComponents");

        migrationBuilder.DropForeignKey(
            name: "FK_ComplexFormComponents_Sense_ComponentSenseId",
            table: "ComplexFormComponents");

        migrationBuilder.DropForeignKey(
            name: "FK_ExampleSentence_Sense_SenseId",
            table: "ExampleSentence");

        migrationBuilder.DropForeignKey(
            name: "FK_Sense_Entry_EntryId",
            table: "Sense");

        migrationBuilder.DropForeignKey(
            name: "FK_Sense_PartOfSpeech_PartOfSpeechId",
            table: "Sense");

        migrationBuilder.DropForeignKey(
            name: "FK_UserComment_CommentThread_CommentThreadId",
            table: "UserComment");

        migrationBuilder.AddForeignKey(
            name: "FK_ComplexFormComponents_Entry_ComplexFormEntryId",
            table: "ComplexFormComponents",
            column: "ComplexFormEntryId",
            principalTable: "Entry",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ComplexFormComponents_Entry_ComponentEntryId",
            table: "ComplexFormComponents",
            column: "ComponentEntryId",
            principalTable: "Entry",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ComplexFormComponents_Sense_ComponentSenseId",
            table: "ComplexFormComponents",
            column: "ComponentSenseId",
            principalTable: "Sense",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ExampleSentence_Sense_SenseId",
            table: "ExampleSentence",
            column: "SenseId",
            principalTable: "Sense",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_Sense_Entry_EntryId",
            table: "Sense",
            column: "EntryId",
            principalTable: "Entry",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_Sense_PartOfSpeech_PartOfSpeechId",
            table: "Sense",
            column: "PartOfSpeechId",
            principalTable: "PartOfSpeech",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_UserComment_CommentThread_CommentThreadId",
            table: "UserComment",
            column: "CommentThreadId",
            principalTable: "CommentThread",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }
}
