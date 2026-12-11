using System.Diagnostics;
using Npgsql;

namespace ILWorkFlow.API.Middleware;

public static class DevelopmentDatabaseExtensions
{
    /// <summary>Logs the storage mode and, in Development with PostgreSQL, creates the ilworkflow database when it is missing.</summary>
    public static async Task InitializeDevelopmentDatabaseAsync(this WebApplication app, string connectionString, bool swaggerPreview)
    {
        app.Logger.LogInformation("Storage mode: {StorageMode}", swaggerPreview ? "Swagger preview (in memory)" : "PostgreSQL");
        var databaseSettings = new NpgsqlConnectionStringBuilder(connectionString);
        app.Logger.LogInformation("Database configured: Host={Host}; Port={Port}; Database={Database}; Username={Username}; SSL={SslMode}. Credentials omitted.",
            databaseSettings.Host, databaseSettings.Port, databaseSettings.Database, databaseSettings.Username, databaseSettings.SslMode);

        if (swaggerPreview)
        {
            app.Logger.LogInformation("SwaggerPreview=true: PostgreSQL connections and migrations are skipped. Set SwaggerPreview=false to enable database persistence.");
            return;
        }
        if (!app.Environment.IsDevelopment()) return; // outside Development the database must already exist
        if (databaseSettings.Database != "ilworkflow")
            throw new InvalidOperationException("Development database creation is restricted to ilworkflow.");

        try
        {
            await CreateDatabaseIfMissingAsync(app, connectionString, databaseSettings.Database);
            app.Logger.LogInformation("Database initialization complete. Elsa will apply management and runtime migrations during startup.");
        }
        catch (Exception exception)
        {
            app.Logger.LogError("PostgreSQL initialization failed: {FailureType}; SQLSTATE={SqlState}; Host={Host}; Port={Port}; Database={Database}. Check PostgreSQL readiness, credentials and database permissions.",
                exception.GetType().Name, (exception as PostgresException)?.SqlState, databaseSettings.Host, databaseSettings.Port, databaseSettings.Database);
            throw;
        }
    }

    /// <summary>Connects to the "postgres" maintenance database and runs CREATE DATABASE when needed (safe if another process wins the race).</summary>
    private static async Task CreateDatabaseIfMissingAsync(WebApplication app, string connectionString, string database)
    {
        var started = Stopwatch.GetTimestamp();
        var maintenance = new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres" };
        app.Logger.LogInformation("Opening PostgreSQL maintenance connection to check database {Database}", database);
        await using var connection = new NpgsqlConnection(maintenance.ConnectionString);
        await connection.OpenAsync();
        app.Logger.LogInformation("PostgreSQL connection established in {ElapsedMs:F1} ms", Stopwatch.GetElapsedTime(started).TotalMilliseconds);

        await using var exists = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @name", connection);
        exists.Parameters.AddWithValue("name", database);
        if (await exists.ExecuteScalarAsync() is not null)
        {
            app.Logger.LogInformation("Database ilworkflow already exists");
            return;
        }

        app.Logger.LogInformation("Creating database ilworkflow");
        await using var create = new NpgsqlCommand("CREATE DATABASE ilworkflow", connection);
        try { await create.ExecuteNonQueryAsync(); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.DuplicateDatabase)
        {
            app.Logger.LogInformation("Database ilworkflow was created by another process");
        }
    }
}
