using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261223221828_AddExamplesToEntrySearchTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // FTS5 tables can't ALTER ADD COLUMN, so the table is recreated empty;
        // EntrySearchService.RegenerateIfMissing refills it before the project finishes opening.
        // Definition/Example/Translation and the folded columns weigh 0: they only decide whether an entry matches, so core results rank the same with or without them
        migrationBuilder.Sql(@"
            DROP TABLE EntrySearchRecord;
            CREATE VIRTUAL TABLE EntrySearchRecord USING fts5(Headword, LexemeForm, CitationForm, Definition, Gloss, Example, Translation, FoldedCore, FoldedExtra, Id UNINDEXED, tokenize=""trigram remove_diacritics 1"");
            INSERT INTO EntrySearchRecord(EntrySearchRecord, rank) VALUES('rank', 'bm25(5, 3, 4, 0, 2, 0, 0, 0, 0)');
        ");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
            DROP TABLE EntrySearchRecord;
            CREATE VIRTUAL TABLE EntrySearchRecord USING fts5(Headword, LexemeForm, CitationForm, Definition, Gloss, Id UNINDEXED, tokenize=""trigram remove_diacritics 1"");
            INSERT INTO EntrySearchRecord(EntrySearchRecord, rank) VALUES('rank', 'bm25(5, 3, 4, 1, 2)');
        ");
    }
}
