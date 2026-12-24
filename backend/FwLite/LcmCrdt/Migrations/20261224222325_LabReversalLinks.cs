using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261224222325_LabReversalLinks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ReversalLinks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                DeletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                ReversalEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                SenseId = table.Column<Guid>(type: "TEXT", nullable: false),
                Order = table.Column<double>(type: "REAL", nullable: false),
                SnapshotId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReversalLinks", x => x.Id);
                table.ForeignKey(
                    name: "FK_ReversalLinks_ReversalEntries_ReversalEntryId",
                    column: x => x.ReversalEntryId,
                    principalTable: "ReversalEntries",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_ReversalLinks_Sense_SenseId",
                    column: x => x.SenseId,
                    principalTable: "Sense",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_ReversalLinks_Snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "Snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ReversalLinks_ReversalEntryId_SenseId",
            table: "ReversalLinks",
            columns: new[] { "ReversalEntryId", "SenseId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ReversalLinks_SenseId",
            table: "ReversalLinks",
            column: "SenseId");

        migrationBuilder.CreateIndex(
            name: "IX_ReversalLinks_SnapshotId",
            table: "ReversalLinks",
            column: "SnapshotId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ReversalLinks");
    }
}
