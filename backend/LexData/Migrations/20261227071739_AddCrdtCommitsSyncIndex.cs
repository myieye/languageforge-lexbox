using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexData.Migrations;

/// <summary>
/// Written by hand: a normal index build blocks uploads until it's done, so the indexes are built and dropped CONCURRENTLY.
/// That can't happen in a transaction, so a migration that stops halfway leaves its work behind, and each step has to be repeatable.
/// </summary>
public partial class AddCrdtCommitsSyncIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        WaitForOtherIndexBuilds(migrationBuilder);
        //an interrupted build leaves an invalid index, which slows down uploads and is never used
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS "IX_CrdtCommits_Sync";""", suppressTransaction: true);
        migrationBuilder.Sql("""
            CREATE INDEX CONCURRENTLY "IX_CrdtCommits_Sync"
                ON "CrdtCommits" ("ProjectId", "ClientId", "HybridDateTime_DateTime", "HybridDateTime_Counter", "Id");
            """, suppressTransaction: true);
        //the new index also starts with ProjectId
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS "IX_CrdtCommits_ProjectId";""", suppressTransaction: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        WaitForOtherIndexBuilds(migrationBuilder);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS "IX_CrdtCommits_ProjectId";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_CrdtCommits_ProjectId" ON "CrdtCommits" ("ProjectId");""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS "IX_CrdtCommits_Sync";""", suppressTransaction: true);
    }

    //Postgres goes on with a build after the pod that started it was killed. LOCK TABLE waits for that without holding a snapshot,
    //DROP INDEX would hold one, and the build waits for those: a deadlock.
    private static void WaitForOtherIndexBuilds(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""LOCK TABLE "CrdtCommits" IN SHARE UPDATE EXCLUSIVE MODE;""");
    }
}
