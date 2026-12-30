namespace GateWatch.Core.Rules;

/// <summary>Flags entry to a restricted door between 22:00 and 06:00 UTC.</summary>
public sealed class AfterHoursRule : IAlertRule
{
    private const int NightStartsAt = 22;
    private const int NightEndsAt = 6;

    public string Name => "after-hours";

    public RuleMatch? Evaluate(AccessEvent accessEvent, RuleContext context)
    {
        var hour = accessEvent.OccurredAt.UtcDateTime.Hour;
        var isNight = hour is >= NightStartsAt or < NightEndsAt;

        return accessEvent.Granted && context.Door.Restricted && isNight
            ? new RuleMatch(
                AlertSeverity.Low,
                $"Badge {accessEvent.BadgeId} opened restricted door {context.Door.Name} after hours.")
            : null;
    }
}
