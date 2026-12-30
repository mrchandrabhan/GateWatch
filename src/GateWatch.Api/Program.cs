using System.Text.Json.Serialization;
using GateWatch.Api;
using GateWatch.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddGateWatchDatabase(builder.Configuration);
builder.Services.AddGateWatchPublisher(builder.Configuration);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ApiKeyValidator>();
builder.Services.AddScoped<IngestService>();
builder.Services.AddGrpc();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// Fail at start-up, not on the first request, when the key is missing.
app.Services.GetRequiredService<ApiKeyValidator>();
await app.Services.GetRequiredService<DatabaseInitializer>().InitializeAsync(app.Lifetime.ApplicationStopping);

app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapOpenApi();
app.MapGateWatchApi();
app.MapGrpcService<GrpcIngest>();
app.MapGet("/healthz", async (GateWatchDbContext db, CancellationToken cancellationToken) =>
    await db.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new { status = "ok" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

await app.RunAsync();

/// <summary>Visible to the test project, which starts the API in memory.</summary>
public partial class Program;
