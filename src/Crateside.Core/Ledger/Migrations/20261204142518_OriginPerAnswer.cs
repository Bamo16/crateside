using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crateside.Core.Ledger.Migrations;

/// <inheritdoc />
public partial class OriginPerAnswer : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Origin",
            table: "VocalAnswers",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Origins",
            table: "Genres",
            type: "TEXT",
            nullable: false,
            defaultValue: "{}");

        migrationBuilder.AddColumn<string>(
            name: "SettledOrigin",
            table: "Familiarities",
            type: "TEXT",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Origin",
            table: "VocalAnswers");

        migrationBuilder.DropColumn(
            name: "Origins",
            table: "Genres");

        migrationBuilder.DropColumn(
            name: "SettledOrigin",
            table: "Familiarities");
    }
}
