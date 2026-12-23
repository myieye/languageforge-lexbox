using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261223181932_ProjectedForeignKeysNoAction : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // EF's DropForeignKey/AddForeignKey rebuilds the tables in three transactions; an app killed in between leaves
        // ef_temp_ tables behind, and then the migration fails on every later open. An ON DELETE action isn't stored in
        // the rows, so this edits the CREATE TABLE text instead, in one transaction
        // (second procedure in https://sqlite.org/lang_altertable.html#otheralter).
        // Every CASCADE in these tables is a key between projected tables. Some databases have it in lowercase.
        // Creating and dropping __IntegrityCheck raises schema_version, so other open connections reload the schema. Its
        // CHECK rolls the migration back if the edit changed the result; older problems don't block the project.
        const string integrityCheck = """
            SELECT group_concat(result.integrity_check)
            FROM sqlite_schema AS tbl JOIN pragma_integrity_check(tbl.name) AS result
            WHERE tbl.type = 'table' AND tbl.name IN ('ComplexFormComponents', 'ExampleSentence', 'Sense', 'UserComment')
            """;
        migrationBuilder.Sql($"""
            CREATE TABLE "__IntegrityCheck" ("Before" TEXT, "After" TEXT CHECK ("After" IS "Before"));
            INSERT INTO "__IntegrityCheck" SELECT result, result FROM (SELECT ({integrityCheck}) AS result);
            PRAGMA writable_schema = ON;
            UPDATE sqlite_schema
            SET sql = replace(replace(sql, ' ON DELETE CASCADE', ''), 'on delete cascade', '')
            WHERE type = 'table' AND name IN ('ComplexFormComponents', 'ExampleSentence', 'Sense', 'UserComment');
            PRAGMA writable_schema = RESET;
            UPDATE "__IntegrityCheck" SET "After" = ({integrityCheck});
            DROP TABLE "__IntegrityCheck";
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
            name: "FK_UserComment_CommentThread_CommentThreadId",
            table: "UserComment",
            column: "CommentThreadId",
            principalTable: "CommentThread",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }
}
