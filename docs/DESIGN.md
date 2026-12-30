# Design notes

## Why a queue sits between the API and the rules

A door controller should not wait while rules run. The API validates the event, publishes it and returns `202 Accepted`. If the worker is down, events wait in RabbitMQ and are processed when it returns.

The publisher uses confirms, so the API answers only after RabbitMQ has taken the message. The queue is durable and messages are persistent.

## Handling the same event twice

RabbitMQ delivers at least once, so a worker can see a message again after a crash. The sender chooses the event ID, and that ID is the primary key. A repeat is detected and acknowledged without storing anything. A unique constraint on `(EventId, Rule)` protects alerts in the same way.

## Failed messages

The worker tries an event three times with a new `DbContext` each time. After that, or if the message is not valid JSON or names an unknown door, it goes to `gatewatch.events.dead` for someone to look at.

## Database

- `AccessEvents` is clustered on time because most reads ask for a recent range.
- `IX_AccessEvents_Badge_Time` covers the history lookup that runs for every event, so SQL Server does not need to visit the table.
- `IX_Alerts_Open` is a filtered index that holds only alerts nobody has acknowledged.
- `BadgeId` has no foreign key. A read from an unknown badge is exactly what the system must keep.
- Acknowledging is a single `UPDATE ... WHERE AcknowledgedAt IS NULL`. If two people click at once, one succeeds and the other gets `409 Conflict`.

The schema is a T-SQL script that runs at start-up and skips tables that already exist. EF Core maps to it. A project with several releases would need versioned migrations.

## Known limits

- Events for one badge must arrive in order for the history rules to work. One worker reading one queue gives that. Several workers would need the queue split by badge.
- One shared API key covers all callers. Real use would need a separate credential for each door controller and sign-in for people.
- Traffic inside Docker Compose is not encrypted.
- Read endpoints are open, so the dashboard should not be exposed to the internet.
- After-hours times are in UTC and are the same for every site.
