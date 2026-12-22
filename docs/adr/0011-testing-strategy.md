# ADR-0011: Testing strategy

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
The main risks are in transactions, races and redelivery. Mocks and in-memory databases hide them.

## Decision
| Level | Covers | Dependencies |
|---|---|---|
| Unit | Domain rules, validators | None |
| Integration | Repositories, outbox, consumers | PostgreSQL and Kafka through Testcontainers |
| API | Status codes, concurrency, authorization | `WebApplicationFactory` and PostgreSQL |
| Contract | Event JSON compatibility | Stored sample messages |
| End-to-end | API to Kafka to read model, and outages | Full Compose stack |

Tests are written in every phase. CI starts with the first service in Phase 4.

Use xUnit v3 through `xunit.v3.mtp-off` and VSTest. During Phase 2, `dotnet test` in
Microsoft.Testing.Platform mode failed with a handshake error on the development machine, with SDKs
10.0.100 and 11.0.101. The cause was not found. The VSTest route passed.

## Alternatives
- **EF Core in-memory provider:** fast, but has no real transactions, unique indexes or locking.
- **Mocked Kafka clients:** cannot show rebalancing, offsets or redelivery.

## Consequences
- Docker is required for integration tests, locally and in CI.
- Asynchronous tests poll for a result with a deadline. Fixed sleeps are not allowed.
