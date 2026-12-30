namespace GateWatch.Core.Rules;

/// <summary>Flags any use of a badge that is disabled or not on file.</summary>
public sealed class InactiveBadgeRule : IAlertRule
{
    public string Name => "inactive-badge";

    public RuleMatch? Evaluate(AccessEvent accessEvent, RuleContext context)
    {
        if (context.Badge is { Active: true })
        {
            return null;
        }

        var reason = context.Badge is null ? "Unknown" : "Disabled";
        var severity = accessEvent.Granted ? AlertSeverity.High : AlertSeverity.Medium;
        var outcome = accessEvent.Granted ? "opened" : "was refused at";
        return new RuleMatch(severity, $"{reason} badge {accessEvent.BadgeId} {outcome} {context.Door.Name}.");
    }
}
