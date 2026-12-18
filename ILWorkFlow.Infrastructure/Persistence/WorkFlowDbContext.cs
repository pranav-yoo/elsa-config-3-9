using Microsoft.EntityFrameworkCore;

namespace ILWorkFlow.Infrastructure.Persistence;

/// <summary>Application-owned tables. Elsa owns its own contexts and migrations.</summary>
public sealed class WorkFlowDbContext(DbContextOptions<WorkFlowDbContext> options) : DbContext(options)
{
    public const string Schema = "il_workflow";

    public DbSet<WorkflowConfiguration> WorkflowConfigurations => Set<WorkflowConfiguration>();
    public DbSet<MemberGroup> MemberGroups => Set<MemberGroup>();
    public DbSet<MemberGroupUser> MemberGroupUsers => Set<MemberGroupUser>();
    public DbSet<AttributeConfiguration> AttributeConfigurations => Set<AttributeConfiguration>();
    public DbSet<WorkflowInstanceRecord> WorkflowInstances => Set<WorkflowInstanceRecord>();
    public DbSet<StageSubmission> StageSubmissions => Set<StageSubmission>();
    public DbSet<InstanceSearchRow> InstanceSearchIndex => Set<InstanceSearchRow>();
    public DbSet<DashboardLayoutRecord> DashboardLayouts => Set<DashboardLayoutRecord>();
    public DbSet<UserRecord> Users => Set<UserRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WorkflowConfiguration>(row =>
        {
            row.ToTable("workflow_configurations", Schema);
            row.HasKey(x => x.Id).HasName("pk_workflow_configurations");
            row.Property(x => x.Id).HasColumnName("id");
            row.Property(x => x.TenantId).HasColumnName("tenant_id");
            row.Property(x => x.DefinitionId).HasColumnName("definition_id");
            row.Property(x => x.DefinitionVersionId).HasColumnName("definition_version_id");
            row.Property(x => x.DefinitionVersion).HasColumnName("definition_version");
            row.Property(x => x.AttrConfigVersionId).HasColumnName("attr_config_version_id");
            row.Property(x => x.Frozen).HasColumnName("frozen");
            row.Property(x => x.Ready).HasColumnName("ready");
            row.Property(x => x.DefinitionHash).HasColumnName("definition_hash");
            row.Property(x => x.ConfigurationJson).HasColumnName("configuration_json").HasColumnType("jsonb");
            // EF Core adds "WHERE revision = <old value>" to updates, so two concurrent saves cannot both win.
            row.Property(x => x.Revision).HasColumnName("revision").IsConcurrencyToken();
            row.HasIndex(x => new { x.TenantId, x.DefinitionVersionId }).IsUnique()
                .HasDatabaseName("ix_workflow_configurations_tenant_id_definition_version_id");
        });

        modelBuilder.Entity<DashboardLayoutRecord>(row =>
        {
            row.ToTable("dashboard_layouts", Schema);
            row.HasKey(x => new { x.WorkflowDefinitionId, x.AttrConfigVersionId }).HasName("pk_dashboard_layouts");
            row.Property(x => x.WorkflowDefinitionId).HasColumnName("workflow_definition_id");
            row.Property(x => x.AttrConfigVersionId).HasColumnName("attr_config_version_id");
            row.Property(x => x.AttributeKeys).HasColumnName("attribute_keys");
            row.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            row.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        });

        modelBuilder.Entity<UserRecord>(row =>
        {
            row.ToTable("users", Schema);
            row.HasKey(x => x.UserId).HasName("pk_users");
            row.Property(x => x.UserId).HasColumnName("user_id");
            row.Property(x => x.TenantId).HasColumnName("tenant_id");
            row.Property(x => x.EmpId).HasColumnName("emp_id");
            row.Property(x => x.Name).HasColumnName("name");
            row.Property(x => x.Email).HasColumnName("email");
            row.Property(x => x.MobileNo).HasColumnName("mobile_no");
            row.Property(x => x.RoleId).HasColumnName("role_id");
            row.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            row.Property(x => x.CreatedAt).HasColumnName("created_at");
            row.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            row.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            // No query filter: deleted users are read on purpose, for names in history.
        });

        modelBuilder.Entity<MemberGroup>(row =>
        {
            row.ToTable("member_groups", Schema);
            row.HasKey(x => x.Id).HasName("pk_member_groups");
            row.Property(x => x.Id).HasColumnName("id");
            row.Property(x => x.TenantId).HasColumnName("tenant_id");
            row.Property(x => x.Name).HasColumnName("name");
            row.Property(x => x.Description).HasColumnName("description");
            row.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            // A name is unique among live groups only, so a deleted group's name can be used again.
            row.HasIndex(x => new { x.TenantId, x.Name }).IsUnique().HasFilter("is_deleted = false")
                .HasDatabaseName("ix_member_groups_tenant_id_name");
            // Soft delete, the one place: every query skips deleted groups and their memberships. A read that must see them
            // says so with IgnoreQueryFilters().
            row.HasQueryFilter(x => !x.IsDeleted);
            row.HasMany(x => x.Users).WithOne(x => x.Group).HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("fk_member_group_users_member_groups_group_id");
        });

        modelBuilder.Entity<MemberGroupUser>(row =>
        {
            row.ToTable("member_group_users", Schema);
            row.HasKey(x => new { x.GroupId, x.UserId }).HasName("pk_member_group_users");
            row.Property(x => x.GroupId).HasColumnName("group_id");
            row.Property(x => x.UserId).HasColumnName("user_id");
            // The key starts with group_id; this index makes "which groups is this user in" fast (asked on every request).
            row.HasIndex(x => x.UserId).HasDatabaseName("ix_member_group_users_user_id");
            row.HasQueryFilter(x => !x.Group.IsDeleted);
        });

        modelBuilder.Entity<AttributeConfiguration>(row =>
        {
            row.ToTable("attribute_configuration", Schema);
            row.HasKey(x => x.Id).HasName("pk_attribute_configuration");
            row.Property(x => x.Id).HasColumnName("id");
            row.Property(x => x.WorkflowDefinitionId).HasColumnName("workflow_definition_id").HasMaxLength(200);
            row.Property(x => x.AttrConfigVersionId).HasColumnName("attr_config_version_id");
            row.Property(x => x.Revision).HasColumnName("revision").IsConcurrencyToken();
            row.Property(x => x.Frozen).HasColumnName("frozen");
            row.Property(x => x.Status).HasColumnName("status").HasMaxLength(50);
            row.Property(x => x.ConfigurationJson).HasColumnName("configuration_json").HasColumnType("jsonb");
            row.Property(x => x.CreatedAt).HasColumnName("created_at");
            row.Property(x => x.CreatedBy).HasColumnName("created_by").HasMaxLength(100);
            row.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            row.Property(x => x.UpdatedBy).HasColumnName("updated_by").HasMaxLength(100);
        });

        modelBuilder.Entity<WorkflowInstanceRecord>(row =>
        {
            row.ToTable("workflow_instances", Schema);
            row.HasKey(x => x.InstanceNumber).HasName("pk_workflow_instances");
            row.Property(x => x.InstanceNumber).HasColumnName("instance_number").ValueGeneratedNever();
            row.Property(x => x.TenantId).HasColumnName("tenant_id");
            row.Property(x => x.ElsaInstanceId).HasColumnName("elsa_instance_id");
            row.Property(x => x.WorkflowDefinitionId).HasColumnName("workflow_definition_id");
            row.Property(x => x.WorkflowVersion).HasColumnName("workflow_version");
            row.Property(x => x.DefinitionVersionId).HasColumnName("definition_version_id");
            row.Property(x => x.AttributeConfigVersion).HasColumnName("attribute_config_version");
            row.Property(x => x.Status).HasColumnName("status").HasMaxLength(20);
            row.Property(x => x.CurrentStageKey).HasColumnName("current_stage_key");
            row.Property(x => x.CurrentData).HasColumnName("current_data").HasColumnType("jsonb");
            row.Property(x => x.DraftData).HasColumnName("draft_data").HasColumnType("jsonb");
            // Updates add "WHERE row_version = <value read>", so two saves of the same version cannot both win.
            row.Property(x => x.RowVersion).HasColumnName("row_version").IsConcurrencyToken();
            row.Property(x => x.CreatedBy).HasColumnName("created_by");
            row.Property(x => x.CreatedAt).HasColumnName("created_at");
            row.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        });

        modelBuilder.Entity<StageSubmission>(row =>
        {
            row.ToTable("stage_submissions", Schema);
            row.HasKey(x => x.Id).HasName("pk_stage_submissions");
            row.Property(x => x.Id).HasColumnName("id");
            row.Property(x => x.InstanceNumber).HasColumnName("instance_number");
            row.Property(x => x.RowVersion).HasColumnName("row_version");
            row.Property(x => x.SubmissionStageKey).HasColumnName("submission_stage_key");
            row.Property(x => x.NextStageKeys).HasColumnName("next_stage_keys");
            row.Property(x => x.SubmissionAction).HasColumnName("submission_action");
            row.Property(x => x.SubmissionRemark).HasColumnName("submission_remark");
            row.Property(x => x.SubmittedBy).HasColumnName("submitted_by");
            row.Property(x => x.SubmittedByGroup).HasColumnName("submitted_by_group");
            row.Property(x => x.SubmittedPayload).HasColumnName("submitted_payload").HasColumnType("jsonb");
            row.Property(x => x.FieldDiffs).HasColumnName("field_diffs").HasColumnType("jsonb");
            row.Property(x => x.ElsaSyncStatus).HasColumnName("elsa_sync_status").HasMaxLength(20);
            row.Property(x => x.CreatedAt).HasColumnName("created_at");
            // Declared so EF inserts a new instance before its first audit row in the same save (the database has the same key).
            row.HasOne<WorkflowInstanceRecord>().WithMany().HasForeignKey(x => x.InstanceNumber)
                .HasConstraintName("fk_stage_submissions_workflow_instances_instance_number").OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InstanceSearchRow>(row =>
        {
            row.ToTable("instance_search_index", Schema);
            row.HasKey(x => new { x.InstanceNumber, x.AttrKey }).HasName("pk_instance_search_index");
            row.Property(x => x.InstanceNumber).HasColumnName("instance_number");
            row.Property(x => x.WorkflowDefinitionId).HasColumnName("workflow_definition_id");
            row.Property(x => x.AttrKey).HasColumnName("attr_key");
            row.Property(x => x.ValText).HasColumnName("val_text");
            row.Property(x => x.ValNum).HasColumnName("val_num");
            row.Property(x => x.ValDateTime).HasColumnName("val_datetime");
            row.Property(x => x.ValDate).HasColumnName("val_date");
            row.Property(x => x.ValTime).HasColumnName("val_time");
            row.HasOne<WorkflowInstanceRecord>().WithMany().HasForeignKey(x => x.InstanceNumber)
                .HasConstraintName("fk_instance_search_index_workflow_instances_instance_number").OnDelete(DeleteBehavior.Cascade);
        });
    }
}
