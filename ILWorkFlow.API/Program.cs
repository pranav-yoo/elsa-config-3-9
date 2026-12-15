using Elsa.Extensions;
using ILWorkFlow.Application;
using ILWorkFlow.Infrastructure;
using ILWorkFlow.Infrastructure.Persistence;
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
builder.Services.AddApplication();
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
// Our il_workflow tables are not migrated at startup: Liquibase creates and changes them (changelog-files/).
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
// keep it off in production; instances and tasks go through /api/v1/workflow-instances and /api/v1/instance-management.
if (configuration.GetValue<bool>("ElsaApi:Enabled"))
{
    if (!app.Environment.IsDevelopment()) app.Logger.LogWarning("ElsaApi:Enabled is on outside Development: Elsa's whole REST API is exposed.");
    app.MapWorkflowsApi();
}
await app.RunAsync();
