# Solution structure

The rules and reasoning are in [ADR-0012](../adr/0012-solution-structure.md). Projects are created in
the phase shown, so the repository contains no empty placeholders for future services.

```text
src/
  CommandService/
    CommandService.Domain/            Phase 3   Greeting rules
    CommandService.Application/       Phase 3   Commands, handlers, ports
    CommandService.Infrastructure/    Phase 3   EF Core, outbox
    CommandService.Api/               Phase 3   HTTP and composition root
  Gateway/                            Phase 10  YARP, authentication, rate limits
  ReadSide/
    ReadSide.Persistence/             Phase 9   Read model and migrations
    ReadSide.QueryApi/                Phase 9   Queries
    ReadSide.Projector/               Phase 9   Kafka to read model
  NotificationService/                Phase 9   Independent consumer
  Shared/
    Contracts/                        Phase 7   Integration events
    Messaging/                        Phase 7   Kafka consumer host
    ServiceDefaults/                  Phase 9   Tokens, health, settings; telemetry (Phase 12)
tests/
  Architecture.Tests/                 Phase 3   Dependency rules
  CommandService.UnitTests/           Phase 4   Domain rules, command pipeline
  CommandService.IntegrationTests/    Phase 4   HTTP, security, races, database
  ReadSide.IntegrationTests/          Phase 9   Projection, queries, paging
  NotificationService.IntegrationTests/ Phase 9 Duplicates, old events, outages
  Contracts.Tests/                    Phase 7   Event compatibility
  Gateway.IntegrationTests/           Phase 10  Routing, limits, retries, circuit breaker
  Messaging.IntegrationTests/         Phase 7   Consumer failures, restarts, ordering
  TestSupport/                        Phase 7   PostgreSQL and Kafka containers for tests
  EndToEnd.Tests/                     Phase 11  The whole system during outages and crashes
Dockerfile                            Phase 13  Builds all five service images
deploy/                               Phase 6   Compose files, monitoring and configuration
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
