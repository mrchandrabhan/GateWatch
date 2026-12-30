using GateWatch.Core;
using GateWatch.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace GateWatch.Api;

public sealed record AcknowledgeRequest(string By);

public sealed record Page<T>(IReadOnlyList<T> Items, int Total, int PageNumber, int PageSize);

public sealed record HourlyCount(DateTime Hour, int Granted, int Denied);

public sealed record Summary(int EventsLast24Hours, int DeniedLast24Hours, int OpenAlerts, int HighSeverityOpen);

public static class Endpoints
{
    private const int MaxPageSize = 200;

    public static void MapGateWatchApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").WithTags("GateWatch");

        api.MapPost("/events", SubmitEvent).AddEndpointFilter<ApiKeyFilter>();
        api.MapGet("/events", GetEvents);
        api.MapGet("/alerts", GetAlerts);
        api.MapPost("/alerts/{id:guid}/acknowledge", AcknowledgeAlert).AddEndpointFilter<ApiKeyFilter>();
        api.MapGet("/doors", GetDoors);
        api.MapGet("/summary", GetSummary);
        api.MapGet("/stats/hourly", GetHourlyStats);
    }

    private static async Task<Results<Accepted, ProblemHttpResult>> SubmitEvent(
        AccessEvent accessEvent,
        IngestService ingest,
        CancellationToken cancellationToken)
    {
        var error = await ingest.SubmitAsync(accessEvent, cancellationToken);
        return error is null
            ? TypedResults.Accepted((string?)null)
            : TypedResults.Problem(error, statusCode: StatusCodes.Status400BadRequest);
    }

    private static async Task<Ok<Page<AccessEvent>>> GetEvents(
        GateWatchDbContext db,
        string? badgeId,
        string? doorId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        page = Math.Clamp(page, 1, 10_000);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = db.AccessEvents.AsNoTracking();
        if (badgeId is not null)
        {
            query = query.Where(e => e.BadgeId == badgeId);
        }

        if (doorId is not null)
        {
            query = query.Where(e => e.DoorId == doorId);
        }

        if (from is not null)
        {
            query = query.Where(e => e.OccurredAt >= from);
        }

        if (to is not null)
        {
            query = query.Where(e => e.OccurredAt < to);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(e => e.OccurredAt)
            .ThenBy(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(new Page<AccessEvent>(items, total, page, pageSize));
    }

    private static async Task<Ok<List<Alert>>> GetAlerts(
        GateWatchDbContext db,
        bool openOnly = false,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var query = db.Alerts.AsNoTracking();
        if (openOnly)
        {
            query = query.Where(a => a.AcknowledgedAt == null);
        }

        return TypedResults.Ok(await query
            .OrderByDescending(a => a.RaisedAt)
            .Take(Math.Clamp(limit, 1, MaxPageSize))
            .ToListAsync(cancellationToken));
    }

    private static async Task<Results<Ok<Alert>, NotFound, Conflict, ProblemHttpResult>> AcknowledgeAlert(
        Guid id,
        AcknowledgeRequest request,
        GateWatchDbContext db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.By) || request.By.Length > 100)
        {
            return TypedResults.Problem("by must be 1-100 characters.", statusCode: StatusCodes.Status400BadRequest);
        }

        // The WHERE clause makes this safe when two people click at the same moment: only one update matches.
        var updated = await db.Alerts
            .Where(a => a.Id == id && a.AcknowledgedAt == null)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(a => a.AcknowledgedAt, clock.GetUtcNow())
                    .SetProperty(a => a.AcknowledgedBy, request.By.Trim()),
                cancellationToken);

        var alert = await db.Alerts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (alert is null)
        {
            return TypedResults.NotFound();
        }

        return updated == 1 ? TypedResults.Ok(alert) : TypedResults.Conflict();
    }

    private static async Task<Ok<List<Door>>> GetDoors(GateWatchDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(await db.Doors.AsNoTracking().OrderBy(d => d.Id).ToListAsync(cancellationToken));

    private static async Task<Ok<Summary>> GetSummary(
        GateWatchDbContext db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var since = clock.GetUtcNow().AddHours(-24);
        var recent = db.AccessEvents.Where(e => e.OccurredAt >= since);
        var open = db.Alerts.Where(a => a.AcknowledgedAt == null);

        return TypedResults.Ok(new Summary(
            await recent.CountAsync(cancellationToken),
            await recent.CountAsync(e => !e.Granted, cancellationToken),
            await open.CountAsync(cancellationToken),
            await open.CountAsync(a => a.Severity == AlertSeverity.High, cancellationToken)));
    }

    private static async Task<Ok<List<HourlyCount>>> GetHourlyStats(
        GateWatchDbContext db,
        TimeProvider clock,
        int hours = 24,
        CancellationToken cancellationToken = default)
    {
        var since = clock.GetUtcNow().AddHours(-Math.Clamp(hours, 1, 168));

        // Grouping runs in SQL Server, so only one row per hour comes back.
        var rows = await db.Database
            .SqlQuery<HourlyCount>($"""
                SELECT DATETRUNC(hour, CAST(SWITCHOFFSET(OccurredAt, 0) AS datetime2(0))) AS [Hour],
                       SUM(CASE WHEN Granted = 1 THEN 1 ELSE 0 END) AS Granted,
                       SUM(CASE WHEN Granted = 0 THEN 1 ELSE 0 END) AS Denied
                FROM dbo.AccessEvents
                WHERE OccurredAt >= {since}
                GROUP BY DATETRUNC(hour, CAST(SWITCHOFFSET(OccurredAt, 0) AS datetime2(0)))
                """)
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(rows
            .Select(r => r with { Hour = DateTime.SpecifyKind(r.Hour, DateTimeKind.Utc) })
            .OrderBy(r => r.Hour)
            .ToList());
    }
}
