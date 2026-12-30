using System.Text.Json;
using GateWatch.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace GateWatch.Infrastructure;

/// <summary>Reads events from the queue, one at a time, and hands them to <see cref="EventProcessor"/>.</summary>
public sealed class EventConsumer(string uri, IServiceScopeFactory scopes, ILogger<EventConsumer> logger)
    : BackgroundService
{
    private const int MaxAttempts = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var connection = await RabbitMqConnector.ConnectAsync(uri, logger, stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await RabbitMqTopology.DeclareAsync(channel, stoppingToken);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 20, global: false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            if (await HandleAsync(delivery.Body.ToArray(), stoppingToken))
            {
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
            }
            else
            {
                // requeue: false moves the message to the dead-letter queue, where it can be inspected.
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(RabbitMqTopology.EventQueue, autoAck: false, consumer, stoppingToken);
        logger.LogInformation("Listening on {Queue}", RabbitMqTopology.EventQueue);
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task<bool> HandleAsync(byte[] body, CancellationToken cancellationToken)
    {
        AccessEvent? accessEvent;
        try
        {
            accessEvent = JsonSerializer.Deserialize<AccessEvent>(body, JsonSerializerOptions.Web);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Message is not a valid event");
            return false;
        }

        if (accessEvent is null)
        {
            return false;
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                // A new scope gives every attempt its own DbContext, free of half-saved changes.
                await using var scope = scopes.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<EventProcessor>();
                var (result, alerts) = await processor.ProcessAsync(accessEvent, cancellationToken);

                foreach (var alert in alerts)
                {
                    logger.LogInformation("Alert {Rule}: {Message}", alert.Rule, alert.Message);
                }

                return result != ProcessResult.UnknownDoor;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Event {EventId} failed (attempt {Attempt}/{Max})", accessEvent.Id, attempt, MaxAttempts);
                if (attempt == MaxAttempts)
                {
                    return false;
                }

                await Task.Delay(TimeSpan.FromSeconds(attempt), cancellationToken);
            }
        }
    }
}
