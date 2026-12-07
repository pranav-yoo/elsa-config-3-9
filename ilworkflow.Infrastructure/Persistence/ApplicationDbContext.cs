using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.Persistence;

/// <summary>Application-owned tables. Elsa owns its own contexts and migrations.</summary>
public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options)
{
    public const string Schema = "application";

    public DbSet<WorkflowConfiguration> WorkflowConfigurations => Set<WorkflowConfiguration>();
    public DbSet<MemberGroup> MemberGroups => Set<MemberGroup>();
    public DbSet<MemberGroupUser> MemberGroupUsers => Set<MemberGroupUser>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WorkflowConfiguration>(row =>
        {
            row.ToTable("workflow_configurations", Schema);
            row.HasKey(x => x.Id);
            row.Property(x => x.ConfigurationJson).HasColumnType("jsonb");
            // EF Core adds "WHERE Revision = <old value>" to updates, so two concurrent saves cannot both win.
            row.Property(x => x.Revision).IsConcurrencyToken();
            row.HasIndex(x => new { x.TenantId, x.DefinitionVersionId }).IsUnique();
        });

        modelBuilder.Entity<MemberGroup>(row =>
        {
            row.ToTable("member_groups", Schema);
            row.HasKey(x => x.Id);
            // A name is unique among live groups only, so a deleted group's name can be used again.
            row.HasIndex(x => new { x.TenantId, x.Name }).IsUnique().HasFilter("is_deleted = false");
            row.HasMany(x => x.Users).WithOne().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MemberGroupUser>(row =>
        {
            row.ToTable("member_group_users", Schema);
            row.HasKey(x => new { x.GroupId, x.UserId });
            // The key starts with GroupId; this index makes "which groups is this user in" fast (asked on every request).
            row.HasIndex(x => x.UserId);
        });

        // Our columns, keys and indexes are snake_case (Elsa's own tables keep Elsa's names).
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties()) property.SetColumnName(SnakeCase(property.Name));
            foreach (var key in entity.GetKeys()) key.SetName(SnakeCase(key.GetName()!));
            foreach (var index in entity.GetIndexes()) index.SetDatabaseName(SnakeCase(index.GetDatabaseName()!));
            foreach (var foreignKey in entity.GetForeignKeys()) foreignKey.SetConstraintName(SnakeCase(foreignKey.GetConstraintName()!));
        }
    }

    /// <summary>"DefinitionVersionId" to "definition_version_id", "PK_member_groups" to "pk_member_groups".</summary>
    internal static string SnakeCase(string name) => Regex.Replace(name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant();
}
