# GateWatch

[![CI](https://github.com/mrchandrabhan/GateWatch/actions/workflows/ci.yml/badge.svg)](https://github.com/mrchandrabhan/GateWatch/actions/workflows/ci.yml)

Building access monitoring in C# and .NET 10. Door controllers send badge reads over REST or gRPC, a worker checks each one against a set of rules, and a dashboard shows the alerts.

All doors, badges and events are made up. This is a portfolio project and has not been used at a real site.

![GateWatch dashboard](docs/dashboard.png)

## How it works

```mermaid
flowchart LR
    door[Door controller] -->|gRPC or REST| api[API]
    api -->|publish| queue[[RabbitMQ]]
    queue --> worker[Worker]
    worker -->|event and alerts| sql[(SQL Server)]
    worker -.->|cannot be processed| dead[[Dead-letter queue]]
    api -->|read| sql
    user[Dashboard] --> api
```

The API checks each event, puts it on a queue and answers right away. The worker loads the badge's recent history, runs the rules, and saves the event and its alerts in one transaction.

| Rule | Raises an alert when | Severity |
|---|---|---|
| `inactive-badge` | A disabled or unknown badge is used | High if the door opened, otherwise medium |
| `repeated-denials` | A badge is refused 3 times in 5 minutes | Medium |
| `impossible-travel` | A badge opens doors at two sites within 30 minutes | High |
| `after-hours` | A restricted door is opened between 22:00 and 06:00 UTC | Low |

## Run it

You need Docker and the .NET 10 SDK.

```bash
cp .env.example .env            # then change both values
docker compose up -d --build
export GATEWATCH_API_KEY=...    # the value from .env
dotnet run --project src/GateWatch.Simulator
```

Open http://localhost:8080. The simulator sends about 300 badge reads, including one incident for each rule.

## API

| Method | Path | Key | Purpose |
|---|---|---|---|
| POST | `/api/events` | yes | Submit one badge read |
| GET | `/api/events` | | Search reads by badge, door and time |
| GET | `/api/alerts` | | List alerts |
| POST | `/api/alerts/{id}/acknowledge` | yes | Acknowledge an alert |
| GET | `/api/summary` | | Totals for the last 24 hours |
| GET | `/api/stats/hourly` | | Granted and refused reads per hour |
| GET | `/api/doors` | | List doors |
| GET | `/healthz` | | Database check |

Send the key in the `x-api-key` header. The OpenAPI document is at `/openapi/v1.json`. The gRPC contract is [`protos/ingest.proto`](protos/ingest.proto), served on port 8081.

## Layout

| Project | Contents |
|---|---|
| `GateWatch.Core` | Models, validation and the alert rules, with no outside packages |
| `GateWatch.Infrastructure` | EF Core, the T-SQL schema, and the RabbitMQ publisher and consumer |
| `GateWatch.Api` | REST and gRPC endpoints, and the dashboard |
| `GateWatch.Worker` | Background service that reads the queue |
| `GateWatch.Simulator` | gRPC client that sends sample traffic |
| `GateWatch.Tests` | Rule tests, plus integration tests on SQL Server and RabbitMQ |

[docs/DESIGN.md](docs/DESIGN.md) explains the main decisions and the known limits.

## Tests

```bash
dotnet test --filter "Category!=Integration"   # rules only, no Docker needed
```

CI also runs the integration tests against SQL Server 2022 and RabbitMQ. It then starts the whole stack with Docker Compose, sends simulated traffic and checks that every rule raised an alert.

## License

[MIT](LICENSE)
