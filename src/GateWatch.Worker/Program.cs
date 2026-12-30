using GateWatch.Infrastructure;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddGateWatchDatabase(builder.Configuration);
builder.Services.AddGateWatchConsumer(builder.Configuration);

await builder.Build().RunAsync();
