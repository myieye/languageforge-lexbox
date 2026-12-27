using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexData.Migrations;

/// <summary>
/// Written by hand: a normal index build blocks uploads until it's done, so the indexes are built and dropped CONCURRENTLY.
/// That can't happen in a transaction, so a migration that stops halfway leaves its work behind, and has to be repeatable.
/// </summary>
public partial class AddCrdtCommitsSyncIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        //the new index also starts with ProjectId
        ReplaceIndex(migrationBuilder,
            oldIndex: "IX_CrdtCommits_ProjectId",
            newIndex: "IX_CrdtCommits_Sync",
            columns: """ "ProjectId", "ClientId", "HybridDateTime_DateTime", "HybridDateTime_Counter", "Id" """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ReplaceIndex(migrationBuilder,
            oldIndex: "IX_CrdtCommits_Sync",
            newIndex: "IX_CrdtCommits_ProjectId",
            columns: """ "ProjectId" """);
    }

    private static void ReplaceIndex(MigrationBuilder migrationBuilder, string oldIndex, string newIndex, string columns)
    {
        //Postgres goes on with a build after the pod that started it was killed. LOCK TABLE waits for that without holding a snapshot,
        //other statements would hold one, and the build waits for those: a deadlock.
        migrationBuilder.Sql("""LOCK TABLE "CrdtCommits" IN SHARE UPDATE EXCLUSIVE MODE;""");
        //An interrupted build leaves an invalid index: never used, but in the way. A finished one has to stay, it may be the only one left.
        //DROP INDEX CONCURRENTLY can't be conditional, but it can drop another name.
        migrationBuilder.Sql($"""
            DO $$ BEGIN
                IF EXISTS (SELECT FROM pg_index WHERE indexrelid = to_regclass('"{newIndex}"') AND NOT indisvalid) THEN
                    ALTER INDEX "{newIndex}" RENAME TO "{newIndex}_invalid";
                END IF;
            END $$;
            """);
        migrationBuilder.Sql($"""DROP INDEX CONCURRENTLY IF EXISTS "{newIndex}_invalid";""", suppressTransaction: true);
        migrationBuilder.Sql($"""CREATE INDEX CONCURRENTLY IF NOT EXISTS "{newIndex}" ON "CrdtCommits" ({columns.Trim()});""", suppressTransaction: true);
        migrationBuilder.Sql($"""DROP INDEX CONCURRENTLY IF EXISTS "{oldIndex}";""", suppressTransaction: true);
    }
}
