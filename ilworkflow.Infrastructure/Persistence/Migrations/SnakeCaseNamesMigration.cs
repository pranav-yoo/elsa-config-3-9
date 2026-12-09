using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace IlWorkflow.Infrastructure.Persistence.Migrations;

/// <summary>Renames our tables, columns, keys and indexes to snake_case. Renames only, so existing rows stay.
/// The schema itself is renamed before migrations run (Program.cs), because EF must find its history table first.</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("202612070001_SnakeCaseNames")]
public sealed class SnakeCaseNamesMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE il_workflow."WorkflowConfigurations" RENAME TO workflow_configurations;
            ALTER TABLE il_workflow.workflow_configurations RENAME COLUMN "Id" TO id;
            ALTER TABLE il_workflow.workflow_configurations RENAME COLUMN "TenantId" TO tenant_id;
            ALTER TABLE il_workflow.workflow_configurations RENAME COLUMN "DefinitionId" TO definition_id;
            ALTER TABLE il_workflow.workflow_configurations RENAME COLUMN "DefinitionVersionId" TO definition_version_id;
            ALTER TABLE il_workflow.workflow_configurations RENAME COLUMN "DefinitionVersion" TO definition_version;
            ALTER TABLE il_workflow.workflow_configurations RENAME COLUMN "Revision" TO revision;
            ALTER TABLE il_workflow.workflow_configurations RENAME COLUMN "Frozen" TO frozen;
            ALTER TABLE il_workflow.workflow_configurations RENAME COLUMN "Ready" TO ready;
            ALTER TABLE il_workflow.workflow_configurations RENAME COLUMN "DefinitionHash" TO definition_hash;
            ALTER TABLE il_workflow.workflow_configurations RENAME COLUMN "ConfigurationJson" TO configuration_json;
            ALTER TABLE il_workflow."MemberGroups" RENAME TO member_groups;
            ALTER TABLE il_workflow.member_groups RENAME COLUMN "Id" TO id;
            ALTER TABLE il_workflow.member_groups RENAME COLUMN "TenantId" TO tenant_id;
            ALTER TABLE il_workflow.member_groups RENAME COLUMN "Name" TO name;
            ALTER TABLE il_workflow.member_groups RENAME COLUMN "Description" TO description;
            ALTER TABLE il_workflow.member_groups RENAME COLUMN "IsDeleted" TO is_deleted;
            ALTER TABLE il_workflow."MemberGroupUsers" RENAME TO member_group_users;
            ALTER TABLE il_workflow.member_group_users RENAME COLUMN "GroupId" TO group_id;
            ALTER TABLE il_workflow.member_group_users RENAME COLUMN "UserId" TO user_id;
            ALTER TABLE il_workflow.workflow_configurations RENAME CONSTRAINT "PK_WorkflowConfigurations" TO pk_workflow_configurations;
            ALTER TABLE il_workflow.member_groups RENAME CONSTRAINT "PK_MemberGroups" TO pk_member_groups;
            ALTER TABLE il_workflow.member_group_users RENAME CONSTRAINT "PK_MemberGroupUsers" TO pk_member_group_users;
            ALTER TABLE il_workflow.member_group_users RENAME CONSTRAINT "FK_MemberGroupUsers_MemberGroups_GroupId" TO fk_member_group_users_member_groups_group_id;
            ALTER SEQUENCE il_workflow."WorkflowConfigurations_Id_seq" RENAME TO workflow_configurations_id_seq;
            ALTER INDEX il_workflow."IX_WorkflowConfigurations_TenantId_DefinitionVersionId" RENAME TO ix_workflow_configurations_tenant_id_definition_version_id;
            ALTER INDEX il_workflow."IX_MemberGroups_TenantId_Name" RENAME TO ix_member_groups_tenant_id_name;
            ALTER INDEX il_workflow."IX_MemberGroupUsers_UserId" RENAME TO ix_member_group_users_user_id;
            """);
    }
}
