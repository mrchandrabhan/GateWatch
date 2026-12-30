namespace GateWatch.Core.Rules;

/// <summary>What a rule may look at besides the event itself.</summary>
/// <param name="Door">The door that was used.</param>
/// <param name="Badge">The badge record, or null when the badge is unknown.</param>
/// <param name="History">Earlier events for the same badge, newest first.</param>
/// <param name="Doors">All doors by ID, used to compare sites.</param>
public sealed record RuleContext(
    Door Door,
    Badge? Badge,
    IReadOnlyList<AccessEvent> History,
    IReadOnlyDictionary<string, Door> Doors);

public sealed record RuleMatch(AlertSeverity Severity, string Message);

public interface IAlertRule
{
    string Name { get; }

    RuleMatch? Evaluate(AccessEvent accessEvent, RuleContext context);
}
