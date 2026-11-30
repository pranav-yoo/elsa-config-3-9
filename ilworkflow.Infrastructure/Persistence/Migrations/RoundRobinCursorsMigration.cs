using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace IlWorkflow.Infrastructure.Persistence.Migrations;

/// <summary>Whose turn is next for each round-robin stage ("workflow definition:stage key").</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("202611300001_RoundRobinCursors")]
public sealed class RoundRobinCursorsMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.CreateTable("RoundRobinCursors", schema: "Application", columns: table => new
        {
            Key = table.Column<string>(nullable: false),
            NextTurn = table.Column<long>(nullable: false)
        }, constraints: table => table.PrimaryKey("PK_RoundRobinCursors", x => x.Key));

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("RoundRobinCursors", "Application");
}
