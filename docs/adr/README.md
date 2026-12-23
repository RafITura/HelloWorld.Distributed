# Architecture Decision Records

Each record explains one significant decision, its alternatives and its costs. Accepted records are not rewritten; a new record supersedes them.

| ADR | Decision |
|---|---|
| [0001](0001-microservices-for-demonstration.md) | Use microservices for demonstration purposes |
| [0002](0002-target-dotnet-10-lts.md) | Target .NET 10 LTS |
| [0003](0003-cqrs-and-read-side-ownership.md) | Separate read and write stores, with one owner each |
| [0004](0004-confluent-kafka-instead-of-masstransit.md) | Use Confluent.Kafka directly instead of MassTransit |
| [0005](0005-event-contract-and-topics.md) | Event contract and topic design |
| [0006](0006-transactional-outbox.md) | Transactional outbox with a single active publisher |
| [0007](0007-consumer-idempotency-and-failures.md) | Consumer idempotency and failure handling |
| [0008](0008-pin-mediatr-12.md) | Pin MediatR to 12.5.0 |
| [0009](0009-authentication-with-keycloak.md) | Authentication with Keycloak and per-service validation |
| [0010](0010-observability-pipeline.md) | Observability through an OpenTelemetry Collector |
| [0011](0011-testing-strategy.md) | Testing strategy |
| [0012](0012-solution-structure.md) | One repository, layered only where rules exist |
| [0013](0013-http-api-conventions.md) | HTTP API conventions and error model |
| [0014](0014-command-pipeline.md) | Command handlers and pipeline behaviours |
| [0015](0015-persistence-and-transactions.md) | Persistence, transactions and idempotent creates |
| [0016](0016-rancher-desktop.md) | Rancher Desktop for local containers |
| [0017](0017-kafka-publishing-and-consuming.md) | Kafka publishing and the shared consumer |
| [0018](0018-outbox-implementation.md) | Outbox implementation |
| [0019](0019-read-side-and-notifications.md) | Read side and notifications |
| [0020](0020-gateway-and-resilience.md) | Gateway, login and resilience |
| [0021](0021-end-to-end-tests.md) | End-to-end tests |
| [0022](0022-tracing-and-alerts.md) | Tracing and alerts |
| [0023](0023-containers.md) | Service containers |
| [0024](0024-delivery-pipeline.md) | Delivery pipeline |
| [0025](0025-overload-protection.md) | Protection against overload |
