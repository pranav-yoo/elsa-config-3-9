using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace IlWorkflow.Infrastructure.Persistence.Migrations;

/// <summary>Attribute versions: one row per inserted attribute configuration of a workflow definition.</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("202612080001_AttributeConfigurations")]
public sealed class AttributeConfigurationsMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("AttributeConfigurations", schema: "Application", columns: table => new
        {
            AttributeVersionId = table.Column<string>(nullable: false), TenantId = table.Column<string>(nullable: false),
            WorkflowDefinitionId = table.Column<string>(nullable: false), AttributeVersion = table.Column<int>(nullable: false),
            CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            ConfigurationJson = table.Column<string>(type: "jsonb", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_AttributeConfigurations", x => x.AttributeVersionId));
        migrationBuilder.CreateIndex("IX_AttributeConfigurations_TenantId_WorkflowDefinitionId_AttributeVersion", "AttributeConfigurations",
            new[] { "TenantId", "WorkflowDefinitionId", "AttributeVersion" }, schema: "Application", unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("AttributeConfigurations", "Application");
}
