using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace IlWorkflow.Infrastructure.Persistence.Migrations;

/// <summary>Renames our schema, tables, columns, keys and indexes to snake_case. Renames only, so existing rows stay.</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("202612070001_SnakeCaseNames")]
public sealed class SnakeCaseNamesMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // EF has no rename-schema operation. The history table moves with the schema.
        migrationBuilder.Sql("ALTER SCHEMA \"Application\" RENAME TO application;");
        Rename(migrationBuilder, "WorkflowConfigurations", "workflow_configurations", "Id", "TenantId", "DefinitionId", "DefinitionVersionId",
            "DefinitionVersion", "Revision", "Frozen", "Ready", "DefinitionHash", "ConfigurationJson");
        Rename(migrationBuilder, "MemberGroups", "member_groups", "Id", "TenantId", "Name", "Description", "IsDeleted");
        Rename(migrationBuilder, "MemberGroupUsers", "member_group_users", "GroupId", "UserId");

        migrationBuilder.Sql("""
            ALTER TABLE application.workflow_configurations RENAME CONSTRAINT "PK_WorkflowConfigurations" TO pk_workflow_configurations;
            ALTER TABLE application.member_groups RENAME CONSTRAINT "PK_MemberGroups" TO pk_member_groups;
            ALTER TABLE application.member_group_users RENAME CONSTRAINT "PK_MemberGroupUsers" TO pk_member_group_users;
            ALTER TABLE application.member_group_users RENAME CONSTRAINT "FK_MemberGroupUsers_MemberGroups_GroupId" TO fk_member_group_users_member_groups_group_id;
            ALTER SEQUENCE application."WorkflowConfigurations_Id_seq" RENAME TO workflow_configurations_id_seq;
            """);
        migrationBuilder.RenameIndex("IX_WorkflowConfigurations_TenantId_DefinitionVersionId",
            "ix_workflow_configurations_tenant_id_definition_version_id", "workflow_configurations", ApplicationDbContext.Schema);
        migrationBuilder.RenameIndex("IX_MemberGroups_TenantId_Name", "ix_member_groups_tenant_id_name", "member_groups", ApplicationDbContext.Schema);
        migrationBuilder.RenameIndex("IX_MemberGroupUsers_UserId", "ix_member_group_users_user_id", "member_group_users", ApplicationDbContext.Schema);
    }

    private static void Rename(MigrationBuilder migrationBuilder, string table, string newTable, params string[] columns)
    {
        migrationBuilder.RenameTable(table, ApplicationDbContext.Schema, newTable);
        foreach (var column in columns)
            migrationBuilder.RenameColumn(column, newTable, ApplicationDbContext.SnakeCase(column), ApplicationDbContext.Schema);
    }
}
