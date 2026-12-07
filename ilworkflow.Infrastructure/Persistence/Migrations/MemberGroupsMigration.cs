using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace IlWorkflow.Infrastructure.Persistence.Migrations;

/// <summary>Member groups and their users (see docs/adr/0001-member-groups-own-table-and-task-tags.md).</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("202612020001_MemberGroups")]
public sealed class MemberGroupsMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("MemberGroups", schema: ApplicationDbContext.Schema, columns: table => new
        {
            Id = table.Column<string>(nullable: false), TenantId = table.Column<string>(nullable: false),
            Name = table.Column<string>(nullable: false), Description = table.Column<string>(nullable: true),
            IsDeleted = table.Column<bool>(nullable: false)
        }, constraints: table => table.PrimaryKey("PK_MemberGroups", x => x.Id));
        migrationBuilder.CreateIndex("IX_MemberGroups_TenantId_Name", "MemberGroups", new[] { "TenantId", "Name" },
            schema: ApplicationDbContext.Schema, unique: true, filter: "\"IsDeleted\" = false");

        migrationBuilder.CreateTable("MemberGroupUsers", schema: ApplicationDbContext.Schema, columns: table => new
        {
            GroupId = table.Column<string>(nullable: false), UserId = table.Column<string>(nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_MemberGroupUsers", x => new { x.GroupId, x.UserId });
            table.ForeignKey("FK_MemberGroupUsers_MemberGroups_GroupId", x => x.GroupId, principalSchema: ApplicationDbContext.Schema,
                principalTable: "MemberGroups", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
        });
        migrationBuilder.CreateIndex("IX_MemberGroupUsers_UserId", "MemberGroupUsers", "UserId", schema: ApplicationDbContext.Schema);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("MemberGroupUsers", ApplicationDbContext.Schema);
        migrationBuilder.DropTable("MemberGroups", ApplicationDbContext.Schema);
    }
}
