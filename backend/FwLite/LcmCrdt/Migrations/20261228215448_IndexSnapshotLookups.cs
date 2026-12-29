using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261228215448_IndexSnapshotLookups : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_Snapshots_TypeName_EntityId_References",
            table: "Snapshots",
            columns: new[] { "TypeName", "EntityId", "References" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Snapshots_TypeName_EntityId_References",
            table: "Snapshots");
    }
}
