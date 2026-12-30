namespace GateWatch.Core.Rules;

/// <summary>Flags a badge that opens doors at two sites faster than a person could travel between them.</summary>
public sealed class ImpossibleTravelRule : IAlertRule
{
    public static readonly TimeSpan MinimumTravelTime = TimeSpan.FromMinutes(30);

    public string Name => "impossible-travel";

    public RuleMatch? Evaluate(AccessEvent accessEvent, RuleContext context)
    {
        if (!accessEvent.Granted)
        {
            return null;
        }

        var previous = context.History.FirstOrDefault(e => e.Granted);
        if (previous is null || !context.Doors.TryGetValue(previous.DoorId, out var previousDoor))
        {
            return null;
        }

        var gap = accessEvent.OccurredAt - previous.OccurredAt;
        if (previousDoor.Site == context.Door.Site || gap >= MinimumTravelTime)
        {
            return null;
        }

        return new RuleMatch(
            AlertSeverity.High,
            $"Badge {accessEvent.BadgeId} was used at {previousDoor.Site} and {context.Door.Site} within {Math.Ceiling(gap.TotalMinutes):0} minutes.");
    }
}
