namespace GateWatch.Core;

public static class EventValidator
{
    private const int MaxIdLength = 32;
    private static readonly TimeSpan AllowedClockSkew = TimeSpan.FromMinutes(5);

    /// <summary>Returns the first problem found, or null when the event is valid.</summary>
    public static string? Validate(AccessEvent accessEvent, DateTimeOffset now)
    {
        if (accessEvent.Id == Guid.Empty)
        {
            return "id must be a non-empty GUID.";
        }

        if (!IsValidId(accessEvent.BadgeId))
        {
            return "badgeId must be 1-32 letters, digits or hyphens.";
        }

        if (!IsValidId(accessEvent.DoorId))
        {
            return "doorId must be 1-32 letters, digits or hyphens.";
        }

        if (accessEvent.OccurredAt == default)
        {
            return "occurredAt is required.";
        }

        return accessEvent.OccurredAt > now + AllowedClockSkew
            ? "occurredAt is in the future."
            : null;
    }

    private static bool IsValidId(string? value) =>
        !string.IsNullOrEmpty(value)
        && value.Length <= MaxIdLength
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}
