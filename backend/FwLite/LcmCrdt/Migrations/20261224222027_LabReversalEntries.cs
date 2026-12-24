using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261224222027_LabReversalEntries : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ReversalEntries",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                DeletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                WritingSystem = table.Column<string>(type: "TEXT", nullable: false),
                ParentId = table.Column<Guid>(type: "TEXT", nullable: true),
                Order = table.Column<double>(type: "REAL", nullable: false),
                Form = table.Column<string>(type: "jsonb", nullable: false),
                PartOfSpeechId = table.Column<Guid>(type: "TEXT", nullable: true),
                SenseIds = table.Column<string>(type: "jsonb", nullable: false),
                KeepsDeletedSenses = table.Column<bool>(type: "INTEGER", nullable: false),
                SnapshotId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReversalEntries", x => x.Id);
                table.ForeignKey(
                    name: "FK_ReversalEntries_ReversalEntries_ParentId",
                    column: x => x.ParentId,
                    principalTable: "ReversalEntries",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_ReversalEntries_Snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "Snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ReversalEntries_ParentId",
            table: "ReversalEntries",
            column: "ParentId");

        migrationBuilder.CreateIndex(
            name: "IX_ReversalEntries_SnapshotId",
            table: "ReversalEntries",
            column: "SnapshotId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ReversalEntries");
    }
}
