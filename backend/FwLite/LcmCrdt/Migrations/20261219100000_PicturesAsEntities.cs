using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261219100000_PicturesAsEntities : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The pictures in Sense.Pictures are not copied: model version 4 regenerates every snapshot, and replaying
        // history fills the new table (the legacy sense picture changes emit picture changes).
        migrationBuilder.DropColumn(
            name: "Pictures",
            table: "Sense");

        migrationBuilder.CreateTable(
            name: "Picture",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Order = table.Column<double>(type: "REAL", nullable: false),
                MediaUri = table.Column<string>(type: "TEXT", nullable: false),
                Caption = table.Column<string>(type: "jsonb", nullable: false),
                SenseId = table.Column<Guid>(type: "TEXT", nullable: false),
                DeletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                SnapshotId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Picture", x => x.Id);
                table.ForeignKey(
                    name: "FK_Picture_Sense_SenseId",
                    column: x => x.SenseId,
                    principalTable: "Sense",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Picture_Snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "Snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Picture_SenseId",
            table: "Picture",
            column: "SenseId");

        migrationBuilder.CreateIndex(
            name: "IX_Picture_SnapshotId",
            table: "Picture",
            column: "SnapshotId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Picture");

        migrationBuilder.AddColumn<string>(
            name: "Pictures",
            table: "Sense",
            type: "jsonb",
            nullable: false,
            defaultValueSql: "'[]'");
    }
}
