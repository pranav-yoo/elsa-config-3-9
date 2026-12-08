using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.Persistence;

/// <summary>Application-owned tables. Elsa owns its own contexts and migrations.</summary>
public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options)
{
    public DbSet<WorkflowConfiguration> WorkflowConfigurations => Set<WorkflowConfiguration>();
    public DbSet<MemberGroup> MemberGroups => Set<MemberGroup>();
    public DbSet<MemberGroupUser> MemberGroupUsers => Set<MemberGroupUser>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WorkflowConfiguration>(row =>
        {
            row.ToTable("WorkflowConfigurations", "Application");
            row.HasKey(x => x.Id);
            row.Property(x => x.ConfigurationJson).HasColumnType("jsonb");
            // EF Core adds "WHERE Revision = <old value>" to updates, so two concurrent saves cannot both win.
            row.Property(x => x.Revision).IsConcurrencyToken();
            row.HasIndex(x => new { x.TenantId, x.DefinitionVersionId }).IsUnique();
        });

        modelBuilder.Entity<MemberGroup>(row =>
        {
            row.ToTable("MemberGroups", "Application");
            row.HasKey(x => x.Id);
            // A name is unique among live groups only, so a deleted group's name can be used again.
            row.HasIndex(x => new { x.TenantId, x.Name }).IsUnique().HasFilter("\"IsDeleted\" = false");
            row.HasMany(x => x.Users).WithOne().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MemberGroupUser>(row =>
        {
            row.ToTable("MemberGroupUsers", "Application");
            row.HasKey(x => new { x.GroupId, x.UserId });
            // The key starts with GroupId; this index makes "which groups is this user in" fast (asked on every request).
            row.HasIndex(x => x.UserId);
        });
    }
}
