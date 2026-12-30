using GateWatch.Core;
using GateWatch.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GateWatch.Api;

/// <summary>Shared by REST and gRPC: validates an event and puts it on the queue.</summary>
public sealed class IngestService(GateWatchDbContext db, IEventPublisher publisher, TimeProvider clock)
{
    private HashSet<string>? _doorIds;

    /// <summary>Returns an error message, or null when the event was queued.</summary>
    public async Task<string?> SubmitAsync(AccessEvent accessEvent, CancellationToken cancellationToken)
    {
        if (EventValidator.Validate(accessEvent, clock.GetUtcNow()) is { } error)
        {
            return error;
        }

        // Loaded once per request, so a long gRPC stream does not query for every event.
        _doorIds ??= await db.Doors.Select(d => d.Id).ToHashSetAsync(cancellationToken);
        if (!_doorIds.Contains(accessEvent.DoorId))
        {
            return $"Door {accessEvent.DoorId} does not exist.";
        }

        await publisher.PublishAsync(accessEvent, cancellationToken);
        return null;
    }
}
