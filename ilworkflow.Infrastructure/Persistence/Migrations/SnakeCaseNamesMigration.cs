using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace IlWorkflow.Infrastructure.Persistence.Migrations;

/// <summary>Renames our schema (to ilworkflow), tables, columns, keys and indexes to snake_case. Renames only, so existing rows stay.</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("202612070001_SnakeCaseNames")]
public sealed class SnakeCaseNamesMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // EF has no rename-schema operation. The history table moves with the schema.
        migrationBuilder.Sql("ALTER SCHEMA \"Application\" RENAME TO ilworkflow;");
        migrationBuilder.Sql("""
            ALTER TABLE ilworkflow."WorkflowConfigurations" RENAME TO workflow_configurations;
            ALTER TABLE ilworkflow.workflow_configurations RENAME COLUMN "Id" TO id;
            ALTER TABLE ilworkflow.workflow_configurations RENAME COLUMN "TenantId" TO tenant_id;
            ALTER TABLE ilworkflow.workflow_configurations RENAME COLUMN "DefinitionId" TO definition_id;
            ALTER TABLE ilworkflow.workflow_configurations RENAME COLUMN "DefinitionVersionId" TO definition_version_id;
            ALTER TABLE ilworkflow.workflow_configurations RENAME COLUMN "DefinitionVersion" TO definition_version;
            ALTER TABLE ilworkflow.workflow_configurations RENAME COLUMN "Revision" TO revision;
            ALTER TABLE ilworkflow.workflow_configurations RENAME COLUMN "Frozen" TO frozen;
            ALTER TABLE ilworkflow.workflow_configurations RENAME COLUMN "Ready" TO ready;
            ALTER TABLE ilworkflow.workflow_configurations RENAME COLUMN "DefinitionHash" TO definition_hash;
            ALTER TABLE ilworkflow.workflow_configurations RENAME COLUMN "ConfigurationJson" TO configuration_json;
            ALTER TABLE ilworkflow."MemberGroups" RENAME TO member_groups;
            ALTER TABLE ilworkflow.member_groups RENAME COLUMN "Id" TO id;
            ALTER TABLE ilworkflow.member_groups RENAME COLUMN "TenantId" TO tenant_id;
            ALTER TABLE ilworkflow.member_groups RENAME COLUMN "Name" TO name;
            ALTER TABLE ilworkflow.member_groups RENAME COLUMN "Description" TO description;
            ALTER TABLE ilworkflow.member_groups RENAME COLUMN "IsDeleted" TO is_deleted;
            ALTER TABLE ilworkflow."MemberGroupUsers" RENAME TO member_group_users;
            ALTER TABLE ilworkflow.member_group_users RENAME COLUMN "GroupId" TO group_id;
            ALTER TABLE ilworkflow.member_group_users RENAME COLUMN "UserId" TO user_id;
            ALTER TABLE ilworkflow.workflow_configurations RENAME CONSTRAINT "PK_WorkflowConfigurations" TO pk_workflow_configurations;
            ALTER TABLE ilworkflow.member_groups RENAME CONSTRAINT "PK_MemberGroups" TO pk_member_groups;
            ALTER TABLE ilworkflow.member_group_users RENAME CONSTRAINT "PK_MemberGroupUsers" TO pk_member_group_users;
            ALTER TABLE ilworkflow.member_group_users RENAME CONSTRAINT "FK_MemberGroupUsers_MemberGroups_GroupId" TO fk_member_group_users_member_groups_group_id;
            ALTER SEQUENCE ilworkflow."WorkflowConfigurations_Id_seq" RENAME TO workflow_configurations_id_seq;
            ALTER INDEX ilworkflow."IX_WorkflowConfigurations_TenantId_DefinitionVersionId" RENAME TO ix_workflow_configurations_tenant_id_definition_version_id;
            ALTER INDEX ilworkflow."IX_MemberGroups_TenantId_Name" RENAME TO ix_member_groups_tenant_id_name;
            ALTER INDEX ilworkflow."IX_MemberGroupUsers_UserId" RENAME TO ix_member_group_users_user_id;
            """);
    }
}
