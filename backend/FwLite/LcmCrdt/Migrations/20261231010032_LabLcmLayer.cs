using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261231010032_LabLcmLayer : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Details",
            table: "Entry",
            type: "jsonb",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Allomorph",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                SnapshotId = table.Column<Guid>(type: "TEXT", nullable: true),
                ClassName = table.Column<string>(type: "TEXT", nullable: false),
                OwnerId = table.Column<Guid>(type: "TEXT", nullable: true),
                OwnerField = table.Column<string>(type: "TEXT", nullable: true),
                OwnerKind = table.Column<int>(type: "INTEGER", nullable: false),
                OwnerOrder = table.Column<double>(type: "REAL", nullable: false),
                Details = table.Column<string>(type: "jsonb", nullable: true),
                DeletedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Allomorph", x => x.Id);
                table.ForeignKey(
                    name: "FK_Allomorph_Snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "Snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "EntryReference",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                SnapshotId = table.Column<Guid>(type: "TEXT", nullable: true),
                ClassName = table.Column<string>(type: "TEXT", nullable: false),
                OwnerId = table.Column<Guid>(type: "TEXT", nullable: true),
                OwnerField = table.Column<string>(type: "TEXT", nullable: true),
                OwnerKind = table.Column<int>(type: "INTEGER", nullable: false),
                OwnerOrder = table.Column<double>(type: "REAL", nullable: false),
                Details = table.Column<string>(type: "jsonb", nullable: true),
                DeletedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EntryReference", x => x.Id);
                table.ForeignKey(
                    name: "FK_EntryReference_Snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "Snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "ReversalIndex",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                SnapshotId = table.Column<Guid>(type: "TEXT", nullable: true),
                ClassName = table.Column<string>(type: "TEXT", nullable: false),
                OwnerId = table.Column<Guid>(type: "TEXT", nullable: true),
                OwnerField = table.Column<string>(type: "TEXT", nullable: true),
                OwnerKind = table.Column<int>(type: "INTEGER", nullable: false),
                OwnerOrder = table.Column<double>(type: "REAL", nullable: false),
                Details = table.Column<string>(type: "jsonb", nullable: true),
                DeletedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReversalIndex", x => x.Id);
                table.ForeignKey(
                    name: "FK_ReversalIndex_Snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "Snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Allomorph_OwnerId",
            table: "Allomorph",
            column: "OwnerId");

        migrationBuilder.CreateIndex(
            name: "IX_Allomorph_SnapshotId",
            table: "Allomorph",
            column: "SnapshotId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EntryReference_OwnerId",
            table: "EntryReference",
            column: "OwnerId");

        migrationBuilder.CreateIndex(
            name: "IX_EntryReference_SnapshotId",
            table: "EntryReference",
            column: "SnapshotId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ReversalIndex_OwnerId",
            table: "ReversalIndex",
            column: "OwnerId");

        migrationBuilder.CreateIndex(
            name: "IX_ReversalIndex_SnapshotId",
            table: "ReversalIndex",
            column: "SnapshotId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Allomorph");

        migrationBuilder.DropTable(
            name: "EntryReference");

        migrationBuilder.DropTable(
            name: "ReversalIndex");

        migrationBuilder.DropColumn(
            name: "Details",
            table: "Entry");
    }
}
