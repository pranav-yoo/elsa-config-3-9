using Npgsql;

namespace ILWorkFlow.API.Middleware;

public static class DevelopmentDatabaseExtensions
{
    /// <summary>Logs which database the API uses (never the password). Nothing is created or migrated here: the database must
    /// exist, our tables come from changelog-files/ (Liquibase), and only Elsa applies its own migrations at startup.</summary>
    public static void LogDatabaseSettings(this WebApplication app, string connectionString)
    {
        var settings = new NpgsqlConnectionStringBuilder(connectionString);
        app.Logger.LogInformation("Database configured: Host={Host}; Port={Port}; Database={Database}; Username={Username}; SSL={SslMode}. Credentials omitted.",
            settings.Host, settings.Port, settings.Database, settings.Username, settings.SslMode);
    }
}
