namespace GateWatch.Core.Rules;

public sealed class RuleEngine(IEnumerable<IAlertRule> rules, TimeProvider clock)
{
    /// <summary>How far back a caller must load history for every rule to work.</summary>
    public static readonly TimeSpan HistoryWindow =
        TimeSpan.FromTicks(Math.Max(RepeatedDenialsRule.Window.Ticks, ImpossibleTravelRule.MinimumTravelTime.Ticks));

    private readonly IReadOnlyList<IAlertRule> _rules = rules.ToList();

    public static IReadOnlyList<IAlertRule> DefaultRules { get; } =
    [
        new InactiveBadgeRule(),
        new RepeatedDenialsRule(),
        new ImpossibleTravelRule(),
        new AfterHoursRule(),
    ];

    public IReadOnlyList<Alert> Evaluate(AccessEvent accessEvent, RuleContext context)
    {
        var alerts = new List<Alert>();
        foreach (var rule in _rules)
        {
            if (rule.Evaluate(accessEvent, context) is not { } match)
            {
                continue;
            }

            alerts.Add(new Alert
            {
                Id = Guid.CreateVersion7(),
                EventId = accessEvent.Id,
                Rule = rule.Name,
                Severity = match.Severity,
                BadgeId = accessEvent.BadgeId,
                DoorId = accessEvent.DoorId,
                Message = match.Message,
                RaisedAt = clock.GetUtcNow(),
            });
        }

        return alerts;
    }
}
