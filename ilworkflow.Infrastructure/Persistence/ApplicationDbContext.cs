using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.Persistence;

/// <summary>Application-owned tables. Elsa owns its own contexts and migrations.</summary>
public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options)
{
    public const string Schema = "il_workflow";

    public DbSet<WorkflowConfiguration> WorkflowConfigurations => Set<WorkflowConfiguration>();
    public DbSet<MemberGroup> MemberGroups => Set<MemberGroup>();
    public DbSet<MemberGroupUser> MemberGroupUsers => Set<MemberGroupUser>();
    public DbSet<AttributeConfiguration> AttributeConfigurations => Set<AttributeConfiguration>();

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
            row.Property(x => x.Frozen).HasColumnName("frozen");
            row.Property(x => x.Ready).HasColumnName("ready");
            row.Property(x => x.DefinitionHash).HasColumnName("definition_hash");
            row.Property(x => x.ConfigurationJson).HasColumnName("configuration_json").HasColumnType("jsonb");
            // EF Core adds "WHERE revision = <old value>" to updates, so two concurrent saves cannot both win.
            row.Property(x => x.Revision).HasColumnName("revision").IsConcurrencyToken();
            row.HasIndex(x => new { x.TenantId, x.DefinitionVersionId }).IsUnique()
                .HasDatabaseName("ix_workflow_configurations_tenant_id_definition_version_id");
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
    }
}
