using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20270101020633_AddIndexOfIdToEntrySearchTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // A full-text table can't have an index, but the table where SQLite keeps its columns can. c11 is Id, its last column.
        // A migration that makes EntrySearchRecord again has to make this again too.
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS IX_EntrySearchRecord_Id ON EntrySearchRecord_content(c11);");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX IF EXISTS IX_EntrySearchRecord_Id;");
    }
}
