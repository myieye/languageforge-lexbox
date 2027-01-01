using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20270101050000_AddRowsOfEntrySearchTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // A full-text table can't have an index, so this says in which of its rows each entry is, see EntrySearchService
        migrationBuilder.Sql("""
            CREATE TABLE EntrySearchRow (EntryId TEXT NOT NULL PRIMARY KEY, RowId INTEGER NOT NULL) WITHOUT ROWID;
            INSERT OR REPLACE INTO EntrySearchRow SELECT Id, rowid FROM EntrySearchRecord WHERE Id IS NOT NULL;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE EntrySearchRow;");
    }
}
