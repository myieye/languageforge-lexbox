using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261230211042_AddNotesToEntrySearchTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Recreated empty and refilled when the project opens, like in AddExamplesToEntrySearchTable
        migrationBuilder.Sql(@"
            DROP TABLE EntrySearchRecord;
            CREATE VIRTUAL TABLE EntrySearchRecord USING fts5(Headword, LexemeForm, CitationForm, Definition, Gloss, Example, Translation, Note, CustomFields, FoldedCore, FoldedExtra, Id UNINDEXED, tokenize=""trigram remove_diacritics 1"");
            INSERT INTO EntrySearchRecord(EntrySearchRecord, rank) VALUES('rank', 'bm25(5, 3, 4, 0, 2, 0, 0, 0, 0, 0, 0)');
        ");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
            DROP TABLE EntrySearchRecord;
            CREATE VIRTUAL TABLE EntrySearchRecord USING fts5(Headword, LexemeForm, CitationForm, Definition, Gloss, Example, Translation, CustomFields, FoldedCore, FoldedExtra, Id UNINDEXED, tokenize=""trigram remove_diacritics 1"");
            INSERT INTO EntrySearchRecord(EntrySearchRecord, rank) VALUES('rank', 'bm25(5, 3, 4, 0, 2, 0, 0, 0, 0, 0)');
        ");
    }
}
