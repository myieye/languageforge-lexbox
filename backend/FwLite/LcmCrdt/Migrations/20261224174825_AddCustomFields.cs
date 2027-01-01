using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261224174825_AddCustomFields : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "CustomFields",
            table: "Sense",
            type: "jsonb",
            nullable: false,
            defaultValueSql: "'{}'");

        migrationBuilder.AddColumn<string>(
            name: "CustomFields",
            table: "ExampleSentence",
            type: "jsonb",
            nullable: false,
            defaultValueSql: "'{}'");

        migrationBuilder.AddColumn<string>(
            name: "CustomFields",
            table: "Entry",
            type: "jsonb",
            nullable: false,
            defaultValueSql: "'{}'");

        migrationBuilder.CreateTable(
            name: "CustomFieldDefinition",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                DeletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                Class = table.Column<string>(type: "TEXT", nullable: false),
                Type = table.Column<string>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                Label = table.Column<string>(type: "TEXT", nullable: false),
                Help = table.Column<string>(type: "TEXT", nullable: true),
                WsSelector = table.Column<int>(type: "INTEGER", nullable: false),
                ValuesAreSynced = table.Column<bool>(type: "INTEGER", nullable: false),
                SnapshotId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CustomFieldDefinition", x => x.Id);
                table.ForeignKey(
                    name: "FK_CustomFieldDefinition_Snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "Snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CustomFieldDefinition_SnapshotId",
            table: "CustomFieldDefinition",
            column: "SnapshotId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CustomFieldDefinition");

        migrationBuilder.DropColumn(
            name: "CustomFields",
            table: "Sense");

        migrationBuilder.DropColumn(
            name: "CustomFields",
            table: "ExampleSentence");

        migrationBuilder.DropColumn(
            name: "CustomFields",
            table: "Entry");
    }
}
