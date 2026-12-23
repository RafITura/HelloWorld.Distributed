# HelloWorld.Distributed

[![CI](https://github.com/RafITura/HelloWorld.Distributed/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/RafITura/HelloWorld.Distributed/actions/workflows/ci.yml)

**What does it take to say hello without ever losing a greeting?**

A Hello World built like a distributed system: five .NET 10 services, CQRS, Kafka, a transactional outbox,
and tests that kill parts of the system to prove that nothing is lost.

> **In production, this should be one service with one database.** The domain is trivial on purpose, so that
> the engineering is easy to see. [ADR-0001](docs/adr/0001-microservices-for-demonstration.md) says so plainly.

```mermaid
flowchart LR
    client([Client]) --> gateway[API Gateway]
    gateway -->|writes| command[Command Service]
    gateway -->|reads| query[Query API]
    command -->|greeting + event,<br/>one transaction| commanddb[(command_db)]
    commanddb -->|outbox publisher| kafka[[Kafka]]
    kafka --> projector[Projector]
    kafka --> notification[Notification Service]
    projector --> readdb[(read_db)]
    query --> readdb
    notification --> notificationdb[(notification_db)]
```

## What to look at

| Problem | Solution | Code |
|---|---|---|
| Saving and publishing can fail separately | Transactional outbox with one active publisher | [OutboxPublisher](src/CommandService/CommandService.Infrastructure/Outbox/OutboxPublisher.cs) |
| Kafka delivers events twice, or late | The read model accepts only newer versions | [GreetingProjection](src/ReadSide/ReadSide.Projector/GreetingProjection.cs) |
| One bad event could block all others | Retries, then a dead letter topic | [EventConsumer](src/Shared/Messaging/EventConsumer.cs) |
| Two users change the same greeting | `ETag` and `If-Match` | [UpdateGreeting](src/CommandService/CommandService.Application/Commands/UpdateGreeting.cs) |
| A client repeats a request after a timeout | `Idempotency-Key` | [CreateGreeting](src/CommandService/CommandService.Application/Commands/CreateGreeting.cs) |
| A retry could hide a saved change | Never retry once a commit was sent | [UnsavedOnlyRetryStrategy](src/CommandService/CommandService.Infrastructure/Persistence/UnsavedOnlyRetryStrategy.cs) |
| Too many requests at once | Refuse early instead of collapsing | [RateLimiting](src/Gateway/RateLimiting.cs) |

## What happens when it breaks

Automated [end-to-end tests](tests/EndToEnd.Tests/SystemTests.cs) stop, freeze and kill real processes, then check
that every accepted change arrived everywhere.

| Failure | What users notice |
|---|---|
| Kafka stops | New changes take longer to appear. None are lost |
| The projector crashes | Reads are out of date for about 10 seconds |
| PostgreSQL stops | A clear 503, then full recovery |
| The login server stops | Nothing, if they are already logged in |

[All failures and how the system reacts](docs/architecture/overview.md#failure-behaviour)

## Measured, not assumed

With 200,000 greetings, on one developer machine that also ran the load test:

| | Target | 50 writes/s and 200 reads/s | 200 writes/s and 800 reads/s |
|---|---|---|---|
| Write, 95th percentile | 100 ms | 11 ms | 53 ms |
| Read, 95th percentile | 50 ms | 7 ms | **70 ms** |
| Until a change can be read, 95th percentile | 2 s | 0.3 s | 0.8 s |
| Requests refused | | 0 | 0.4% |

At first, the higher load **crashed two services**, every time. The graphs below show such a run on the left and the same
load after the correction on the right. [ADR-0025](docs/adr/0025-overload-protection.md) explains the cause, and
[the load test](tests/Load/README.md) can be repeated.

![Dashboard with two load peaks. In the first, response times rise to over two seconds. In the second, they stay low.](docs/images/dashboard.png)

One trace follows a change from the request, through Kafka, to both consumers. The gap in the middle is the event
waiting in the outbox, long after the user has their answer:

![Trace with nine steps across four services, 170 milliseconds in total](docs/images/trace.png)

## Run it

Requires only [Rancher Desktop](https://rancherdesktop.io) with the **dockerd (moby)** engine. Kubernetes is not needed and
can be switched off. Any other Docker-compatible engine also works.

```shell
docker compose -f deploy/compose.yaml --profile services up --build --detach --wait
```

This builds the services, creates the databases, tables and topics, and starts everything. The first run
downloads several images. Afterwards, the API is at http://localhost:5100.

Log in as `alice` or `bob` and copy the `access_token`, which lasts 15 minutes. The password is only for
this local setup:

```shell
curl http://127.0.0.1:8085/realms/helloworld/protocol/openid-connect/token -d grant_type=password -d client_id=greetings-local -d username=alice -d password=local-dev-only -d "scope=greetings:read greetings:write"
```

Create a greeting through the gateway, replacing `<token>`:

```shell
curl -i http://localhost:5100/api/v1/greetings -H "Authorization: Bearer <token>" -H "Content-Type: application/json" -d '{"message":"Hello","language":"en-GB"}'
```

Read it back. It usually appears within a second:

```shell
curl -i http://localhost:5100/api/v1/greetings -H "Authorization: Bearer <token>"
```

Browse topics and events in Kafka UI at
`http://localhost:8088`, and manage users in Keycloak at `http://127.0.0.1:8085` as `admin` with the same password.

Stop everything and keep the data:

```shell
docker compose -f deploy/compose.yaml --profile services --profile observability stop
```

## Watch it

Start the monitoring containers:

```shell
docker compose -f deploy/compose.yaml --profile observability up --detach --wait
```

Open the dashboard at http://localhost:3000. The table at the bottom shows recent changes: open one to follow it
from the request through Kafka to each consumer. The [monitoring runbook](docs/operations/monitoring.md) explains
every alert.

## Documentation

**Understand it**
- [Architecture](docs/architecture/overview.md): diagrams, consistency and failure behaviour
- [Decisions](docs/adr/README.md): 25 records with the alternatives and costs of each choice
- [Questions and answers](docs/questions-and-answers.md): the design defended in plain language
- [Solution structure](docs/architecture/solution-structure.md) and [technology](docs/technology-baseline.md)

**Work on it**
- [Contributing](CONTRIBUTING.md): run from source, test and submit a change

**Operate it**
- [Monitoring](docs/operations/monitoring.md), [outbox](docs/operations/outbox.md),
  [read model](docs/operations/read-model.md) and [releasing](docs/operations/releasing.md)

## Known limits

- Nothing is deployed to a real environment, and traffic inside the system is not encrypted.
- One PostgreSQL server hosts all three databases, so it is a single point of failure.
- Statistics are counted on each request: about 0.1 seconds with 200,000 greetings, and slower as they grow.
- Notifications are only simulated, and fall behind first under heavy load.

## Licence

[MIT](LICENSE)
