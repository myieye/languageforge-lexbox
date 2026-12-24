using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261224181130_LabAnnotations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Annotation",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                DeletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                SubjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                SubjectType = table.Column<int>(type: "INTEGER", nullable: false),
                Kind = table.Column<string>(type: "TEXT", nullable: false),
                Key = table.Column<string>(type: "TEXT", nullable: true),
                Text = table.Column<string>(type: "jsonb", nullable: false),
                Value = table.Column<string>(type: "TEXT", nullable: true),
                MediaUri = table.Column<string>(type: "TEXT", nullable: true),
                AuthorId = table.Column<string>(type: "TEXT", nullable: true),
                DeleteWithSubject = table.Column<bool>(type: "INTEGER", nullable: false),
                SnapshotId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Annotation", x => x.Id);
                table.ForeignKey(
                    name: "FK_Annotation_Snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "Snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Annotation_Kind_Value",
            table: "Annotation",
            columns: new[] { "Kind", "Value" });

        migrationBuilder.CreateIndex(
            name: "IX_Annotation_SnapshotId",
            table: "Annotation",
            column: "SnapshotId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Annotation_SubjectId_Kind",
            table: "Annotation",
            columns: new[] { "SubjectId", "Kind" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Annotation");
    }
}
