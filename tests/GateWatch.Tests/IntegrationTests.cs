using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GateWatch.Core;
using GateWatch.Core.Rules;
using GateWatch.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GateWatch.Tests;

/// <summary>Starts the real API and worker against the SQL Server and RabbitMQ named in the environment.</summary>
public sealed class GateWatchApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string ApiKey = "test-key";

    private static readonly string Sql = Environment.GetEnvironmentVariable("TEST_SQLSERVER")
        ?? "Server=localhost;Database=GateWatchTests;User Id=sa;Password=ChangeMe_12345;TrustServerCertificate=True";

    private static readonly string Rabbit = Environment.GetEnvironmentVariable("TEST_RABBITMQ")
        ?? "amqp://guest:guest@localhost:5672";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:SqlServer", Sql);
        builder.UseSetting("ConnectionStrings:RabbitMq", Rabbit);
        builder.UseSetting("ApiKey", ApiKey);
        builder.ConfigureServices((context, services) => services.AddGateWatchConsumer(context.Configuration));
    }

    public async Task InitializeAsync()
    {
        await new DatabaseInitializer(Sql, NullLogger<DatabaseInitializer>.Instance).InitializeAsync(CancellationToken.None);
        await using var db = CreateDb();
        await db.Alerts.ExecuteDeleteAsync();
        await db.AccessEvents.ExecuteDeleteAsync();
    }

    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    public static GateWatchDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<GateWatchDbContext>().UseSqlServer(Sql).Options);
}

[Trait("Category", "Integration")]
public class IntegrationTests(GateWatchApp app) : IClassFixture<GateWatchApp>
{
    private static AccessEvent Read(string badge, string door, bool granted = true) => new()
    {
        Id = Guid.NewGuid(),
        BadgeId = badge,
        DoorId = door,
        OccurredAt = DateTimeOffset.UtcNow.AddMinutes(-1),
        Granted = granted,
    };

    private HttpClient Client(string? apiKey = GateWatchApp.ApiKey)
    {
        var client = app.CreateClient();
        if (apiKey is not null)
        {
            client.DefaultRequestHeaders.Add("x-api-key", apiKey);
        }

        return client;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    public async Task Writing_needs_the_api_key(string? key)
    {
        var response = await Client(key).PostAsJsonAsync("/api/events", Read("B-1001", "N-LOBBY"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_door_is_rejected()
    {
        var response = await Client().PostAsJsonAsync("/api/events", Read("B-1001", "NO-SUCH-DOOR"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Event_goes_through_the_queue_and_raises_an_alert_that_can_be_acknowledged_once()
    {
        var client = Client();
        var read = Read("B-1020", "S-LOBBY");

        var submitted = await client.PostAsJsonAsync("/api/events", read);
        Assert.Equal(HttpStatusCode.Accepted, submitted.StatusCode);

        var alert = await WaitForAlertAsync(client, read.Id);
        Assert.Equal("inactive-badge", alert.GetProperty("rule").GetString());
        Assert.Equal("High", alert.GetProperty("severity").GetString());

        var url = $"/api/alerts/{alert.GetProperty("id").GetGuid()}/acknowledge";
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(url, new { by = "Tester" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(url, new { by = "Someone else" })).StatusCode);
    }

    [Fact]
    public async Task Same_event_twice_is_stored_once()
    {
        var read = Read("B-1019", "W-DOCK");
        var engine = new RuleEngine(RuleEngine.DefaultRules, TimeProvider.System);

        await using (var db = GateWatchApp.CreateDb())
        {
            Assert.Equal(ProcessResult.Stored, (await new EventProcessor(db, engine).ProcessAsync(read, default)).Result);
        }

        await using (var db = GateWatchApp.CreateDb())
        {
            Assert.Equal(ProcessResult.Duplicate, (await new EventProcessor(db, engine).ProcessAsync(read, default)).Result);
            Assert.Equal(1, await db.Alerts.CountAsync(a => a.EventId == read.Id));
        }
    }

    [Fact]
    public async Task History_from_sql_server_feeds_the_repeated_denials_rule()
    {
        var engine = new RuleEngine(RuleEngine.DefaultRules, TimeProvider.System);
        IReadOnlyList<Alert> alerts = [];
        for (var i = 0; i < 3; i++)
        {
            await using var db = GateWatchApp.CreateDb();
            (_, alerts) = await new EventProcessor(db, engine).ProcessAsync(Read("B-1005", "N-LOBBY", granted: false), default);
        }

        Assert.Equal("repeated-denials", Assert.Single(alerts).Rule);
    }

    [Fact]
    public async Task Read_endpoints_return_data()
    {
        var engine = new RuleEngine(RuleEngine.DefaultRules, TimeProvider.System);
        await using (var db = GateWatchApp.CreateDb())
        {
            await new EventProcessor(db, engine).ProcessAsync(Read("B-1007", "W-DOCK"), default);
        }

        var client = Client(apiKey: null);
        var page = await client.GetFromJsonAsync<JsonElement>("/api/events?badgeId=B-1007");
        Assert.Equal(1, page.GetProperty("total").GetInt32());

        var stats = await client.GetFromJsonAsync<JsonElement>("/api/stats/hourly");
        Assert.True(stats.EnumerateArray().Sum(s => s.GetProperty("granted").GetInt32()) >= 1);

        var summary = await client.GetFromJsonAsync<JsonElement>("/api/summary");
        Assert.True(summary.GetProperty("eventsLast24Hours").GetInt32() >= 1);
    }

    private static async Task<JsonElement> WaitForAlertAsync(HttpClient client, Guid eventId)
    {
        for (var i = 0; i < 60; i++)
        {
            var alerts = await client.GetFromJsonAsync<JsonElement>("/api/alerts?openOnly=true&limit=200");
            foreach (var alert in alerts.EnumerateArray())
            {
                if (alert.GetProperty("eventId").GetGuid() == eventId)
                {
                    return alert;
                }
            }

            await Task.Delay(500);
        }

        throw new TimeoutException("The worker did not raise an alert in 30 seconds.");
    }
}
