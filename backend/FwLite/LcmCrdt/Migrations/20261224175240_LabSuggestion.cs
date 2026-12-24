using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261224175240_LabSuggestion : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "LabSuggestion",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                DeletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                EntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                BeforeJson = table.Column<string>(type: "TEXT", nullable: true),
                AfterJson = table.Column<string>(type: "TEXT", nullable: true),
                AuthorId = table.Column<string>(type: "TEXT", nullable: true),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                DecidedBy = table.Column<string>(type: "TEXT", nullable: true),
                SnapshotId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LabSuggestion", x => x.Id);
                table.ForeignKey(
                    name: "FK_LabSuggestion_Snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "Snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_LabSuggestion_EntryId",
            table: "LabSuggestion",
            column: "EntryId");

        migrationBuilder.CreateIndex(
            name: "IX_LabSuggestion_SnapshotId",
            table: "LabSuggestion",
            column: "SnapshotId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "LabSuggestion");
    }
}
