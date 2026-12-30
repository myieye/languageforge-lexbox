using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261229211016_AddCustomFieldTargets : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DestinationClass",
            table: "CustomFieldDefinition",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ListId",
            table: "CustomFieldDefinition",
            type: "TEXT",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "DestinationClass",
            table: "CustomFieldDefinition");

        migrationBuilder.DropColumn(
            name: "ListId",
            table: "CustomFieldDefinition");
    }
}
