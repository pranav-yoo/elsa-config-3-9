using Elsa.Persistence.EFCore.Modules.Identity;
using Elsa.Persistence.EFCore.Modules.Management;
using Elsa.Persistence.EFCore.Modules.Runtime;
using Elsa.UserTasks.Persistence.EFCore;
using IlWorkflow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IlWorkflow.API.Extensions;

/// <summary>
/// The app never changes the schema: Liquibase applies changelogs/ before it starts (the app's database user has no DDL rights).
/// At startup we only check, read-only, that every migration this build knows has been applied.
/// </summary>
public static class DatabaseStartupExtensions
{
    /// <summary>Logs the storage mode and stops the app when a migration is missing from the database (see changelogs/README.md).</summary>
    public static async Task CheckDatabaseAsync(this WebApplication app, string connectionString, bool swaggerPreview)
    {
        app.Logger.LogInformation("Storage mode: {StorageMode}", swaggerPreview ? "Swagger preview (in memory)" : "PostgreSQL");
        if (swaggerPreview)
        {
            app.Logger.LogInformation("SwaggerPreview=true: PostgreSQL is not used. Set SwaggerPreview=false to enable database persistence.");
            return;
        }
        var databaseSettings = new NpgsqlConnectionStringBuilder(connectionString);
        app.Logger.LogInformation("Database configured: Host={Host}; Port={Port}; Database={Database}; Username={Username}; SSL={SslMode}. Credentials omitted.",
            databaseSettings.Host, databaseSettings.Port, databaseSettings.Database, databaseSettings.Username, databaseSettings.SslMode);

        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        // Our context and the four Elsa contexts we use. Each reads only its __EFMigrationsHistory table (SELECT).
        // Factory-made contexts are not owned by the scope, so dispose them ourselves.
        await using var identity = await services.GetRequiredService<IDbContextFactory<IdentityElsaDbContext>>().CreateDbContextAsync();
        await using var management = await services.GetRequiredService<IDbContextFactory<ManagementElsaDbContext>>().CreateDbContextAsync();
        await using var runtime = await services.GetRequiredService<IDbContextFactory<RuntimeElsaDbContext>>().CreateDbContextAsync();
        await using var userTasks = await services.GetRequiredService<IDbContextFactory<UserTasksElsaDbContext>>().CreateDbContextAsync();
        DbContext[] contexts = [services.GetRequiredService<ApplicationDbContext>(), identity, management, runtime, userTasks];
        var missing = new List<string>();
        foreach (var context in contexts)
        {
            var pending = (await context.Database.GetPendingMigrationsAsync()).ToList();
            if (pending.Count > 0) missing.Add($"{context.GetType().Name}: {string.Join(", ", pending)}");
        }
        if (missing.Count > 0)
            throw new InvalidOperationException("The database is missing migrations. Run the Liquibase changelog (changelogs/db.changelog-master.yaml) first. "
                + string.Join("; ", missing));
        app.Logger.LogInformation("Database schema is up to date");
    }
}
