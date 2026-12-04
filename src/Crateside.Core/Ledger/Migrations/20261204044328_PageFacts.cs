using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crateside.Core.Ledger.Migrations;

/// <inheritdoc />
public partial class PageFacts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PageContributors",
            columns: table => new
            {
                Url = table.Column<string>(type: "TEXT", nullable: false),
                Contributors = table.Column<int>(type: "INTEGER", nullable: true),
                FetchedAt = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PageContributors", x => x.Url);
            });

        migrationBuilder.CreateTable(
            name: "RefreshedPages",
            columns: table => new
            {
                TrackKey = table.Column<string>(type: "TEXT", nullable: false),
                Origin = table.Column<string>(type: "TEXT", nullable: false),
                At = table.Column<string>(type: "TEXT", nullable: false),
                Lookups = table.Column<string>(type: "TEXT", nullable: false),
                Cited = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RefreshedPages", x => new { x.TrackKey, x.Origin });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PageContributors");

        migrationBuilder.DropTable(
            name: "RefreshedPages");
    }
}
