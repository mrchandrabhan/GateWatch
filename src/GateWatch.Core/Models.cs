namespace GateWatch.Core;

public enum AlertSeverity
{
    Low = 1,
    Medium = 2,
    High = 3,
}

public sealed class Door
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Site { get; init; }
    public bool Restricted { get; init; }
}

public sealed class Badge
{
    public required string Id { get; init; }
    public required string Department { get; init; }
    public bool Active { get; init; }
}

/// <summary>One badge read at one door.</summary>
public sealed class AccessEvent
{
    public required Guid Id { get; init; }
    public required string BadgeId { get; init; }
    public required string DoorId { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
    public required bool Granted { get; init; }
}

public sealed class Alert
{
    public required Guid Id { get; init; }
    public required Guid EventId { get; init; }
    public required string Rule { get; init; }
    public required AlertSeverity Severity { get; init; }
    public required string BadgeId { get; init; }
    public required string DoorId { get; init; }
    public required string Message { get; init; }
    public required DateTimeOffset RaisedAt { get; init; }
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public string? AcknowledgedBy { get; set; }
}
