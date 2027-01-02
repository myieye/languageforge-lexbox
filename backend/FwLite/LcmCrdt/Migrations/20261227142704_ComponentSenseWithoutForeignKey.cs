using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LcmCrdt.Migrations;

/// <inheritdoc />
public partial class _20261227142704_ComponentSenseWithoutForeignKey : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Edited in place, for the reasons given in ProjectedForeignKeysNoAction. EF puts the key on one line, before the
        // one of SnapshotId. The other two replacements are for our v1 test database, which has it on its column.
        // Dropping the index bumps schema_version, so other open connections reload the schema.
        migrationBuilder.Sql("""
            PRAGMA writable_schema = ON;
            UPDATE sqlite_schema
            SET sql = replace(replace(replace(sql,
                'CONSTRAINT "FK_ComplexFormComponents_Sense_ComponentSenseId" FOREIGN KEY ("ComponentSenseId") REFERENCES "Sense" ("Id"),', ''),
                'constraint FK_ComplexFormComponents_Sense_ComponentSenseId', ''),
                'references Sense', '')
            WHERE type = 'table' AND name = 'ComplexFormComponents';
            PRAGMA writable_schema = RESET;
            """);

        migrationBuilder.DropIndex(
            name: "IX_ComplexFormComponents_ComponentSenseId",
            table: "ComplexFormComponents");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_ComplexFormComponents_ComponentSenseId",
            table: "ComplexFormComponents",
            column: "ComponentSenseId");

        migrationBuilder.AddForeignKey(
            name: "FK_ComplexFormComponents_Sense_ComponentSenseId",
            table: "ComplexFormComponents",
            column: "ComponentSenseId",
            principalTable: "Sense",
            principalColumn: "Id");
    }
}
