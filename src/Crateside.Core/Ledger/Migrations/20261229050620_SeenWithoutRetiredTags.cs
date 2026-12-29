using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crateside.Core.Ledger.Migrations;

/// <inheritdoc />
public partial class _20261229050620_SeenWithoutRetiredTags : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "SeenWithout",
            table: "Genres",
            type: "TEXT",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.AddColumn<string>(
            name: "SeenWithout",
            table: "Familiarities",
            type: "TEXT",
            nullable: false,
            defaultValue: "[]");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "SeenWithout",
            table: "Genres");

        migrationBuilder.DropColumn(
            name: "SeenWithout",
            table: "Familiarities");
    }
}
