namespace GateWatch.Core.Rules;

/// <summary>Flags a badge that is refused several times in a short window.</summary>
public sealed class RepeatedDenialsRule : IAlertRule
{
    public const int Threshold = 3;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    public string Name => "repeated-denials";

    public RuleMatch? Evaluate(AccessEvent accessEvent, RuleContext context)
    {
        if (accessEvent.Granted)
        {
            return null;
        }

        var windowStart = accessEvent.OccurredAt - Window;
        var denials = 1 + context.History.Count(e => !e.Granted && e.OccurredAt >= windowStart);

        // Match only when the threshold is first reached, so a long run of denials raises one alert.
        return denials == Threshold
            ? new RuleMatch(
                AlertSeverity.Medium,
                $"Badge {accessEvent.BadgeId} was refused {denials} times in {Window.TotalMinutes:0} minutes.")
            : null;
    }
}
