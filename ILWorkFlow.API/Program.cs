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
var connectionString = configuration.GetConnectionString("Elsa")!;
var signingKey = configuration["Identity:Tokens:SigningKey"];
if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32)
    throw new InvalidOperationException("Set Identity:Tokens:SigningKey to a random secret of at least 32 characters using dotnet user-secrets.");
if (builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(configuration["Identity:Admin:Password"]))
    throw new InvalidOperationException("Set Identity:Admin:Password using dotnet user-secrets.");

// Each layer registers its own services.
builder.Services.AddApplication();
builder.Services.AddInfrastructure(configuration, builder.Environment);
builder.Services.AddApi();

builder.Logging.AddSimpleConsole(options =>
{
    options.TimestampFormat = "HH:mm:ss ";
    options.IncludeScopes = true;
});

var app = builder.Build();
app.LogDatabaseSettings(connectionString);
app.Lifetime.ApplicationStarted.Register(() => app.Logger.LogInformation("Application ready. PostgreSQL; Elsa startup migrations completed"));
// Only Elsa migrates its own tables at startup. The database must already exist, and our il_workflow tables come from
// Liquibase (changelog-files/): nothing else creates or changes the schema.
// Order matters: each middleware runs for every request, top to bottom.
app.UseMiddleware<ExceptionHandlingMiddleware>(); // turns every thrown error into a Result body (4xx, or 500 for the unexpected)
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<WorkflowRequestGuard>();       // tenant check
app.UseWorkflows();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/swagger/v1/swagger.json", "ILWorkFlow API v1"));
    app.MapGet("/", () => Results.Redirect("/swagger"));
}
app.MapControllers();
await app.RunAsync();
