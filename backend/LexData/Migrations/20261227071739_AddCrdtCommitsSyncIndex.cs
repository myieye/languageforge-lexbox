using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexData.Migrations;

/// <inheritdoc />
public partial class AddCrdtCommitsSyncIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        //Uploads wait during the build. To avoid that, the index can be built CONCURRENTLY by hand before the deployment
        migrationBuilder.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT FROM pg_index WHERE indexrelid = to_regclass('"IX_CrdtCommits_Sync"') AND NOT indisvalid) THEN
                    RAISE EXCEPTION 'IX_CrdtCommits_Sync is invalid: its build was interrupted or is still running. Wait for it, or drop the index.';
                END IF;
            END $$;
            """);
        //Dropping an index waits for running downloads, and all other syncs wait behind it. Rather fail and try again
        migrationBuilder.Sql("SET LOCAL lock_timeout = '10s';");
        migrationBuilder.Sql("""
            CREATE INDEX IF NOT EXISTS "IX_CrdtCommits_Sync"
                ON "CrdtCommits" ("ProjectId", "ClientId", "HybridDateTime_DateTime", "HybridDateTime_Counter", "Id");
            """);
        //the new index also starts with ProjectId
        migrationBuilder.DropIndex(
            name: "IX_CrdtCommits_ProjectId",
            table: "CrdtCommits");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_CrdtCommits_ProjectId",
            table: "CrdtCommits",
            column: "ProjectId");

        migrationBuilder.DropIndex(
            name: "IX_CrdtCommits_Sync",
            table: "CrdtCommits");
    }
}
