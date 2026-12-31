using GateWatch.Core;
using GateWatch.Core.Rules;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace GateWatch.Infrastructure;

public enum ProcessResult
{
    Stored,
    Duplicate,
    UnknownDoor,
}

/// <summary>Stores one event together with any alerts it triggers.</summary>
public sealed class EventProcessor(GateWatchDbContext db, RuleEngine rules)
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public async Task<(ProcessResult Result, IReadOnlyList<Alert> Alerts)> ProcessAsync(
        AccessEvent accessEvent,
        CancellationToken cancellationToken)
    {
        // RabbitMQ can deliver a message twice, so the event ID decides whether work is already done.
        if (await db.AccessEvents.AnyAsync(e => e.Id == accessEvent.Id, cancellationToken))
        {
            return (ProcessResult.Duplicate, []);
        }

        var doors = await db.Doors.AsNoTracking().ToDictionaryAsync(d => d.Id, cancellationToken);
        if (!doors.TryGetValue(accessEvent.DoorId, out var door))
        {
            return (ProcessResult.UnknownDoor, []);
        }

        var badge = await db.Badges.AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == accessEvent.BadgeId, cancellationToken);

        var historyStart = accessEvent.OccurredAt - RuleEngine.HistoryWindow;
        var history = await db.AccessEvents.AsNoTracking()
            .Where(e => e.BadgeId == accessEvent.BadgeId
                && e.OccurredAt >= historyStart
                && e.OccurredAt <= accessEvent.OccurredAt)
            .OrderByDescending(e => e.OccurredAt)
            .ToListAsync(cancellationToken);

        var alerts = rules.Evaluate(accessEvent, new RuleContext(door, badge, history, doors));

        db.AccessEvents.Add(accessEvent);
        db.Alerts.AddRange(alerts);

        try
        {
            // One SaveChanges is one transaction: the event and its alerts are saved together or not at all.
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            // Another worker stored the same event between our check and the insert.
            return (ProcessResult.Duplicate, []);
        }

        return (ProcessResult.Stored, alerts);
    }
}
