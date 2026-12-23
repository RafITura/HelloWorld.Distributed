# Architecture overview

HelloWorld.Distributed manages greetings. The domain is deliberately trivial so that the
engineering is easy to see. **At this scale, a production system should be one service with one
database.** The distribution exists to demonstrate distributed systems techniques
([ADR-0001](../adr/0001-microservices-for-demonstration.md)).

## Functional requirements

| Area | Rule |
|---|---|
| Create | Message of 1-280 characters and a valid language tag such as `en-GB` |
| Uniqueness | An owner cannot have two greetings with the same message and language |
| Update, delete | Owner only; the caller supplies the current version in `If-Match` |
| Read | Any authenticated user can get and list greetings |
| List | Filter by language and date, sort, paginate |
| Statistics | Totals by language and by day |
| Notify | Simulated delivery for each lifecycle event |

## Quality targets

Measured on one developer machine with 50 writes and 200 reads per second and 200,000 greetings. The
[load test](../../tests/Load/README.md) has the details.

| Quality | Target | Result |
|---|---|---|
| Write latency | p95 under 100 ms | 11 ms |
| Read latency, lists | p95 under 50 ms | 7 ms |
| Read latency, statistics | p95 under 50 ms | **Missed:** 110 to 170 ms, one request at a time |
| Read model lag | p95 under 2 s | 0.3 s |
| Accepted writes lost while Kafka is down | Zero | Zero, tested |
| Effect of duplicate events on the read model | None | None, tested |

Statistics are counted on each request. Keeping running totals in the projector would fix this, but repeated
events must then not count twice. It is not worth that until someone needs it.

**Out of scope:** Kubernetes, event sourcing, sagas, multi-region deployment and a UI.

## Context

```mermaid
flowchart LR
    user([User or application]) -->|manages greetings, HTTP| system[HelloWorld.Distributed]
    user -->|logs in| keycloak[Keycloak<br/>login server]
    system -->|checks tokens with its keys| keycloak
    system -.->|notifies owners, simulated| owner([Greeting owner])
    operator([Operator]) -->|dashboards and alerts| system
```

## Containers

```mermaid
flowchart LR
    client([Client]) --> gateway[API Gateway]
    client -. obtains token .-> keycloak[Keycloak]
    gateway -->|writes| command[Command Service]
    gateway -->|reads| query[Query API]
    command -->|one transaction| commanddb[(command_db<br/>greetings + outbox)]
    command -->|outbox publisher| kafka[[Kafka]]
    kafka --> projector[Projector]
    kafka --> notification[Notification Service]
    projector -->|read/write| readdb[(read_db)]
    query -->|read only| readdb
    notification --> notificationdb[(notification_db)]
```

The original brief calls the projector the "Greeting Event Processor". The Query API and the
projector are two deployables of one owner, the Greeting Read Side
([ADR-0003](../adr/0003-cqrs-and-read-side-ownership.md)).

One local PostgreSQL server hosts three databases with separate credentials. That isolates
ownership, not failures: if the server stops, every service is affected.

## Write path

```mermaid
sequenceDiagram
    participant C as Client
    participant S as Command Service
    participant D as command_db
    participant K as Kafka
    participant P as Projector
    participant R as read_db
    C->>S: POST /greetings
    S->>D: BEGIN, insert greeting and outbox row, COMMIT
    S-->>C: 201 with greeting and version
    S->>D: Publisher reads pending rows
    S->>K: Produce, wait for acknowledgement
    S->>D: Mark row as published
    K->>P: Deliver event
    P->>R: Upsert if AggregateVersion is higher
    P->>K: Commit offset
```

## When Kafka is down

```mermaid
sequenceDiagram
    participant C as Client
    participant S as Command Service
    participant D as command_db
    participant K as Kafka
    C->>S: POST /greetings
    S->>D: Save greeting and outbox row together
    S-->>C: 201, as usual
    S-xK: Produce
    Note over S,K: Kafka does not answer.<br/>The row stays and the publisher waits longer each time.
    Note over K: Kafka returns
    S->>K: Produce, in the original order
    K-->>S: Acknowledged
    S->>D: Mark row as published
```

## When an event arrives twice

A crash after Kafka's acknowledgement, but before the row is marked, sends the event again.

```mermaid
sequenceDiagram
    participant S as Command Service
    participant K as Kafka
    participant P as Projector
    participant N as Notification Service
    S->>K: Event, version 3
    Note over S: Crash and restart
    S->>K: The same event again
    K->>P: Version 3
    P->>P: Stored version is 2: update
    K->>P: Version 3
    P->>P: Stored version is already 3: ignore
    K->>N: Event ID
    N->>N: Unknown: notify and record it
    K->>N: The same event ID
    N->>N: Already recorded: ignore
```

## Consistency

- Writes to one greeting are strongly consistent. Reads are eventually consistent.
- A `GET` immediately after a `POST` can return 404. `POST` therefore returns the full greeting.
- A stale `If-Match` returns 412 and a missing one returns 428.
- Repeating a `POST` with the same `Idempotency-Key` returns the original result.

## Failure behaviour

| Failure | User sees | System behaviour |
|---|---|---|
| Kafka down | Writes and reads work; reads go stale | Outbox grows, then drains |
| PostgreSQL down | 503 with `Retry-After` | Consumers pause and do not advance offsets |
| PostgreSQL hangs | 503 before the gateway gives up | Timeouts are not retried |
| PostgreSQL restarts | Usually nothing | Requests retry unless a commit was already sent |
| A service is unreachable or slow | 502, 504, then 503 at once | The gateway stops calling it for a few seconds; the other service is unaffected |
| More requests than the system can handle | Some get 503 at once and can retry | The gateway limits requests in progress, separately for reads and writes |
| Keycloak down | Existing tokens work; new logins fail | Services use cached keys. One that starts during the outage answers 503 |
| Projector down | Stale reads | Lag grows; it resumes from its committed offset. After a crash, that takes about 10 seconds |
| Malformed event | One greeting may be stale | Event goes to the dead letter topic; an alert fires |
| Outbox row cannot be published | One greeting is stale | Later events for that greeting only are held |
| Client retries `POST` after a timeout | The original result | `Idempotency-Key` prevents a second create |

Automated tests cover these rows. The [end-to-end tests](../adr/0021-end-to-end-tests.md) also check
after each outage that nothing was lost.
