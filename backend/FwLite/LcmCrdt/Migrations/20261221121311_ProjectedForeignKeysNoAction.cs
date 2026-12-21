using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261221121311_ProjectedForeignKeysNoAction : Migration
{
    private static readonly (string Table, string Column, string PrincipalTable)[] ForeignKeys =
    [
        ("ComplexFormComponents", "ComplexFormEntryId", "Entry"),
        ("ComplexFormComponents", "ComponentEntryId", "Entry"),
        ("ComplexFormComponents", "ComponentSenseId", "Sense"),
        ("ExampleSentence", "SenseId", "Sense"),
        ("Sense", "EntryId", "Entry"),
        ("UserComment", "CommentThreadId", "CommentThread"),
    ];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // EF's DropForeignKey/AddForeignKey rebuilds each table on SQLite. An ON DELETE action isn't stored in the
        // rows, so editing the CREATE TABLE text is enough (https://sqlite.org/lang_altertable.html#otheralter).
        // Every CASCADE in these tables is one of ForeignKeys (the others are SET NULL). Older databases spell it in
        // lowercase over several lines, so the text is matched loosely.
        // The temp table bumps schema_version so other open connections reload the schema.
        migrationBuilder.Sql("""
            PRAGMA writable_schema = ON;
            UPDATE sqlite_schema
            SET sql = replace(replace(sql, ' ON DELETE CASCADE', ''), 'on delete cascade', '')
            WHERE type = 'table' AND name IN ('ComplexFormComponents', 'ExampleSentence', 'Sense', 'UserComment');
            PRAGMA writable_schema = RESET;
            CREATE TABLE "__BumpSchemaVersion" ("Id" INTEGER);
            DROP TABLE "__BumpSchemaVersion";
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var (table, column, principalTable) in ForeignKeys)
        {
            var name = $"FK_{table}_{principalTable}_{column}";
            migrationBuilder.DropForeignKey(name: name, table: table);
            migrationBuilder.AddForeignKey(
                name: name,
                table: table,
                column: column,
                principalTable: principalTable,
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
