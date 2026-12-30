using GateWatch.Core.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GateWatch.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddGateWatchDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = GetRequired(configuration, "SqlServer");
        services.AddDbContext<GateWatchDbContext>(options => options.UseSqlServer(connectionString));
        services.AddSingleton(provider => new DatabaseInitializer(
            connectionString,
            provider.GetRequiredService<ILogger<DatabaseInitializer>>()));
        return services;
    }

    public static IServiceCollection AddGateWatchPublisher(this IServiceCollection services, IConfiguration configuration)
    {
        var uri = GetRequired(configuration, "RabbitMq");
        services.AddSingleton<IEventPublisher>(provider => new RabbitMqEventPublisher(
            uri,
            provider.GetRequiredService<ILogger<RabbitMqEventPublisher>>()));
        return services;
    }

    public static IServiceCollection AddGateWatchConsumer(this IServiceCollection services, IConfiguration configuration)
    {
        var uri = GetRequired(configuration, "RabbitMq");
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(provider => new RuleEngine(RuleEngine.DefaultRules, provider.GetRequiredService<TimeProvider>()));
        services.AddScoped<EventProcessor>();
        services.AddHostedService(provider => new EventConsumer(
            uri,
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<ILogger<EventConsumer>>()));
        return services;
    }

    private static string GetRequired(IConfiguration configuration, string name) =>
        configuration.GetConnectionString(name)
        ?? throw new InvalidOperationException($"Connection string '{name}' is not set.");
}
