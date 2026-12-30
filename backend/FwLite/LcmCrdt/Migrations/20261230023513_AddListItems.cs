using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261230023513_AddListItems : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ListItem",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                ListId = table.Column<Guid>(type: "TEXT", nullable: false),
                ParentId = table.Column<Guid>(type: "TEXT", nullable: true),
                Name = table.Column<string>(type: "jsonb", nullable: false),
                Abbreviation = table.Column<string>(type: "jsonb", nullable: false),
                DeletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                SnapshotId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ListItem", x => x.Id);
                table.ForeignKey(
                    name: "FK_ListItem_Snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "Snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ListItem_SnapshotId",
            table: "ListItem",
            column: "SnapshotId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ListItem");
    }
}
