# Solution structure

The rules and reasoning are in [ADR-0012](../adr/0012-solution-structure.md).

```text
src/
  CommandService/
    CommandService.Domain/                Greeting rules
    CommandService.Application/           Commands, handlers, ports
    CommandService.Infrastructure/        EF Core, outbox
    CommandService.Api/                   HTTP and composition root
  Gateway/                                YARP, authentication, rate limits
  ReadSide/
    ReadSide.Persistence/                 Read model and migrations
    ReadSide.QueryApi/                    Queries
    ReadSide.Projector/                   Kafka to read model
  NotificationService/                    Independent consumer
  Shared/
    Contracts/                            Integration events
    Messaging/                            Kafka consumer host
    ServiceDefaults/                      Tokens, health, settings, telemetry
tests/
  Architecture.Tests/                     Dependency rules
  CommandService.UnitTests/               Domain rules, command pipeline
  CommandService.IntegrationTests/        HTTP, security, races, database
  ReadSide.IntegrationTests/              Projection, queries, paging
  NotificationService.IntegrationTests/   Duplicates, old events, outages
  Contracts.Tests/                        Event compatibility
  Gateway.IntegrationTests/               Routing, limits, retries, circuit breaker
  Messaging.IntegrationTests/             Consumer failures, restarts, ordering
  TestSupport/                            PostgreSQL and Kafka containers for tests
  EndToEnd.Tests/                         The whole system during outages and crashes
  Load/                                   The load test
Dockerfile                                Builds all five service images
deploy/                                   Compose files, monitoring and configuration
docs/
```

## Command Service dependencies

```mermaid
flowchart TD
    Api --> Application
    Api --> Infrastructure
    Infrastructure --> Application
    Application --> Domain
```

Infrastructure implements interfaces that Application defines, so business code never depends on
PostgreSQL or Kafka.
