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
        migrationBuilder.Sql("""
            ALTER TABLE application."WorkflowConfigurations" RENAME TO workflow_configurations;
            ALTER TABLE application.workflow_configurations RENAME COLUMN "Id" TO id;
            ALTER TABLE application.workflow_configurations RENAME COLUMN "TenantId" TO tenant_id;
            ALTER TABLE application.workflow_configurations RENAME COLUMN "DefinitionId" TO definition_id;
            ALTER TABLE application.workflow_configurations RENAME COLUMN "DefinitionVersionId" TO definition_version_id;
            ALTER TABLE application.workflow_configurations RENAME COLUMN "DefinitionVersion" TO definition_version;
            ALTER TABLE application.workflow_configurations RENAME COLUMN "Revision" TO revision;
            ALTER TABLE application.workflow_configurations RENAME COLUMN "Frozen" TO frozen;
            ALTER TABLE application.workflow_configurations RENAME COLUMN "Ready" TO ready;
            ALTER TABLE application.workflow_configurations RENAME COLUMN "DefinitionHash" TO definition_hash;
            ALTER TABLE application.workflow_configurations RENAME COLUMN "ConfigurationJson" TO configuration_json;
            ALTER TABLE application."MemberGroups" RENAME TO member_groups;
            ALTER TABLE application.member_groups RENAME COLUMN "Id" TO id;
            ALTER TABLE application.member_groups RENAME COLUMN "TenantId" TO tenant_id;
            ALTER TABLE application.member_groups RENAME COLUMN "Name" TO name;
            ALTER TABLE application.member_groups RENAME COLUMN "Description" TO description;
            ALTER TABLE application.member_groups RENAME COLUMN "IsDeleted" TO is_deleted;
            ALTER TABLE application."MemberGroupUsers" RENAME TO member_group_users;
            ALTER TABLE application.member_group_users RENAME COLUMN "GroupId" TO group_id;
            ALTER TABLE application.member_group_users RENAME COLUMN "UserId" TO user_id;
            ALTER TABLE application.workflow_configurations RENAME CONSTRAINT "PK_WorkflowConfigurations" TO pk_workflow_configurations;
            ALTER TABLE application.member_groups RENAME CONSTRAINT "PK_MemberGroups" TO pk_member_groups;
            ALTER TABLE application.member_group_users RENAME CONSTRAINT "PK_MemberGroupUsers" TO pk_member_group_users;
            ALTER TABLE application.member_group_users RENAME CONSTRAINT "FK_MemberGroupUsers_MemberGroups_GroupId" TO fk_member_group_users_member_groups_group_id;
            ALTER SEQUENCE application."WorkflowConfigurations_Id_seq" RENAME TO workflow_configurations_id_seq;
            ALTER INDEX application."IX_WorkflowConfigurations_TenantId_DefinitionVersionId" RENAME TO ix_workflow_configurations_tenant_id_definition_version_id;
            ALTER INDEX application."IX_MemberGroups_TenantId_Name" RENAME TO ix_member_groups_tenant_id_name;
            ALTER INDEX application."IX_MemberGroupUsers_UserId" RENAME TO ix_member_group_users_user_id;
            """);
    }
}
