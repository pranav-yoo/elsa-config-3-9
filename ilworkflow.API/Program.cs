using Elsa.Extensions;
using IlWorkflow.Core;
using IlWorkflow.Infrastructure;
using IlWorkflow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.json", optional: false);
builder.Configuration.AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true);
if (builder.Environment.IsDevelopment()) builder.Configuration.AddUserSecrets<Program>();
builder.Configuration.AddEnvironmentVariables().AddCommandLine(args);
var configuration = builder.Configuration;
var swaggerPreview = builder.Environment.IsDevelopment() && configuration.GetValue<bool>("SwaggerPreview");
var connectionString = configuration.GetConnectionString("Elsa")!;
var signingKey = configuration["Identity:Tokens:SigningKey"];
if (swaggerPreview && string.IsNullOrWhiteSpace(signingKey))
    configuration["Identity:Tokens:SigningKey"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
if (!swaggerPreview && (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32))
    throw new InvalidOperationException("Set Identity:Tokens:SigningKey to a random secret of at least 32 characters using dotnet user-secrets.");
if (!swaggerPreview && builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(configuration["Identity:Admin:Password"]))
    throw new InvalidOperationException("Set Identity:Admin:Password using dotnet user-secrets.");

// Each layer registers its own services.
builder.Services.AddCore();
builder.Services.AddInfrastructure(configuration, builder.Environment, swaggerPreview);
builder.Services.AddApi();

builder.Logging.AddSimpleConsole(options =>
{
    options.TimestampFormat = "HH:mm:ss ";
    options.IncludeScopes = true;
});

var app = builder.Build();
await app.InitializeDevelopmentDatabaseAsync(connectionString, swaggerPreview);
app.Lifetime.ApplicationStarted.Register(() => app.Logger.LogInformation("Application ready. Storage mode: {StorageMode}", swaggerPreview ? "in memory" : "PostgreSQL; Elsa startup migrations completed"));

// Apply application migrations without touching Elsa's separate migration histories.
// Preview is documentation-only and must work while PostgreSQL is unavailable.
if (!swaggerPreview)
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database;
    // shortcut: databases from before 202612070001_SnakeCaseNames keep our tables and EF's history in "Application";
    // move that schema first so EF finds its history there. Remove once every database has been migrated.
    await database.ExecuteSqlRawAsync("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'Application')
               AND NOT EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'il_workflow') THEN
                ALTER SCHEMA "Application" RENAME TO il_workflow;
            END IF;
        END $$;
        """);
    await database.MigrateAsync();
}
if (app.Environment.IsDevelopment()) app.UseSwaggerSnakeCase();
// Order matters: each middleware runs for every request, top to bottom.
app.UseMiddleware<ExceptionHandlingMiddleware>(); // turns every thrown error into a Result body (4xx, or 500 for the unexpected)
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<WorkflowRequestGuard>();       // tenant check and Swagger-preview write block
app.UseWorkflows();
if (app.Environment.IsDevelopment())
{
    app.UseSwaggerUI();
    app.MapGet("/", () => Results.Redirect("/swagger"));
}
app.MapControllers();
// Elsa's own REST API (/elsa/api: login, users, engine admin) is off unless ElsaApi:Enabled. It has no ticket rules, so
// keep it off in production; tickets and tasks go through /api/v1/tickets and /api/v1/tasks.
if (configuration.GetValue<bool>("ElsaApi:Enabled"))
{
    if (!app.Environment.IsDevelopment()) app.Logger.LogWarning("ElsaApi:Enabled is on outside Development: Elsa's whole REST API is exposed.");
    app.MapWorkflowsApi();
}
await app.RunAsync();
