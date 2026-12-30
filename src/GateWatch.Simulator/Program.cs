using GateWatch.Grpc;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Grpc.Net.Client;

// Usage: dotnet run --project src/GateWatch.Simulator -- [address] [event count]
var address = args.Length > 0 ? args[0] : "http://localhost:8081";
var count = args.Length > 1 ? int.Parse(args[1]) : 300;
var apiKey = Environment.GetEnvironmentVariable("GATEWATCH_API_KEY")
    ?? throw new InvalidOperationException("Set GATEWATCH_API_KEY first.");

string[] doors = ["N-LOBBY", "N-LAB", "N-SERVER", "S-LOBBY", "S-STORE", "W-DOCK", "W-CAGE"];
var random = new Random(42);
var now = DateTimeOffset.UtcNow;
var events = new List<BadgeEvent>();

// Normal traffic: active badges, each staying at one site, spread over the last day.
for (var i = 0; i < count; i++)
{
    var badge = random.Next(1, 19);
    var siteDoors = (badge % 3) switch
    {
        0 => doors[..3],
        1 => doors[3..5],
        _ => doors[5..],
    };
    var at = now.AddMinutes(-random.Next(30, 24 * 60));

    // The first door of each site is unrestricted. Staff use only that one at night.
    var isNight = at.Hour is >= 22 or < 6;
    var door = isNight ? siteDoors[0] : siteDoors[random.Next(siteDoors.Length)];
    events.Add(Read($"B-{1000 + badge}", door, at, granted: random.NextDouble() > 0.04));
}

// Four staged incidents, so that every rule has something to find.
var recent = now.AddMinutes(-20);
events.Add(Read("B-1019", "N-LOBBY", recent, granted: true));               // disabled badge
events.Add(Read("B-1001", "S-LOBBY", recent, granted: false));              // three refusals
events.Add(Read("B-1001", "S-LOBBY", recent.AddSeconds(40), granted: false));
events.Add(Read("B-1001", "S-STORE", recent.AddSeconds(90), granted: false));
events.Add(Read("B-1002", "W-DOCK", recent, granted: true));                // two sites in 10 minutes
events.Add(Read("B-1002", "N-LAB", recent.AddMinutes(10), granted: true));
var lastNight = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero).AddDays(-1).AddHours(23);
events.Add(Read("B-1003", "N-SERVER", lastNight, granted: true));           // restricted door at night

using var channel = GrpcChannel.ForAddress(address);
var client = new EventIngest.EventIngestClient(channel);
using var call = client.SubmitStream(new Metadata { { "x-api-key", apiKey } });

foreach (var badgeEvent in events.OrderBy(e => e.OccurredAt.ToDateTimeOffset()))
{
    await call.RequestStream.WriteAsync(badgeEvent);
}

await call.RequestStream.CompleteAsync();
var summary = await call;
Console.WriteLine($"Accepted {summary.Accepted}, rejected {summary.Rejected}");
return summary.Rejected == 0 ? 0 : 1;

static BadgeEvent Read(string badgeId, string doorId, DateTimeOffset at, bool granted) => new()
{
    Id = Guid.NewGuid().ToString(),
    BadgeId = badgeId,
    DoorId = doorId,
    OccurredAt = Timestamp.FromDateTimeOffset(at),
    Granted = granted,
};
