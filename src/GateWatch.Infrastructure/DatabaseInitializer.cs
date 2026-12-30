using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace GateWatch.Infrastructure;

/// <summary>Creates the database if needed and runs schema.sql.</summary>
public sealed class DatabaseInitializer(string connectionString, ILogger<DatabaseInitializer> logger)
{
    private const int MaxAttempts = 30;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        var target = new SqlConnectionStringBuilder(connectionString);
        var databaseName = target.InitialCatalog;
        var master = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" };

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await CreateDatabaseAsync(master.ConnectionString, databaseName, cancellationToken);
                await RunSchemaAsync(cancellationToken);
                logger.LogInformation("Database {Database} is ready", databaseName);
                return;
            }
            catch (SqlException ex) when (attempt < MaxAttempts)
            {
                // SQL Server accepts connections some seconds after its container starts.
                logger.LogInformation("Waiting for SQL Server ({Attempt}/{Max}): {Error}", attempt, MaxAttempts, ex.Message);
                await Task.Delay(RetryDelay, cancellationToken);
            }
        }
    }

    private static async Task CreateDatabaseAsync(string masterConnection, string databaseName, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(masterConnection);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            IF DB_ID(@name) IS NULL
            BEGIN
                DECLARE @sql nvarchar(300) = N'CREATE DATABASE ' + QUOTENAME(@name);
                EXEC sys.sp_executesql @sql;
            END
            """;
        command.Parameters.AddWithValue("@name", databaseName);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task RunSchemaAsync(CancellationToken cancellationToken)
    {
        await using var stream = typeof(DatabaseInitializer).Assembly.GetManifestResourceStream("schema.sql")
            ?? throw new InvalidOperationException("schema.sql is missing from the assembly.");
        using var reader = new StreamReader(stream);
        var script = await reader.ReadToEndAsync(cancellationToken);

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = script;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
