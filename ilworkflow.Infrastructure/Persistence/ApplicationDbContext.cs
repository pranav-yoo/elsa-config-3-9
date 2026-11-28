using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.Persistence;

/// <summary>Application-owned tables. Elsa owns its own contexts and migrations.</summary>
public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options)
{
    public DbSet<WorkflowConfiguration> WorkflowConfigurations => Set<WorkflowConfiguration>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<WorkflowConfiguration>(row =>
        {
            row.ToTable("WorkflowConfigurations", "Application");
            row.HasKey(x => x.Id);
            row.Property(x => x.ConfigurationJson).HasColumnType("jsonb");
            // EF Core adds "WHERE Revision = <old value>" to updates, so two concurrent saves cannot both win.
            row.Property(x => x.Revision).IsConcurrencyToken();
            row.HasIndex(x => new { x.TenantId, x.DefinitionVersionId }).IsUnique();
        });
}
