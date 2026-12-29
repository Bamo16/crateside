using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crateside.Core.Ledger.Migrations;

/// <inheritdoc />
public partial class _20261229040356_PageReadings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Relation",
            table: "Sources",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "Shift",
            table: "Sources",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "PageChecks",
            columns: table => new
            {
                Url = table.Column<string>(type: "TEXT", nullable: false),
                CheckedAt = table.Column<string>(type: "TEXT", nullable: false),
                EditedAt = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PageChecks", x => x.Url);
            });

        migrationBuilder.CreateTable(
            name: "PageReadings",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Url = table.Column<string>(type: "TEXT", nullable: false),
                At = table.Column<string>(type: "TEXT", nullable: false),
                Page = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PageReadings", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "PageSeen",
            columns: table => new
            {
                TrackKey = table.Column<string>(type: "TEXT", nullable: false),
                Url = table.Column<string>(type: "TEXT", nullable: false),
                At = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PageSeen", x => new { x.TrackKey, x.Url });
            });

        migrationBuilder.CreateTable(
            name: "RelatedRecordings",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                TrackKey = table.Column<string>(type: "TEXT", nullable: false),
                Url = table.Column<string>(type: "TEXT", nullable: false),
                Relation = table.Column<string>(type: "TEXT", nullable: false),
                Shift = table.Column<int>(type: "INTEGER", nullable: false),
                At = table.Column<string>(type: "TEXT", nullable: false),
                UndoneAt = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RelatedRecordings", x => x.Id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PageChecks");

        migrationBuilder.DropTable(
            name: "PageReadings");

        migrationBuilder.DropTable(
            name: "PageSeen");

        migrationBuilder.DropTable(
            name: "RelatedRecordings");

        migrationBuilder.DropColumn(
            name: "Relation",
            table: "Sources");

        migrationBuilder.DropColumn(
            name: "Shift",
            table: "Sources");
    }
}
