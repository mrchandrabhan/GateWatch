using GateWatch.Core;
using GateWatch.Core.Rules;

namespace GateWatch.Tests;

public class RuleTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly Dictionary<string, Door> Doors = new[]
    {
        new Door { Id = "N-LOBBY", Name = "North Lobby", Site = "North" },
        new Door { Id = "N-LAB", Name = "North Lab", Site = "North", Restricted = true },
        new Door { Id = "S-LOBBY", Name = "South Lobby", Site = "South" },
    }.ToDictionary(d => d.Id);

    private static AccessEvent Read(string door, DateTimeOffset at, bool granted = true) => new()
    {
        Id = Guid.NewGuid(),
        BadgeId = "B-1",
        DoorId = door,
        OccurredAt = at,
        Granted = granted,
    };

    private static RuleContext Context(AccessEvent read, params AccessEvent[] history) => new(
        Doors[read.DoorId],
        new Badge { Id = "B-1", Department = "Engineering", Active = true },
        history.OrderByDescending(e => e.OccurredAt).ToList(),
        Doors);

    [Fact]
    public void Active_badge_is_not_flagged()
    {
        var read = Read("N-LOBBY", Noon);
        Assert.Null(new InactiveBadgeRule().Evaluate(read, Context(read)));
    }

    [Theory]
    [InlineData(true, AlertSeverity.High)]
    [InlineData(false, AlertSeverity.Medium)]
    public void Disabled_badge_is_worse_when_the_door_opened(bool granted, AlertSeverity expected)
    {
        var read = Read("N-LOBBY", Noon, granted);
        var context = Context(read) with { Badge = new Badge { Id = "B-1", Department = "Engineering", Active = false } };
        Assert.Equal(expected, new InactiveBadgeRule().Evaluate(read, context)?.Severity);
    }

    [Fact]
    public void Unknown_badge_is_flagged()
    {
        var read = Read("N-LOBBY", Noon);
        var match = new InactiveBadgeRule().Evaluate(read, Context(read) with { Badge = null });
        Assert.StartsWith("Unknown badge", match?.Message);
    }

    [Fact]
    public void Third_refusal_in_five_minutes_is_flagged()
    {
        var read = Read("N-LAB", Noon, granted: false);
        var context = Context(read,
            Read("N-LAB", Noon.AddMinutes(-1), granted: false),
            Read("N-LAB", Noon.AddMinutes(-2), granted: false));
        Assert.NotNull(new RepeatedDenialsRule().Evaluate(read, context));
    }

    [Fact]
    public void Fourth_refusal_does_not_raise_a_second_alert()
    {
        var read = Read("N-LAB", Noon, granted: false);
        var context = Context(read,
            Read("N-LAB", Noon.AddMinutes(-1), granted: false),
            Read("N-LAB", Noon.AddMinutes(-2), granted: false),
            Read("N-LAB", Noon.AddMinutes(-3), granted: false));
        Assert.Null(new RepeatedDenialsRule().Evaluate(read, context));
    }

    [Fact]
    public void Refusals_outside_the_window_do_not_count()
    {
        var read = Read("N-LAB", Noon, granted: false);
        var context = Context(read,
            Read("N-LAB", Noon.AddMinutes(-1), granted: false),
            Read("N-LAB", Noon.AddMinutes(-6), granted: false));
        Assert.Null(new RepeatedDenialsRule().Evaluate(read, context));
    }

    [Theory]
    [InlineData("N-LOBBY", 10, true)]
    [InlineData("N-LOBBY", 30, false)]
    [InlineData("S-LOBBY", 10, false)]
    public void Two_sites_need_thirty_minutes_between_them(string previousDoor, int minutesAgo, bool flagged)
    {
        var read = Read("S-LOBBY", Noon);
        var context = Context(read, Read(previousDoor, Noon.AddMinutes(-minutesAgo)));
        Assert.Equal(flagged, new ImpossibleTravelRule().Evaluate(read, context) is not null);
    }

    [Fact]
    public void Refused_read_at_another_site_is_not_travel()
    {
        var read = Read("S-LOBBY", Noon);
        var context = Context(read, Read("N-LOBBY", Noon.AddMinutes(-5), granted: false));
        Assert.Null(new ImpossibleTravelRule().Evaluate(read, context));
    }

    [Theory]
    [InlineData("N-LAB", 21, false)]
    [InlineData("N-LAB", 22, true)]
    [InlineData("N-LAB", 5, true)]
    [InlineData("N-LAB", 6, false)]
    [InlineData("N-LOBBY", 23, false)]
    public void Only_restricted_doors_at_night_are_flagged(string door, int hour, bool flagged)
    {
        var read = Read(door, new DateTimeOffset(2026, 12, 1, hour, 0, 0, TimeSpan.Zero));
        Assert.Equal(flagged, new AfterHoursRule().Evaluate(read, Context(read)) is not null);
    }

    [Fact]
    public void One_read_can_trigger_several_rules()
    {
        var read = Read("N-LAB", Noon.AddHours(11));
        var engine = new RuleEngine(RuleEngine.DefaultRules, TimeProvider.System);
        var alerts = engine.Evaluate(read, Context(read) with { Badge = null });
        Assert.Equal(["after-hours", "inactive-badge"], alerts.Select(a => a.Rule).Order());
    }

    [Theory]
    [InlineData("B-1", 0, true)]
    [InlineData("", 0, false)]
    [InlineData("B 1;--", 0, false)]
    [InlineData("B-1", 6, false)]
    public void Validator_checks_ids_and_future_times(string badgeId, int minutesAhead, bool valid)
    {
        var read = new AccessEvent
        {
            Id = Guid.NewGuid(),
            BadgeId = badgeId,
            DoorId = "N-LOBBY",
            OccurredAt = Noon.AddMinutes(minutesAhead),
            Granted = true,
        };
        Assert.Equal(valid, EventValidator.Validate(read, Noon) is null);
    }
}
